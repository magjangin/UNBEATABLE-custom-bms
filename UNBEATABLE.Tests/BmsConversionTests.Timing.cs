using System.Text;
using BmsToUnbeatable;
using UnbeatableCustomMode;
using Xunit;

namespace UNBEATABLE.Tests;

/// <summary>박자·정지·변속</summary>
public sealed partial class BmsConversionTests
{
    [Fact]
    public void ParserAndTiming_3CharWavWith2CharHexBpmAnd3CharExtBpm_UsesSeparateChannelWidths()
    {
        string bms = """
            #BPM 120
            #WAV001 Default.wav
            #BPM00A 240
            #STOP00B 48
            #00003:00F0
            #00011:001000
            #00108:00A000
            #00109:00000B
            #00111:001001
            """;

        var chart = BmsParser.ParseContent(bms);

        Assert.Equal(3, chart.CellWidth);
        Assert.Equal(3, chart.BpmCellWidth);
        Assert.Equal(3, chart.StopCellWidth);

        // Channel 03 must still be 2-char hex ("00", "F0" = 240 BPM at frac 0.5)
        var ch03 = chart.GetChannel(0, "03");
        Assert.Equal(new[] { "00", "F0" }, ch03);

        var timing = new BmsTiming(chart);
        // Measure 0: 0.0 -> 0.5 at 120 BPM = 1000ms; 0.5 -> 1.0 at 240 BPM = 500ms; measure 0 ends at 1500ms.
        Assert.Equal(0.0, timing.GetTime(0, 0.0), 3);
        Assert.Equal(1000.0, timing.GetTime(0, 0.5), 3);
        // Measure 1 starts at 1500ms, BPM 240 (1000ms/measure). At frac 0.5, STOP 48 (= 1/4 of 1000ms = 250ms).
        // Note at frac 0.5 stays at pre-STOP arrival time 1500 + 500 = 2000ms.
        Assert.Equal(2000.0, timing.GetTime(1, 0.5), 3);
        // Note at frac 0.75 is after STOP: 2000 + 250 (stop) + 250 (quarter measure at 240 BPM) = 2500ms.
        Assert.Equal(2500.0, timing.GetTime(1, 0.75), 3);
    }

    [Fact]
    public void Timing_MalformedHexBpmToken_IsIgnoredWithoutThrowing()
    {
        string bms = """
            #BPM 120
            #WAV01 Default.wav
            #00003:ZZ007800
            #00111:0100
            """;

        var chart = BmsParser.ParseContent(bms);
        var timing = new BmsTiming(chart);

        // "ZZ" ignored, "78" = 120 BPM at frac 0.5 -> full measure still 2000ms.
        Assert.Equal(1000.0, timing.GetTime(0, 0.5), 3);
        Assert.Equal(2000.0, timing.GetTime(1, 0.0), 3);
    }

    [Fact]
    public void Timing_SameFractionBpmAndStop_AppliesBpmBeforeStopAndKeepsPreStopNoteTime()
    {
        string bms = """
            #BPM 120
            #BPM01 240
            #STOP01 96
            #WAV01 Default.wav
            #00008:0001
            #00009:0001
            #00011:0101
            #00111:0100
            """;

        var chart = BmsParser.ParseContent(bms);
        var timing = new BmsTiming(chart);

        // Frac 0.0 -> 0.5 at 120 BPM = 1000ms.
        // At Frac 0.5: BPM changes 120 -> 240 first, so STOP 96 (= 0.5 measure at 240 BPM = 500ms, NOT 1000ms!).
        // Note at Frac 0.5 gets pre-STOP arrival time = 1000ms.
        Assert.Equal(1000.0, timing.GetTime(0, 0.5), 3);

        // Frac 0.5 -> 1.0 at 240 BPM = 500ms, plus STOP 500ms => measure 1 starts at 1000 + 500 + 500 = 2000ms.
        Assert.Equal(2000.0, timing.GetTime(1, 0.0), 3);

        // Check note at frac 0.75 in measure 0: 1000 + 500 (stop) + 0.25 * 1000 = 1750ms.
        Assert.Equal(1750.0, timing.GetTime(0, 0.75), 3);
    }

    [Fact]
    public void Timing_StopAtMeasureStart_KeepsZeroFractionNoteAtPreStopTime()
    {
        string bms = """
            #BPM 120
            #STOP01 48
            #00009:0100
            """;

        var chart = BmsParser.ParseContent(bms);
        var timing = new BmsTiming(chart);

        // STOP 48 at 120 BPM = 500ms. Note at frac 0.0 is before the stop (0ms).
        Assert.Equal(0.0, timing.GetTime(0, 0.0), 3);
        // Note at frac 0.5 is after the stop: 500ms (stop) + 1000ms = 1500ms.
        Assert.Equal(1500.0, timing.GetTime(0, 0.5), 3);
    }

    [Fact]
    public void ParserAndTiming_RejectsInfinityNaNAndNonPositiveValues()
    {
        string bms = """
            #BPM 120
            #bpm01 Infinity
            #bpm02 NaN
            #bpm03 -100
            #stop01 Infinity
            #stop02 0
            #WAV01 Default.wav
            #00002:Infinity
            #00102:NaN
            #00202:-0.5
            #00008:01020300
            #00009:0102
            #00311:0100
            """;

        var chart = BmsParser.ParseContent(bms);
        Assert.Empty(chart.BpmDefs);
        Assert.Empty(chart.StopDefs);
        Assert.Equal(120.0, chart.InitialBpm);

        var timing = new BmsTiming(chart);
        // All invalid ratios fall back to 1.0, so measure 3 starts at 3 * 2000 = 6000ms.
        Assert.Equal(6000.0, timing.GetTime(3, 0.0), 3);
    }

    [Fact]
    public void Timing_BinarySearchWithManyBreakpointsAndOutOfRangeMeasure_IsExactAndSafe()
    {
        // 8 BPM changes in a single measure: 120 -> 240 -> 120 -> 240 ... every 1/8 measure
        string bms = """
            #BPM 120
            #BPM01 240
            #BPM02 120
            #00008:0001020102010201
            """;

        var chart = BmsParser.ParseContent(bms);
        var timing = new BmsTiming(chart);

        // Segment 0 (0/8..1/8 at 120): 250ms
        // Segment 1 (1/8..2/8 at 240): 125ms -> 375ms
        // Segment 2 (2/8..3/8 at 120): 250ms -> 625ms
        // Segment 3 (3/8..4/8 at 240): 125ms -> 750ms
        // Full measure: 4*250 + 4*125 = 1500ms
        Assert.Equal(0.0, timing.GetTime(0, 0.0), 3);
        Assert.Equal(250.0, timing.GetTime(0, 1.0 / 8.0), 3);
        Assert.Equal(375.0, timing.GetTime(0, 2.0 / 8.0), 3);
        Assert.Equal(625.0, timing.GetTime(0, 3.0 / 8.0), 3);
        Assert.Equal(750.0, timing.GetTime(0, 0.5), 3);
        // Midpoint inside segment 3 (3.5/8): 625 + 62.5 = 687.5ms
        Assert.Equal(687.5, timing.GetTime(0, 3.5 / 8.0), 3);

        // Out-of-range guards: negative returns 0, beyond MaxMeasure extrapolates at final BPM (240 = 1000ms/measure).
        Assert.Equal(0.0, timing.GetTime(-1, 0.5), 3);
        Assert.Equal(1500.0, timing.GetTime(1, 0.0), 3);
        Assert.Equal(2000.0, timing.GetTime(1, 0.5), 3);
    }

    [Fact]
    public void Timing_DeduplicatesSameTimestampAndConsecutiveIdenticalBpms()
    {
        string bms = """
            #BPM 120
            #BPM01 180
            #BPM02 180
            #00008:0100
            #00108:0200
            #00203:7800
            """;

        var chart = BmsParser.ParseContent(bms);
        var timing = new BmsTiming(chart);

        // Measure 0 frac 0 overrides initial 120 -> 180 at 0ms; measure 1 repeats 180 (skipped);
        // measure 2 changes to 0x78 = 120 BPM.
        Assert.Equal(2, timing.BpmTimeline.Count);
        Assert.Equal(0.0, timing.BpmTimeline[0].TimeMs, 3);
        Assert.Equal(180.0, timing.BpmTimeline[0].Bpm, 3);
        Assert.Equal(120.0, timing.BpmTimeline[1].Bpm, 3);
    }

    [Fact]
    public void Export_ExtremeTinyBpmOverflow_SkipsNonFiniteTimingPoint()
    {
        var chart = new BmsChart { Title = "TinyBpm", Artist = "Tester", InitialBpm = 120 };
        var timing = new BmsTiming(chart);
        timing.BpmTimeline.Add((1000.0, 1e-308));
        timing.BpmTimeline.Add((double.PositiveInfinity, 120.0));

        string outDir = Path.Combine(_tempDir, "TinyBpmSong");
        UnbeatableExporter.Export(chart, timing, new List<OutNote>(), new List<(double, bool)>(), outDir, "music.ogg", "Normal", "hwa");

        string content = File.ReadAllText(Path.Combine(outDir, "Normal.txt"));
        Assert.DoesNotContain("Infinity", content);
        Assert.DoesNotContain("NaN", content);
        Assert.Contains("0,500.000000,4,1,0,100,1,0", content);
    }

    [Theory]
    [InlineData("#00002:1e308")]
    [InlineData("#00103:01\n#00102:1e300")]
    [InlineData("#BPM01 1e-320\n#00008:01")]
    public void Convert_OverflowingTiming_SkipsOnlyOutOfRangeHits(string overflowLine)
    {
        var chart = BmsParser.ParseContent(
            "#BPM 120\n#WAV01 Default.wav\n#WAV02 Flip.wav\n" + overflowLine +
            "\n#00011:01\n#00018:02\n#00911:01\n#00918:02\n");
        var timing = new BmsTiming(chart);
        var warnings = new List<string>();

        var notes = ChartConversion.BuildNotes(chart, timing, "Overflow", warnings.Add);
        var flips = ChartConversion.CollectChannel18Events(chart, timing, "Overflow", warnings.Add);

        Assert.Equal(0.0, Assert.Single(notes).TimeMs, 3);
        Assert.Equal(0.0, Assert.Single(flips).TimeMs, 3);
        Assert.Equal(2, warnings.Count(w => w.Contains("out-of-range time")));

        string outDir = Path.Combine(_tempDir, "OverflowSong");
        UnbeatableExporter.Export(chart, timing, notes, flips, outDir, "music.ogg", "Normal", "hwa");
        string content = File.ReadAllText(Path.Combine(outDir, "Normal.txt"));
        Assert.DoesNotContain("Infinity", content);
        Assert.DoesNotContain("NaN", content);
    }

    [Fact]
    public void Timing_EmptyMeasuresBeforeNote_MatchExactFormula()
    {
        var chart = new BmsChart { InitialBpm = 120 };
        chart.WavDefs["01"] = "Default.wav";
        chart.AddChannelData(5, "11", "0100");

        var timing = new BmsTiming(chart);
        // Measures 0..4 are missing from chart.Measures (2000ms each at 120 BPM).
        Assert.Equal(10000.0, timing.GetTime(5, 0.0), 3);
        Assert.Equal(11000.0, timing.GetTime(5, 0.5), 3);
    }

    [Fact]
    public void Timing_GetTime_NonFiniteFraction_ReturnsNaN()
    {
        var chart = BmsParser.ParseContent("#BPM 120\n#WAV01 Default.wav\n#00011:01");
        var timing = new BmsTiming(chart);

        Assert.True(double.IsNaN(timing.GetTime(0, double.NaN)));
        Assert.True(double.IsNaN(timing.GetTime(0, double.PositiveInfinity)));
    }

    [Fact]
    public void Timing_BpmTimeline_SkipsOverflowingNonFiniteTimePoints()
    {
        var chart = BmsParser.ParseContent(
            "#BPM 120\n#BPM01 180\n#00002:1e308\n#00108:01\n#00208:01");
        var timing = new BmsTiming(chart);

        Assert.All(timing.BpmTimeline, point =>
        {
            Assert.False(double.IsNaN(point.TimeMs) || double.IsInfinity(point.TimeMs));
            Assert.False(double.IsNaN(point.Bpm) || double.IsInfinity(point.Bpm));
        });
    }

    [Fact]
    public void BmsParser_InitialBpmWithTabsAndSpaces_ParsesAccurately()
    {
        var chart = BmsParser.ParseContent("#BPM\t  187.5  \t\n#BPM01\t  200.25  \t\n#STOP01\t  48  \t\n");
        Assert.Equal(187.5, chart.InitialBpm, 3);
        Assert.Equal(200.25, chart.BpmDefs["01"], 3);
        Assert.Equal(48.0, chart.StopDefs["01"], 3);
    }

    [Fact]
    public void BmsTiming_SingleEventAndEmptyTokens_ComputesExpectedMeasureTime()
    {
        var chart = BmsParser.ParseContent("#BPM 120\n#00003:0000\n#00103:F0\n");
        var timing = new BmsTiming(chart);
        Assert.Equal(2000.0, timing.GetTime(1, 0.0), 3);
        Assert.Equal(3000.0, timing.GetTime(2, 0.0), 3); // measure 1 runs at 0xF0 = 240 BPM (1000ms)
    }

    [Fact]
    public void BmsTiming_ExtrapolatesBeyondRatioChangedMeasureAtDefaultLengthAndFinalBpm()
    {
        string bms = """
            #BPM 120
            #BPM01 240
            #00002:0.5
            #00008:0001
            """;
        var chart = BmsParser.ParseContent(bms);
        var timing = new BmsTiming(chart);
        // Measure 0 (ratio 0.5): 0..0.25 at 120 BPM = 500ms, 0.25..0.5 at 240 BPM = 250ms -> ends at 750ms.
        // Measures 1, 2, 3 extrapolate at full ratio (1.0) and final BPM 240 (1000ms/measure).
        Assert.Equal(750.0, timing.GetTime(1, 0.0), 3);
        Assert.Equal(3750.0, timing.GetTime(4, 0.0), 3);
        Assert.Equal(4250.0, timing.GetTime(4, 0.5), 3);
    }
}
