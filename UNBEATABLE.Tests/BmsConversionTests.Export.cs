using System.Text;
using BmsToUnbeatable;
using UnbeatableCustomMode;
using Xunit;

namespace UNBEATABLE.Tests;

/// <summary>노트 짝짓기와 결과 파일</summary>
public sealed partial class BmsConversionTests
{
    [Fact]
    public void Export_EqualTimestampFlipAndLeftNote_OrdersFlipBeforeNoteWithoutDoubleFlip()
    {
        var chart = new BmsChart { Title = "FlipTest", Artist = "Tester", InitialBpm = 120 };
        var timing = new BmsTiming(chart);

        // Start on Right (0). At 1000ms, a Left-side note (SideIndex=1) and a real Flip (IsRealTurn=true) occur simultaneously.
        // Expected: single Flip (380,192,1000,1,0,...) followed by the note (200,192,1000,1,0,...),
        // leaving currentSide == 1 so a second Left-side note at 2000ms does NOT need another Flip.
        var notes = new List<OutNote>
        {
            new() { TimeMs = 1000, HeightIndex = 0, SideIndex = 1, IsHoldType = false, HitSound = 0 },
            new() { TimeMs = 2000, HeightIndex = 0, SideIndex = 1, IsHoldType = false, HitSound = 0 },
        };
        var flips = new List<(double TimeMs, bool IsRealTurn)>
        {
            (1000, true)
        };

        string outDir = Path.Combine(_tempDir, "FlipSong");
        UnbeatableExporter.Export(chart, timing, notes, flips, outDir, "music.ogg", "Hard", "Tester");

        string[] lines = File.ReadAllLines(Path.Combine(outDir, "Hard.txt"));
        int hitObjStart = Array.IndexOf(lines, "[HitObjects]") + 1;
        string[] hitObjects = lines[hitObjStart..];

        Assert.Equal(3, hitObjects.Length);
        Assert.StartsWith("380,192,1000,1,0,", hitObjects[0]);
        Assert.StartsWith("200,192,1000,1,0,", hitObjects[1]);
        Assert.StartsWith("200,192,2000,1,0,", hitObjects[2]);
    }

    [Fact]
    public void Export_EmptyTitle_FallsBackToSongFolderName()
    {
        var chart = new BmsChart { Title = "   ", Artist = "Artist", InitialBpm = 120 };
        var timing = new BmsTiming(chart);
        string outDir = Path.Combine(_tempDir, "MyFallbackSong");

        UnbeatableExporter.Export(chart, timing, new List<OutNote>(), new List<(double, bool)>(), outDir, "music.ogg", "Normal", "hwa");

        string content = File.ReadAllText(Path.Combine(outDir, "Normal.txt"));
        Assert.Contains("Title:MyFallbackSong", content);
        Assert.Contains("TitleUnicode:MyFallbackSong", content);
    }

    [Fact]
    public void BuildNotes_SupportsUnderscoreEndAndCaseInsensitiveHoldPairing()
    {
        string bms = """
            #BPM 120
            #wav01 Hold.wav
            #wav02 hold_end.wav
            #wav03 Double.wav
            #wav04 DOUBLE END.wav
            #00011:0102
            #00012:0304
            #00013:0100
            """;

        var chart = BmsParser.ParseContent(bms);
        var timing = new BmsTiming(chart);
        var warnings = new List<string>();

        var notes = ChartConversion.BuildNotes(chart, timing, "HoldTest", warnings.Add);

        Assert.Equal(2, notes.Count);
        Assert.True(notes[0].IsHoldType);
        Assert.Equal(0.0, notes[0].TimeMs, 3);
        Assert.Equal(1000.0, notes[0].EndTimeMs!.Value, 3);
        Assert.Equal(0, notes[0].HitSound);

        Assert.True(notes[1].IsHoldType);
        Assert.Equal(0.0, notes[1].TimeMs, 3);
        Assert.Equal(1000.0, notes[1].EndTimeMs!.Value, 3);
        Assert.Equal(2, notes[1].HitSound);

        // Unmatched start on channel 13 produces a warning and is dropped.
        Assert.Single(warnings);
        Assert.Contains("unmatched", warnings[0], StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void BuildNotes_IgnoresZeroLengthHoldEndAtSameTimestamp()
    {
        string bms = """
            #BPM 24
            #WAV01 Hold.wav
            #WAV02 Hold_end.wav
            #00102:1e-20
            #00111:0100
            #00211:0202
            """;

        var chart = BmsParser.ParseContent(bms);
        var timing = new BmsTiming(chart);
        var warnings = new List<string>();

        var notes = ChartConversion.BuildNotes(chart, timing, "ZeroLenHold", warnings.Add);

        // Measure 1 starts at 10000ms; measure 2 starts at 10000.0 + 1e-20*10000 == 10000.0ms in double.
        // The first Hold_end at 10000.0ms is ignored (hit.TimeMs <= start.TimeMs), so Hold pairs with 15000.0ms.
        Assert.Single(notes);
        Assert.True(notes[0].IsHoldType);
        Assert.Equal(10000.0, notes[0].TimeMs, 3);
        Assert.Equal(15000.0, notes[0].EndTimeMs!.Value, 3);
        Assert.Single(warnings);
        Assert.Contains("not after pending start", warnings[0], StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Export_SanitizesNewlinesInMetadataAndLeavesNoTmpFile()
    {
        var chart = new BmsChart
        {
            Title = "Line1\r\nLine2",
            Artist = "Art\nist",
            Genre = "Gen\rre",
            InitialBpm = 120
        };
        var timing = new BmsTiming(chart);
        string outDir = Path.Combine(_tempDir, "SanitizeSong");

        UnbeatableExporter.Export(chart, timing, new List<OutNote>(), new List<(double, bool)>(), outDir, "music.ogg", "Hard", "Cre\nator");

        string txtPath = Path.Combine(outDir, "Hard.txt");
        Assert.True(File.Exists(txtPath));
        Assert.False(File.Exists(txtPath + ".tmp"));

        string content = File.ReadAllText(txtPath);
        Assert.Contains("Title:Line1  Line2", content);
        Assert.Contains("Artist:Art ist", content);
        Assert.Contains("Creator:Cre ator", content);
        Assert.Contains("Source:Gen re", content);
    }

    [Fact]
    public void BuildNotes_HandlesQuotedAndSubdirWavPathsWithoutThrowing()
    {
        string bms = """
            #BPM 120
            #WAV01 "Default.wav"
            #WAV02 sfx/sub\Hold.ogg
            #WAV03 "sfx/Hold_end.ogg"
            #WAV04 bad|name<>.wav
            #00011:01020304
            """;

        var chart = BmsParser.ParseContent(bms);
        var timing = new BmsTiming(chart);
        var warnings = new List<string>();

        var notes = ChartConversion.BuildNotes(chart, timing, "PathSafety", warnings.Add);

        Assert.Equal(2, notes.Count);
        Assert.False(notes[0].IsHoldType);
        Assert.True(notes[1].IsHoldType);
        Assert.Equal(500.0, notes[1].TimeMs, 3);
        Assert.Equal(1000.0, notes[1].EndTimeMs!.Value, 3);
        Assert.Single(warnings);
        Assert.Contains("unknown note type", warnings[0], StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Export_DirectCall_SkipsOutOfRangeNoteAndFlipAndInvalidHoldEnd()
    {
        var chart = new BmsChart { Title = "DirectExportGuard", Artist = "Tester", InitialBpm = 120 };
        var timing = new BmsTiming(chart);
        var notes = new List<OutNote>
        {
            new() { TimeMs = double.NaN, HeightIndex = 0, SideIndex = 0 },
            new() { TimeMs = -5.0, HeightIndex = 0, SideIndex = 0 },
            new() { TimeMs = (double)int.MaxValue + 1.0, HeightIndex = 0, SideIndex = 0 },
            new() { TimeMs = 1000.0, HeightIndex = 1, SideIndex = 0, IsHoldType = true, EndTimeMs = double.PositiveInfinity },
            new() { TimeMs = 1500.0, HeightIndex = 1, SideIndex = 0, IsHoldType = true, EndTimeMs = 1500.0 },
            new() { TimeMs = 2000.0, HeightIndex = 0, SideIndex = 0, IsHoldType = false },
            new() { TimeMs = 3000.0, HeightIndex = 2, SideIndex = 0, IsHoldType = true, EndTimeMs = 3500.0 },
        };
        var flips = new List<(double TimeMs, bool IsRealTurn)>
        {
            (double.PositiveInfinity, true),
            (-10.0, false),
            (2500.0, false),
        };

        string outDir = Path.Combine(_tempDir, "DirectExportGuardSong");
        UnbeatableExporter.Export(chart, timing, notes, flips, outDir, "music.ogg", "Hard", "Tester");

        string[] lines = File.ReadAllLines(Path.Combine(outDir, "Hard.txt"));
        int hitObjStart = Array.IndexOf(lines, "[HitObjects]") + 1;
        string[] hitObjects = lines[hitObjStart..];

        Assert.Equal(3, hitObjects.Length);
        Assert.StartsWith("200,192,2000,1,0,", hitObjects[0]);
        Assert.StartsWith("380,192,2500,1,2,", hitObjects[1]);
        Assert.StartsWith("480,192,3000,128,0,3500:", hitObjects[2]);
    }

    [Fact]
    public void Export_DirectCall_SkipsInvalidSideIndexAndAtomicallyReplacesExistingTxt()
    {
        var chart = new BmsChart { Title = "ReplaceTest", Artist = "Tester", InitialBpm = 120 };
        var timing = new BmsTiming(chart);
        string outDir = Path.Combine(_tempDir, "ReplaceSong");

        UnbeatableExporter.Export(
            chart,
            timing,
            new List<OutNote> { new() { TimeMs = 1000.0, HeightIndex = 0, SideIndex = 0 } },
            new List<(double, bool)>(),
            outDir,
            "music.ogg",
            "Hard",
            "Tester");

        UnbeatableExporter.Export(
            chart,
            timing,
            new List<OutNote>
            {
                new() { TimeMs = 500.0, HeightIndex = 0, SideIndex = 2 }, // invalid side index
                new() { TimeMs = 2000.0, HeightIndex = 0, SideIndex = 0 },
            },
            new List<(double, bool)>(),
            outDir,
            "music.ogg",
            "Hard",
            "Tester");

        string txtPath = Path.Combine(outDir, "Hard.txt");
        Assert.False(File.Exists(txtPath + ".tmp"));
        string[] lines = File.ReadAllLines(txtPath);
        string[] hitObjects = lines[(Array.IndexOf(lines, "[HitObjects]") + 1)..];
        var onlyLine = Assert.Single(hitObjects);
        Assert.StartsWith("200,192,2000,1,0,", onlyLine);
    }

    [Fact]
    public void Export_DirectCall_SkipsHoldNoteWithoutEndTime()
    {
        var chart = new BmsChart { Title = "MissingHoldEnd", Artist = "Tester", InitialBpm = 120 };
        var timing = new BmsTiming(chart);
        var notes = new List<OutNote>
        {
            new() { TimeMs = 1000.0, HeightIndex = 0, SideIndex = 0, IsHoldType = true, EndTimeMs = null },
            new() { TimeMs = 2000.0, HeightIndex = 1, SideIndex = 0, IsHoldType = false, EndTimeMs = null },
        };

        string outDir = Path.Combine(_tempDir, "MissingHoldEndSong");
        UnbeatableExporter.Export(chart, timing, notes, new List<(double, bool)>(), outDir, "music.ogg", "Hard", "Tester");

        string[] lines = File.ReadAllLines(Path.Combine(outDir, "Hard.txt"));
        string[] hitObjects = lines[(Array.IndexOf(lines, "[HitObjects]") + 1)..];
        var onlyLine = Assert.Single(hitObjects);
        Assert.StartsWith("300,192,2000,1,0,", onlyLine);
    }

    [Fact]
    public void Export_OverwritesReadOnlyTxtAndReadOnlyTmpFile()
    {
        string outDir = Path.Combine(_tempDir, "ReadOnlyExport");
        Directory.CreateDirectory(outDir);
        string txtPath = Path.Combine(outDir, "Hard.txt");
        string tmpPath = txtPath + ".tmp";
        File.WriteAllText(txtPath, "old");
        File.WriteAllText(tmpPath, "stale");
        File.SetAttributes(txtPath, FileAttributes.ReadOnly);
        File.SetAttributes(tmpPath, FileAttributes.ReadOnly);

        try
        {
            var chart = new BmsChart { Title = "NewTitle", Artist = "Tester", InitialBpm = 120 };
            var timing = new BmsTiming(chart);
            UnbeatableExporter.Export(
                chart,
                timing,
                new List<OutNote> { new() { TimeMs = 500.0, HeightIndex = 0, SideIndex = 0 } },
                null,
                outDir,
                "music.ogg",
                "Hard",
                "Tester");

            Assert.False(File.Exists(tmpPath));
            string content = File.ReadAllText(txtPath);
            Assert.Contains("Title:NewTitle", content);
            Assert.Contains("200,192,500,1,0,", content);
        }
        finally
        {
            if (File.Exists(txtPath)) File.SetAttributes(txtPath, FileAttributes.Normal);
            if (File.Exists(tmpPath)) File.SetAttributes(tmpPath, FileAttributes.Normal);
        }
    }

    [Fact]
    public void UnbeatableExporter_Export_GuardsNullAndEmptyArguments()
    {
        var chart = new BmsChart { Title = "GuardTest", InitialBpm = 120 };
        var timing = new BmsTiming(chart);
        string outDir = Path.Combine(_tempDir, "ExportGuard");

        Assert.Throws<ArgumentNullException>(() => UnbeatableExporter.Export(null, timing, null, null, outDir, "music.ogg", "Hard", "hwa"));
        Assert.Throws<ArgumentNullException>(() => UnbeatableExporter.Export(chart, null, null, null, outDir, "music.ogg", "Hard", "hwa"));
        Assert.Throws<ArgumentException>(() => UnbeatableExporter.Export(chart, timing, null, null, " ", "music.ogg", "Hard", "hwa"));
        Assert.Throws<ArgumentException>(() => UnbeatableExporter.Export(chart, timing, null, null, outDir, "music.ogg", " ", "hwa"));

        UnbeatableExporter.Export(chart, timing, null, null, outDir, "music.ogg", "Hard", "hwa");
        Assert.True(File.Exists(Path.Combine(outDir, "Hard.txt")));
    }

    [Fact]
    public void Export_SanitizesNulCharactersInMetadataHeaders()
    {
        var chart = new BmsChart
        {
            Title = "Title\0Zero",
            Artist = "Art\0ist",
            Genre = "Gen\0re",
            InitialBpm = 120
        };
        var timing = new BmsTiming(chart);
        string outDir = Path.Combine(_tempDir, "NulSanitizeSong");

        UnbeatableExporter.Export(chart, timing, new List<OutNote>(), null, outDir, "mus\0ic.ogg", "Hard", "Cre\0ator");

        string content = File.ReadAllText(Path.Combine(outDir, "Hard.txt"));
        Assert.DoesNotContain("\0", content, StringComparison.Ordinal);
        Assert.Contains("Title:TitleZero", content);
        Assert.Contains("Artist:Artist", content);
        Assert.Contains("Source:Genre", content);
        Assert.Contains("Creator:Creator", content);
        Assert.Contains("AudioFilename: music.ogg", content);
    }

    [Fact]
    public void UnbeatableExporter_ClearReadOnlyAndTryDeleteTempFile_HandleEdgeCases()
    {
        UnbeatableExporter.ClearReadOnly(null);
        UnbeatableExporter.ClearReadOnly("   ");
        UnbeatableExporter.TryDeleteTempFile(null);
        UnbeatableExporter.TryDeleteTempFile("   ");
        UnbeatableExporter.TryDeleteTempFile(Path.Combine(_tempDir, "missing.tmp"));

        string tmpPath = Path.Combine(_tempDir, "ro_cleanup.tmp");
        File.WriteAllText(tmpPath, "temp");
        File.SetAttributes(tmpPath, FileAttributes.ReadOnly);

        UnbeatableExporter.TryDeleteTempFile(tmpPath);
        Assert.False(File.Exists(tmpPath));
    }

    [Fact]
    public void Export_DirectCall_SkipsInvalidHeightIndexAndHoldEndBeforeStart()
    {
        var chart = new BmsChart { Title = "HeightAndHoldGuard", Artist = "Tester", InitialBpm = 120 };
        var timing = new BmsTiming(chart);
        var notes = new List<OutNote>
        {
            new() { TimeMs = 100.0, HeightIndex = -1, SideIndex = 0 },
            new() { TimeMs = 200.0, HeightIndex = 3, SideIndex = 0 },
            new() { TimeMs = 300.0, HeightIndex = 0, SideIndex = 0, IsHoldType = true, EndTimeMs = 250.0 },
            new() { TimeMs = 400.0, HeightIndex = 0, SideIndex = 0, IsHoldType = false, EndTimeMs = null },
        };

        string outDir = Path.Combine(_tempDir, "HeightAndHoldGuardSong");
        UnbeatableExporter.Export(chart, timing, notes, null, outDir, "music.ogg", "Hard", "Tester");

        string[] lines = File.ReadAllLines(Path.Combine(outDir, "Hard.txt"));
        string[] hitObjects = lines[(Array.IndexOf(lines, "[HitObjects]") + 1)..];
        var onlyLine = Assert.Single(hitObjects);
        Assert.StartsWith("200,192,400,1,0,", onlyLine);
    }

    [Fact]
    public void BuildNotes_PreservesOrderForBothSortedTapsAndOverlappingHolds()
    {
        string tapOnly = """
            #BPM 120
            #WAV01 Default.wav
            #00011:01010101
            #00012:01000100
            """;
        var tapChart = BmsParser.ParseContent(tapOnly);
        var tapNotes = ChartConversion.BuildNotes(tapChart, new BmsTiming(tapChart), "TapOnly");
        Assert.Equal(6, tapNotes.Count);
        for (int i = 1; i < tapNotes.Count; i++)
            Assert.True(tapNotes[i].TimeMs >= tapNotes[i - 1].TimeMs);

        // Hold starts at 0ms and ends at 1500ms while taps occur at 500ms and 1000ms.
        string overlapping = """
            #BPM 120
            #WAV01 Hold.wav
            #WAV02 Hold_end.wav
            #WAV03 Default.wav
            #00011:01000002
            #00012:00030300
            """;
        var holdChart = BmsParser.ParseContent(overlapping);
        var holdNotes = ChartConversion.BuildNotes(holdChart, new BmsTiming(holdChart), "OverlappingHold");
        Assert.Equal(3, holdNotes.Count);
        Assert.True(holdNotes[0].IsHoldType);
        Assert.Equal(0.0, holdNotes[0].TimeMs, 3);
        Assert.Equal(1500.0, holdNotes[0].EndTimeMs!.Value, 3);
        Assert.Equal(500.0, holdNotes[1].TimeMs, 3);
        Assert.Equal(1000.0, holdNotes[2].TimeMs, 3);
    }

    [Fact]
    public void UnbeatableExporter_ReplaceFileAtomically_MovesWhenTargetDoesNotExist()
    {
        string tmp = Path.Combine(_tempDir, "new_target.txt.tmp");
        string target = Path.Combine(_tempDir, "new_target.txt");
        File.WriteAllText(tmp, "payload");

        UnbeatableExporter.ReplaceFileAtomically(tmp, target);

        Assert.False(File.Exists(tmp));
        Assert.True(File.Exists(target));
        Assert.Equal("payload", File.ReadAllText(target));
    }
}
