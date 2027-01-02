using System.Text;
using BmsToUnbeatable;
using UnbeatableCustomMode;
using Xunit;

namespace UNBEATABLE.Tests;

/// <summary>변환 전체 흐름</summary>
public sealed partial class BmsConversionTests
{
    [Fact]
    public void ModMetadata_VersionConstantsAreConsistent()
    {
        Assert.True(Version.TryParse(ModMetadata.Version, out var v));
        Assert.Equal(ModMetadata.Version + ".0", ModMetadata.AssemblyVersion);
        Assert.Equal("v" + ModMetadata.Version, ModMetadata.CacheFormatVersion);
        Assert.True(v.Major >= 0 && v.Minor >= 0 && v.Build >= 0);
    }

    [Fact]
    public void FullPipeline_ExportsAllNineNoteTypesAndChannel18EventsCorrectly()
    {
        string bms = """
            #TITLE AllTypes
            #ARTIST Tester
            #GENRE Rock
            #BPM 120
            #WAV01 Default.wav
            #WAV02 Dodge.wav
            #WAV03 Setpiece.wav
            #WAV04 Hold.wav
            #WAV05 Hold_end.wav
            #WAV06 Double.wav
            #WAV07 Double end.wav
            #WAV08 Spam.wav
            #WAV09 Spam_end.wav
            #WAV0A Freestyle.wav
            #WAV0B Nothing.wav
            #WAV0C Brawl.wav
            #WAV0D Flip.wav
            #00016:0102030C
            #00112:04050607
            #00211:08090A0B
            #00218:0D0B0000
            """;

        var chart = BmsParser.ParseContent(bms);
        var timing = new BmsTiming(chart);
        var warnings = new List<string>();
        var notes = ChartConversion.BuildNotes(chart, timing, "AllTypes", warnings.Add);
        var ch18 = ChartConversion.CollectChannel18Events(chart, timing, "AllTypes", warnings.Add);

        Assert.Empty(warnings);
        Assert.Equal(9, notes.Count);
        Assert.Equal(2, ch18.Count);
        Assert.True(ch18[0].IsRealTurn);
        Assert.False(ch18[1].IsRealTurn);

        string outDir = Path.Combine(_tempDir, "AllTypes");
        UnbeatableExporter.Export(chart, timing, notes, ch18, outDir, "music.ogg", "UNBEATABLE", "Tester");

        string content = File.ReadAllText(Path.Combine(outDir, "UNBEATABLE.txt"));
        Assert.Contains("200,192,0,1,0,0:0:0:0:", content);       // Default (Right Top)
        Assert.Contains("200,192,500,1,2,0:0:0:0:", content);     // Dodge (Whistle=2)
        Assert.Contains("200,192,1000,1,4,0:0:0:0:", content);    // Setpiece (Finish=4)
        Assert.Contains("200,192,1500,1,0,3:0:0:0:", content);    // Brawl (hitSample[0]=3)
        Assert.Contains("300,192,2000,128,0,2500:0:0:0:0:", content); // Hold (Low, type=128)
        Assert.Contains("300,192,3000,128,2,3500:0:0:0:0:", content); // Double (Low, Whistle=2)
        Assert.Contains("480,192,4000,128,4,4500:0:0:0:0:", content); // Spam (Mid, Finish=4)
        Assert.Contains("380,192,4000,1,0,0:0:0:0:", content);    // Channel 18 Flip (real turn)
        Assert.Contains("380,192,4500,1,2,0:0:0:0:", content);    // Channel 18 Nothing (center flourish)
    }

    [Fact]
    public void FullPipeline_LargeChartStressTest_CompletesQuicklyWithoutNonFiniteValues()
    {
        var sb = new StringBuilder(128 * 1024);
        sb.AppendLine("#TITLE Stress500");
        sb.AppendLine("#ARTIST Bench");
        sb.AppendLine("#BPM 150");
        sb.AppendLine("#WAV01 Default.wav");
        sb.AppendLine("#BPM01 180");
        sb.AppendLine("#BPM02 140");
        sb.AppendLine("#STOP01 24");

        for (int m = 0; m < 500; m++)
        {
            if (m % 5 == 0) sb.AppendLine($"#{m:D3}08:0102");
            if (m % 10 == 0) sb.AppendLine($"#{m:D3}09:0001");
            sb.AppendLine($"#{m:D3}11:01010101");
            sb.AppendLine($"#{m:D3}14:01010101");
        }

        var sw = System.Diagnostics.Stopwatch.StartNew();
        var chart = BmsParser.ParseContent(sb.ToString());
        var timing = new BmsTiming(chart);
        var notes = ChartConversion.BuildNotes(chart, timing, "Stress500");
        var ch18 = ChartConversion.CollectChannel18Events(chart, timing, "Stress500");
        string outDir = Path.Combine(_tempDir, "Stress500");
        UnbeatableExporter.Export(chart, timing, notes, ch18, outDir, "music.ogg", "Hard", "Bench");
        sw.Stop();

        Assert.Equal(4000, notes.Count);
        Assert.All(notes, n => Assert.True(!double.IsNaN(n.TimeMs) && !double.IsInfinity(n.TimeMs)));
        Assert.True(File.Exists(Path.Combine(outDir, "Hard.txt")));
        Assert.True(sw.ElapsedMilliseconds < 2000, $"Expected < 2000ms, took {sw.ElapsedMilliseconds}ms");
    }

    [Theory]
    [InlineData("music.OGG", true, false)]
    [InlineData("bgm.mp3", true, false)]
    [InlineData("song.Wav", true, false)]
    [InlineData("chart.BMS", false, true)]
    [InlineData("chart.bme", false, true)]
    [InlineData("chart.BML", false, true)]
    [InlineData("._chart.bms", false, false)]
    [InlineData(@"C:\hwa\song\._music.ogg", false, false)]
    [InlineData(@"C:\hwa\._song\chart.bms", false, true)]
    [InlineData("notes.txt", false, false)]
    [InlineData("", false, false)]
    [InlineData(null, false, false)]
    public void ChartConversion_ExtensionHelpers_MatchCaseInsensitively(string path, bool isAudio, bool isBms)
    {
        Assert.Equal(isAudio, ChartConversion.IsAudioFile(path));
        Assert.Equal(isBms, ChartConversion.IsBmsFile(path));
    }

    [Fact]
    public void ChartConversion_NullSafetyHelpers_DoNotThrow()
    {
        Assert.Null(ChartConversion.SelectAudioFile(null));
        Assert.Null(ChartConversion.FindStageCover(null, new[] { "cover.png" }));
        Assert.Null(ChartConversion.FindStageCover(_tempDir, null));
        Assert.Empty(ChartConversion.SelectStaleChartFiles(null, null));
        Assert.Empty(ChartConversion.SelectStaleChartFiles(new[] { Path.Combine(_tempDir, "Hard.txt") }, null).Skip(1));
        Assert.False(ChartConversion.KeepsPreviousChart(null, new HashSet<string> { "Hard" }));
        Assert.Equal(string.Empty, ChartConversion.StripHoldEndSuffix(null));
    }

    [Fact]
    public void ChartConversion_And_BmsTiming_GuardNullInputs()
    {
        var chart = new BmsChart { InitialBpm = 120 };
        var timing = new BmsTiming(chart);

        Assert.Throws<ArgumentNullException>(() => new BmsTiming(null));
        Assert.Empty(ChartConversion.BuildNotes(null, timing, "Song"));
        Assert.Empty(ChartConversion.BuildNotes(chart, null, "Song"));
        Assert.Empty(ChartConversion.CollectChannel18Events(null, timing, "Song"));
        Assert.Empty(ChartConversion.CollectChannel18Events(chart, null, "Song"));

        string warning = null;
        Assert.Equal(ChartConversion.FallbackDifficulty, ChartConversion.ResolveDifficulty(" ", "Song", msg => warning = msg));
        Assert.NotNull(warning);
    }

    [Fact]
    public void BmsConversion_UnderCommaDecimalCulture_ProducesInvariantOutput()
    {
        var prev = System.Globalization.CultureInfo.CurrentCulture;
        try
        {
            System.Globalization.CultureInfo.CurrentCulture = new System.Globalization.CultureInfo("de-DE");
            string bms = "#TITLE CultureTest\n#BPM 128.5\n#WAV01 Hold.wav\n#WAV02 Hold_end.wav\n#00011:0102\n";
            var chart = BmsParser.ParseContent(bms);
            var timing = new BmsTiming(chart);
            var notes = ChartConversion.BuildNotes(chart, timing, "CultureTest");

            string outDir = Path.Combine(_tempDir, "CultureSong");
            UnbeatableExporter.Export(chart, timing, notes, new List<(double, bool)>(), outDir, "music.ogg", "Hard", "hwa");

            string content = File.ReadAllText(Path.Combine(outDir, "Hard.txt"));
            Assert.Contains("0,466.926070,4,1,0,100,1,0", content);
            Assert.DoesNotContain("466,926", content);
        }
        finally
        {
            System.Globalization.CultureInfo.CurrentCulture = prev;
        }
    }

    [Theory]
    [InlineData("dir/sub\\._music.ogg", false, false)]
    [InlineData("dir/._sub\\music.ogg", true, false)]
    [InlineData("dir\\sub/._chart.bme", false, false)]
    [InlineData("dir\\._sub/chart.bme", false, true)]
    public void ExtensionHelpers_HandleMixedSeparatorsWithAppleDouble(string path, bool isAudio, bool isBms)
    {
        Assert.Equal(isAudio, ChartConversion.IsAudioFile(path));
        Assert.Equal(isBms, ChartConversion.IsBmsFile(path));
    }

    [Theory]
    [InlineData("Hard.txt", true)]
    [InlineData("easy.TXT", true)]
    [InlineData("._Hard.txt", true)]
    [InlineData("Hard.txt.tmp", false)]
    [InlineData("music.ogg", false)]
    [InlineData("", false)]
    [InlineData(null, false)]
    public void HasTxtExtension_IncludesAppleDoubleAndMatchesCaseInsensitively(string path, bool expected)
    {
        Assert.Equal(expected, ChartConversion.HasTxtExtension(path));
    }

    [Fact]
    public void LegacyTextDecoder_HandlesNullEmptyAndReturnsNullForDamagedUtf8()
    {
        Assert.Null(LegacyTextDecoder.Decode(null, preferJapanese: true));
        Assert.Null(LegacyTextDecoder.Decode(Array.Empty<byte>(), preferJapanese: true));

        byte[] damagedUtf8 = Encoding.UTF8.GetBytes("하얀 그리움과 봄날의 노래");
        damagedUtf8[^1] = 0x20;
        Assert.Null(LegacyTextDecoder.Decode(damagedUtf8, preferJapanese: true));
    }
}
