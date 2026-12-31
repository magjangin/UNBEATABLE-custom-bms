using System.Text;
using BmsToUnbeatable;
using UnbeatableCustomMode;
using Xunit;

namespace UNBEATABLE.Tests;

public sealed class BmsConversionTests : IDisposable
{
    private readonly string _tempDir;

    public BmsConversionTests()
    {
        _tempDir = Path.Combine(Path.GetTempPath(), "UnbeatableTests_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_tempDir);
    }

    public void Dispose()
    {
        if (Directory.Exists(_tempDir))
        {
            Directory.Delete(_tempDir, recursive: true);
        }
    }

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
    public void Parse_ReadsChartWhileAnotherProgramKeepsItOpen()
    {
        string path = Path.Combine(_tempDir, "open.bms");
        File.WriteAllText(path, "#TITLE 봄날\n#BPM 150\n");
        using var editor = new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.ReadWrite);
        Assert.Equal("봄날", BmsParser.Parse(path).Title);
        Assert.StartsWith("#TITLE 봄날", BmsParser.ReadBmsText(path));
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
    public void Parser_MergesDuplicateMeasureChannelLinesUsingLcm()
    {
        string bms = """
            #BPM 120
            #WAV01 Default.wav
            #WAV02 Dodge.wav
            #00011:0100
            #00011:000200
            """;

        var chart = BmsParser.ParseContent(bms);
        var tokens = chart.GetChannel(0, "11");

        // Line 1: 2 slots (01 at 0/2 = 0/6). Line 2: 3 slots (02 at 1/3 = 2/6). LCM = 6 slots.
        Assert.Equal(new[] { "01", "00", "02", "00", "00", "00" }, tokens);

        var timing = new BmsTiming(chart);
        var notes = ChartConversion.BuildNotes(chart, timing, "MergeTest");
        Assert.Equal(2, notes.Count);
        Assert.Equal(0.0, notes[0].TimeMs, 3);
        Assert.Equal(2000.0 / 3.0, notes[1].TimeMs, 3);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Parser_DecodesUtf8KoreanBmsWithoutMojibake(bool withBom)
    {
        string bms = """
            #TITLE 안녕하세요 UNBEATABLE
            #ARTIST 화영왕
            #GENRE 리듬게임
            #BPM 140
            #WAV01 Default.wav
            #00011:0100
            """;

        string filePath = Path.Combine(_tempDir, withBom ? "korean_bom.bms" : "korean_nobom.bms");
        File.WriteAllText(filePath, bms, new UTF8Encoding(encoderShouldEmitUTF8Identifier: withBom));

        var chart = BmsParser.Parse(filePath);

        Assert.Equal("안녕하세요 UNBEATABLE", chart.Title);
        Assert.Equal("화영왕", chart.Artist);
        Assert.Equal("리듬게임", chart.Genre);
    }

    [Fact]
    public void Parser_FallsBackToShiftJisWhenBytesAreNotValidUtf8()
    {
        string bms = "#TITLE 桜の季節\r\n#ARTIST テスト\r\n#BPM 150\r\n";
        string filePath = Path.Combine(_tempDir, "sjis.bms");
        byte[] sjisBytes = Encoding.GetEncoding("shift_jis").GetBytes(bms);
        File.WriteAllBytes(filePath, sjisBytes);

        var chart = BmsParser.Parse(filePath);

        Assert.Equal("桜の季節", chart.Title);
        Assert.Equal("テスト", chart.Artist);
    }

    [Theory]
    [InlineData(949, "봄날")]
    [InlineData(949, "하얀 그리움")]
    [InlineData(949, "ㅋㅋㅋ 노래")]
    [InlineData(932, "あ")]
    [InlineData(932, "どりーむもーど")]
    [InlineData(932, "桜の季節")]
    public void Parser_PicksKoreanOrJapaneseByContent(int codePage, string title)
    {
        string filePath = Path.Combine(_tempDir, "legacy.bms");
        File.WriteAllBytes(filePath, Encoding.GetEncoding(codePage).GetBytes("#TITLE " + title + "\r\n#BPM 150\r\n"));

        Assert.Equal(title, BmsParser.Parse(filePath).Title);
    }

    [Fact]
    public void Parser_KeepsDamagedUtf8Readable()
    {
        byte[] bytes = Encoding.UTF8.GetBytes("#TITLE 하얀 그리움과 봄날의 노래\n#ARTIST 화영왕");
        bytes[^1] = 0x20;

        Assert.Contains("하얀 그리움과 봄날의 노래", BmsParser.DecodeBmsBytes(bytes));
    }

    [Theory]
    [InlineData("song Hard 2026.bms", "Hard")]
    [InlineData("song [Easy] 99.bms", "Easy")]
    [InlineData("song_Expert_2026.bms", "UNBEATABLE")]
    [InlineData("song_unbeatable.bms", "UNBEATABLE")]
    [InlineData("song (Star).bms", "Star")]
    [InlineData("hwa1.bms", "Beginner")]
    [InlineData("hwa2.bms", "Easy")]
    [InlineData("hwa3.bms", "Normal")]
    [InlineData("hwa4.bms", "Hard")]
    [InlineData("hwa5.bms", "UNBEATABLE")]
    [InlineData("hwa6.bms", "Star")]
    [InlineData("stargazer 4.bms", "Hard")]
    [InlineData("hardstyle.bms", "Normal")]
    [InlineData("song 99.bms", "Normal")]
    public void ResolveDifficulty_MatchesWordBoundedNamesBeforeTrailingNumbers(string filename, string expected)
    {
        string actual = ChartConversion.ResolveDifficulty(Path.Combine(_tempDir, filename), "TestSong");
        Assert.Equal(expected, actual);
    }

    [Fact]
    public void SelectAudioFile_PrefersNamedBgmAndAvoidsRandomKeysoundWav()
    {
        var keysoundsOnly = new[] { "01_kick.wav", "02_snare.wav", "Default.wav" };
        Assert.Null(ChartConversion.SelectAudioFile(keysoundsOnly));

        var withAudioAndBgm = new[] { "01_kick.wav", "audio.wav", "bgm.mp3", "music.ogg" };
        Assert.Equal("music.ogg", ChartConversion.SelectAudioFile(withAudioAndBgm));

        var withSongOnly = new[] { "01_kick.wav", "song.mp3" };
        Assert.Equal("song.mp3", ChartConversion.SelectAudioFile(withSongOnly));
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
    public void Parser_HeaderDirectivesRequireWhitespaceBoundaryAndSupportTabs()
    {
        string bms = """
            #TITLE	Real Title
            #TITLE2 Fake Title
            #ARTIST	Real Artist
            #ARTIST_URL https://example.com
            #GENRE	Drum & Bass
            #GENRE2 Ignored
            #BPM	175.5
            #BPM01	200
            """;

        var chart = BmsParser.ParseContent(bms);

        Assert.Equal("Real Title", chart.Title);
        Assert.Equal("Real Artist", chart.Artist);
        Assert.Equal("Drum & Bass", chart.Genre);
        Assert.Equal(175.5, chart.InitialBpm, 3);
        Assert.Equal(200.0, chart.BpmDefs["01"], 3);
    }

    [Fact]
    public void BmsChart_MaxMeasureTracksOutOfOrderAndSparseMeasuresAndCapsLcmLayers()
    {
        var chart = new BmsChart();
        Assert.Equal(0, chart.MaxMeasure);

        chart.AddChannelData(120, "11", "0100");
        chart.AddChannelData(5, "11", "0100");
        chart.AddChannelData(-1, "11", "0100");
        Assert.Equal(120, chart.MaxMeasure);

        // Prime-length duplicate layers (97 * 101 * 103 > 65536) must cap cleanly without OOM/overflow
        chart.AddChannelData(1, "12", new string('0', 97 * 2 - 2) + "01");
        chart.AddChannelData(1, "12", "02" + new string('0', 101 * 2 - 2));
        chart.AddChannelData(1, "12", "03" + new string('0', 103 * 2 - 2));

        var merged = chart.GetChannel(1, "12");
        Assert.True(merged.Count > 0 && merged.Count <= 65536);
        Assert.Equal("03", merged[0]);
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

    [Theory]
    [InlineData("hard", true, "Hard")]
    [InlineData("EXPERT", true, "UNBEATABLE")]
    [InlineData("unbeatable", true, "UNBEATABLE")]
    [InlineData("star", true, "Star")]
    [InlineData("Insane", false, null)]
    [InlineData(" ", false, null)]
    public void TryNormalizeDifficulty_ValidatesAndNormalizesNames(string input, bool expectedOk, string expectedValue)
    {
        bool ok = ChartConversion.TryNormalizeDifficulty(input, out string actual);
        Assert.Equal(expectedOk, ok);
        Assert.Equal(expectedValue, actual);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Parser_DecodesUtf16BomBmsFiles(bool bigEndian)
    {
        string bms = "#TITLE 유니코드 곡\r\n#ARTIST 화영왕\r\n#BPM 160\r\n#WAV01 Default.wav\r\n#00011:0100\r\n";
        Encoding enc = new UnicodeEncoding(bigEndian: bigEndian, byteOrderMark: true);
        string filePath = Path.Combine(_tempDir, bigEndian ? "utf16be.bms" : "utf16le.bms");
        File.WriteAllText(filePath, bms, enc);

        var chart = BmsParser.Parse(filePath);

        Assert.Equal("유니코드 곡", chart.Title);
        Assert.Equal("화영왕", chart.Artist);
        Assert.Equal(160.0, chart.InitialBpm, 3);
        Assert.Equal("Default.wav", chart.WavDefs["01"]);
    }

    [Fact]
    public void Parser_HandlesEmptyAndNullInputsGracefully()
    {
        Assert.Equal(string.Empty, BmsParser.DecodeBmsBytes(Array.Empty<byte>()));
        Assert.Equal(string.Empty, BmsParser.DecodeBmsBytes(null));
        // macOS writes Hangul as loose jamo.
        Assert.Equal("봄날", BmsParser.DecodeBmsBytes(Encoding.UTF8.GetBytes("\u1107\u1169\u11B7\u1102\u1161\u11AF")));
        Assert.Equal("\ud800x", BmsParser.Compose("\ud800x"));

        var chart = BmsParser.ParseContent(null);
        Assert.Equal(130.0, chart.InitialBpm, 3);
        Assert.Equal(0, chart.MaxMeasure);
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
    public void HwaCacheStore_RoundTripsAndInvalidatesOnVersionMismatch()
    {
        string dir = Path.Combine(_tempDir, "CacheTest");
        Directory.CreateDirectory(dir);

        var entries = new[]
        {
            new HwaCacheEntry { Difficulty = "Hard", BmsName = "hwa4.bms", BmsLength = 1234, BmsLastWriteUtcTicks = 999999L, AudioFileName = "music.ogg" },
            new HwaCacheEntry { Difficulty = "Easy", BmsName = "hwa2.bms", BmsLength = 567, BmsLastWriteUtcTicks = 888888L, AudioFileName = "music.ogg" },
        };

        HwaCacheStore.Save(dir, "v0.2.14", entries);
        Assert.True(File.Exists(Path.Combine(dir, HwaCacheStore.CacheFileName)));
        Assert.False(File.Exists(Path.Combine(dir, HwaCacheStore.CacheFileName + ".tmp")));

        var loaded = HwaCacheStore.Load(dir, "v0.2.14");
        Assert.Equal(2, loaded.Count);
        Assert.Equal("hwa4.bms", loaded["Hard"].BmsName);
        Assert.Equal(1234, loaded["Hard"].BmsLength);
        Assert.Equal(999999L, loaded["Hard"].BmsLastWriteUtcTicks);

        // Version mismatch must invalidate all entries.
        var mismatched = HwaCacheStore.Load(dir, "v0.2.99");
        Assert.Empty(mismatched);

        // Corrupted line mixed with valid lines should be skipped cleanly.
        File.AppendAllText(Path.Combine(dir, HwaCacheStore.CacheFileName), "\r\nbad|line|notanumber\r\n");
        var recovered = HwaCacheStore.Load(dir, "v0.2.14");
        Assert.Equal(2, recovered.Count);
    }

    [Theory]
    [InlineData("MySong", true)]
    [InlineData("곡 이름 01", true)]
    [InlineData("..", false)]
    [InlineData(".", false)]
    [InlineData("a/b", false)]
    [InlineData("a\\b", false)]
    [InlineData(" ", false)]
    public void IsValidSongFolderName_RejectsTraversalAndInvalidChars(string name, bool expected)
    {
        Assert.Equal(expected, ChartConversion.IsValidSongFolderName(name));
    }

    [Fact]
    public void Parser_ParsesStageFileAndTruncatesNonMultipleTokenLengthsSafely()
    {
        string bms = """
            #TITLE StageTest
            #STAGEFILE jacket.png
            #BPM 120
            #WAV01 Default.wav
            #00011:01001
            """;

        var chart = BmsParser.ParseContent(bms);
        Assert.Equal("jacket.png", chart.StageFile);

        // 5 chars with width 2 -> 2 complete tokens ("01", "00"), trailing incomplete char ignored safely.
        var tokens = chart.GetChannel(0, "11");
        Assert.Equal(new[] { "01", "00" }, tokens);
    }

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

    [Fact]
    public void FindStageCover_ConsultsEveryChartNotOnlyTheFirst()
    {
        string dir = Path.Combine(_tempDir, "StageCover");
        Directory.CreateDirectory(dir);
        string art = Path.Combine(dir, "art.png");
        File.WriteAllBytes(art, new byte[] { 1 });

        // Cached StageCoverFile values in chart order: a chart without #STAGEFILE, then one with it.
        Assert.Equal(art, ChartConversion.FindStageCover(dir, new[] { "", null, "missing.png", "art.png" }));
        Assert.Null(ChartConversion.FindStageCover(dir, new[] { "", "missing.png" }));
    }

    [Fact]
    public void FindStageCover_RevalidatesHandEditedCacheNamesAgainstTraversal()
    {
        string songDir = Path.Combine(_tempDir, "hwa", "Song");
        Directory.CreateDirectory(songDir);
        File.WriteAllBytes(Path.Combine(_tempDir, "hwa", "outside.png"), new byte[] { 1 });
        File.WriteAllBytes(Path.Combine(songDir, "notes.txt"), new byte[] { 1 });

        Assert.Null(ChartConversion.FindStageCover(songDir, new[] { "..\\outside.png", "../outside.png", "notes.txt" }));
    }

    [Fact]
    public void IsValidUtf8_AgreesWithStrictDecoderOnEdgeCasesAndRandomBytes()
    {
        var strict = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);
        bool StrictAccepts(byte[] b)
        {
            try { strict.GetString(b); return true; }
            catch (DecoderFallbackException) { return false; }
        }

        var cases = new List<byte[]>
        {
            Array.Empty<byte>(),
            Encoding.UTF8.GetBytes("#TITLE 안녕 桜 😀"),
            new byte[] { 0xC0, 0xAF },             // overlong '/'
            new byte[] { 0xE0, 0x80, 0xAF },       // overlong 3-byte
            new byte[] { 0xED, 0xA0, 0x80 },       // UTF-16 surrogate
            new byte[] { 0xF4, 0x90, 0x80, 0x80 }, // above U+10FFFF
            new byte[] { 0xF5, 0x80, 0x80, 0x80 },
            new byte[] { 0xE3, 0x81 },             // truncated
            new byte[] { 0x80 },                   // stray continuation
            new byte[] { 0xEF, 0xBF, 0xBF },       // U+FFFF (valid scalar)
            new byte[] { 0xF4, 0x8F, 0xBF, 0xBF }, // U+10FFFF
            Encoding.GetEncoding("shift_jis").GetBytes("#TITLE 桜の季節"),
        };

        var rng = new Random(20261217);
        for (int n = 0; n < 5000; n++)
        {
            var bytes = new byte[rng.Next(1, 7)];
            for (int i = 0; i < bytes.Length; i++)
                bytes[i] = (byte)(rng.Next(4) == 0 ? rng.Next(0x80) : rng.Next(0x80, 0x100));
            cases.Add(bytes);
        }

        foreach (var bytes in cases)
            Assert.True(StrictAccepts(bytes) == BmsParser.IsValidUtf8(bytes), BitConverter.ToString(bytes));
    }

    [Fact]
    public void SelectOrphanedSongFolders_OnlyReturnsModCreatedFoldersWithoutLiveSource()
    {
        string root = Path.Combine(_tempDir, "CustomSongs");
        string live = Path.Combine(root, "Live Song");
        string orphan = Path.Combine(root, "Gone Song");
        string native = Path.Combine(root, "Native Song");
        foreach (var dir in new[] { live, orphan, native })
            Directory.CreateDirectory(dir);

        var entry = new[] { new HwaCacheEntry { Difficulty = "Hard", BmsName = "a.bms", BmsLength = 1, BmsLastWriteUtcTicks = 1, AudioFileName = "music.ogg" } };
        HwaCacheStore.Save(live, "v0", entry);
        HwaCacheStore.Save(orphan, "v0", entry);
        File.WriteAllText(Path.Combine(native, "Hard.txt"), "osu file format v14");

        // Folder-name match is case-insensitive like the Windows file system.
        var orphans = HwaCacheStore.SelectOrphanedSongFolders(Directory.GetDirectories(root), new[] { "live song", null, "" });

        Assert.Equal(new[] { orphan }, orphans);
    }

    [Fact]
    public void GetOwnedFileNames_ListsFilesANormalRunManagesWithCacheLast()
    {
        string dir = Path.Combine(_tempDir, "Owned");
        Directory.CreateDirectory(dir);
        string[] managed =
        {
            "Hard.txt", "Easy.txt", "Normal.txt.tmp", "music.ogg", "old bgm.MP3", "cover.png", "video.webm",
            HwaCacheStore.CacheFileName + ".tmp",
        };
        string[] userFiles = { "my notes.md", "art.jpg", "music.ogg.bak" };
        foreach (var name in managed.Concat(userFiles))
            File.WriteAllText(Path.Combine(dir, name), "x");

        // No ".hwa-cache" yet: not a folder this mod created, nothing is owned.
        Assert.Empty(HwaCacheStore.GetOwnedFileNames(dir));

        // Any cache version marks the folder; ownership comes from the files, so a chart kept after a
        // failed re-conversion ("Easy.txt", absent from the cache) is still included.
        File.WriteAllLines(Path.Combine(dir, HwaCacheStore.CacheFileName), new[] { "#version=v0.1.0", "Hard|a.bms|1|1|music.ogg|" });
        var owned = HwaCacheStore.GetOwnedFileNames(dir);

        Assert.Equal(managed.OrderBy(n => n, StringComparer.OrdinalIgnoreCase), owned.Take(owned.Count - 1));
        Assert.Equal(HwaCacheStore.CacheFileName, owned[owned.Count - 1]);
        Assert.Empty(owned.Intersect(userFiles));
    }

    [Fact]
    public void DeleteOwnedFiles_KeepsUserFilesAndFolderButRemovesEmptyFolder()
    {
        var entry = new[] { new HwaCacheEntry { Difficulty = "Hard", BmsName = "a.bms", BmsLength = 1, BmsLastWriteUtcTicks = 1, AudioFileName = "music.ogg" } };

        string withUserFile = Path.Combine(_tempDir, "WithUserFile");
        Directory.CreateDirectory(withUserFile);
        HwaCacheStore.Save(withUserFile, "v0", entry);
        foreach (var name in new[] { "Hard.txt", "music.ogg", "cover.png", "my notes.md" })
            File.WriteAllText(Path.Combine(withUserFile, name), "x");

        Assert.True(HwaCacheStore.DeleteOwnedFiles(withUserFile));
        Assert.Equal(new[] { "my notes.md" }, Directory.GetFiles(withUserFile).Select(Path.GetFileName));

        string onlyOwned = Path.Combine(_tempDir, "OnlyOwned");
        Directory.CreateDirectory(onlyOwned);
        HwaCacheStore.Save(onlyOwned, "v0", entry);
        File.WriteAllText(Path.Combine(onlyOwned, "Hard.txt"), "x");

        Assert.True(HwaCacheStore.DeleteOwnedFiles(onlyOwned));
        Assert.False(Directory.Exists(onlyOwned));

        string notOurs = Path.Combine(_tempDir, "NotOurs");
        Directory.CreateDirectory(notOurs);
        File.WriteAllText(Path.Combine(notOurs, "Hard.txt"), "x");
        Assert.False(HwaCacheStore.DeleteOwnedFiles(notOurs));
        Assert.True(File.Exists(Path.Combine(notOurs, "Hard.txt")));
    }

    [Fact]
    public void DeleteOwnedFiles_KeepsCacheWhenAnOwnedFileIsLockedSoItRetriesNextLaunch()
    {
        string dir = Path.Combine(_tempDir, "Locked");
        Directory.CreateDirectory(dir);
        HwaCacheStore.Save(dir, "v0", new[] { new HwaCacheEntry { Difficulty = "Hard", BmsName = "a.bms", BmsLength = 1, BmsLastWriteUtcTicks = 1, AudioFileName = "music.ogg" } });
        string chart = Path.Combine(dir, "Hard.txt");
        File.WriteAllText(chart, "x");

        var failures = new List<string>();
        using (new FileStream(chart, FileMode.Open, FileAccess.Read, FileShare.None))
        {
            Assert.False(HwaCacheStore.DeleteOwnedFiles(dir, (path, _) => failures.Add(Path.GetFileName(path))));
        }

        Assert.Equal(new[] { "Hard.txt" }, failures);
        Assert.True(HwaCacheStore.IsConvertedSongFolder(dir));
        Assert.True(HwaCacheStore.DeleteOwnedFiles(dir));
        Assert.False(Directory.Exists(dir));
    }

    [Fact]
    public void HwaCacheStore_PreservesStageCoverFileAndSupportsLegacyFiveFieldLines()
    {
        string dir = Path.Combine(_tempDir, "CacheStageCover");
        Directory.CreateDirectory(dir);

        var entries = new[]
        {
            new HwaCacheEntry { Difficulty = "Hard", BmsName = "hwa4.bms", BmsLength = 100, BmsLastWriteUtcTicks = 123L, AudioFileName = "music.ogg", StageCoverFile = "art.png" },
            new HwaCacheEntry { Difficulty = "Normal", BmsName = "hwa3.bms", BmsLength = 200, BmsLastWriteUtcTicks = 456L, AudioFileName = "music.ogg", StageCoverFile = "" }
        };

        HwaCacheStore.Save(dir, "v0.2.22", entries);
        var loaded = HwaCacheStore.Load(dir, "v0.2.22");
        Assert.Equal("art.png", loaded["Hard"].StageCoverFile);
        Assert.Equal("", loaded["Normal"].StageCoverFile);

        // Legacy 5-field lines remain readable.
        File.AppendAllText(Path.Combine(dir, HwaCacheStore.CacheFileName), "\r\nEasy|hwa2.bms|50|789|music.ogg\r\n");
        var withLegacy = HwaCacheStore.Load(dir, "v0.2.22");
        Assert.Equal(3, withLegacy.Count);
        Assert.Equal("", withLegacy["Easy"].StageCoverFile);
    }

    [Theory]
    [InlineData("art.png", "art.png")]
    [InlineData(" \"cover art.PNG\" ", "cover art.PNG")]
    [InlineData("cover.jpg", null)]
    [InlineData("../evil.png", null)]
    [InlineData("sub/art.png", null)]
    [InlineData("", null)]
    public void ResolveStageCoverFileName_ValidatesPngAndRejectsTraversal(string input, string expected)
    {
        Assert.Equal(expected, ChartConversion.ResolveStageCoverFileName(input));
    }

    [Fact]
    public void SelectStaleChartFiles_KeepsLiveAndPreservedDifficultiesAndIgnoresNonTxt()
    {
        string dir = Path.Combine(_tempDir, "Song");
        var existing = new[]
        {
            Path.Combine(dir, "Easy.txt"),
            Path.Combine(dir, "hard.TXT"),
            Path.Combine(dir, "Star.txt"),
            Path.Combine(dir, "music.ogg"),
            Path.Combine(dir, "cover.png"),
            Path.Combine(dir, HwaCacheStore.CacheFileName),
        };

        // "Hard" failed this run but is passed as preserved, so its previous export survives.
        var stale = ChartConversion.SelectStaleChartFiles(existing, new[] { "Easy", "Hard", null, "" });

        Assert.Equal(new[] { Path.Combine(dir, "Star.txt") }, stale);
    }

    [Theory]
    [InlineData("hwa\uFF14.bms")]
    [InlineData("hwa\u0664.bms")]
    public void ResolveDifficulty_IgnoresNonAsciiTrailingDigits(string escapedName)
    {
        string filename = System.Text.RegularExpressions.Regex.Unescape(escapedName);
        string warning = null;
        string actual = ChartConversion.ResolveDifficulty(Path.Combine(_tempDir, filename), "TestSong", w => warning = w);

        Assert.Equal(ChartConversion.FallbackDifficulty, actual);
        Assert.NotNull(warning);
        Assert.Contains("no trailing difficulty number", warning);
    }

    [Fact]
    public void Parser_SharesInternedChannelKeysAcrossMeasures()
    {
        var chart = BmsParser.ParseContent("#WAV01 Default.wav\n#00111:01\n#00211:0001\n#00316:01");
        string key1 = chart.Measures[1].Keys.Single();
        string key2 = chart.Measures[2].Keys.Single();

        Assert.Equal("11", key1);
        Assert.Same(key1, key2);
        Assert.Equal("16", chart.Measures[3].Keys.Single());
    }

    [Fact]
    public void KeepsPreviousChart_OnlyWhenAPreservedDifficultyStillHasItsTxt()
    {
        string dir = Path.Combine(_tempDir, "Song");
        var existing = new[] { Path.Combine(dir, "Easy.txt"), Path.Combine(dir, "Hard.ogg"), Path.Combine(dir, "music.ogg") };
        var preserved = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "easy" };

        Assert.True(ChartConversion.KeepsPreviousChart(existing, preserved));
        Assert.False(ChartConversion.KeepsPreviousChart(existing, new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "Hard" }));
        Assert.False(ChartConversion.KeepsPreviousChart(existing, new HashSet<string>()));
        Assert.False(ChartConversion.KeepsPreviousChart(Array.Empty<string>(), preserved));
    }

    [Fact]
    public void CopyIfChanged_SkipsIdenticalSizeAndTimeAndRecopiesWhenSourceChanges()
    {
        string src = Path.Combine(_tempDir, "music.ogg");
        string dest = Path.Combine(_tempDir, "out_music.ogg");
        File.WriteAllText(src, "first");

        Assert.True(ChartConversion.CopyIfChanged(src, dest));
        Assert.False(ChartConversion.CopyIfChanged(src, dest));
        Assert.False(ChartConversion.CopyIfChanged(src, src));

        File.WriteAllText(src, "second-version");
        File.SetLastWriteTimeUtc(src, DateTime.UtcNow.AddMinutes(1));

        Assert.True(ChartConversion.CopyIfChanged(src, dest));
        Assert.Equal("second-version", File.ReadAllText(dest));
    }

    [Fact]
    public void Parser_CommandsThatLookLikeIds_DoNotWidenCellWidth()
    {
        string bms = """
            #BPM 120
            #BPMMAX 240
            #BPMMIN 60
            #BPM01 240
            #WAVCMD 00 01 60
            #WAVVOL 100
            #wavpan 01 20
            #WAVFORMAT 1
            #WAV01 a.wav
            #00008:0001
            #00111:01000100
            """;

        var chart = BmsParser.ParseContent(bms);

        Assert.Equal(2, chart.CellWidth);
        Assert.Equal(2, chart.BpmCellWidth);
        Assert.Equal(["01"], chart.WavDefs.Keys);
        Assert.Equal(["01", "00", "01", "00"], chart.GetChannel(1, "11"));
    }

    [Fact]
    public void Parser_InvalidBpmAndStopLines_DoNotWidenCellWidth()
    {
        string bms = """
            #BPM 120
            #BPM01 240
            #BPM001 NaN
            #BPMFOO invalid
            #STOP01 48
            #STOP001 0
            #STOPSEQ -12
            #00008:0001
            #00109:0001
            """;

        var chart = BmsParser.ParseContent(bms);

        Assert.Equal(2, chart.BpmCellWidth);
        Assert.Equal(2, chart.StopCellWidth);

        var timing = new BmsTiming(chart);
        // Measure 0: 0..0.5 at 120 BPM = 1000ms, 0.5..1.0 at 240 BPM = 500ms -> 1500ms.
        Assert.Equal(1000.0, timing.GetTime(0, 0.5), 3);
        Assert.Equal(1500.0, timing.GetTime(1, 0.0), 3);
        // Measure 1: 0..0.5 at 240 BPM = 500ms, STOP 48 at 240 BPM = 250ms, 0.5..1.0 at 240 BPM = 500ms -> 2750ms.
        Assert.Equal(2000.0, timing.GetTime(1, 0.5), 3);
        Assert.Equal(2750.0, timing.GetTime(2, 0.0), 3);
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

    [Theory]
    [InlineData(" . ")]
    [InlineData(" .. ")]
    [InlineData(".. ")]
    [InlineData(" .")]
    public void IsValidSongFolderName_RejectsWhitespacePaddedDotNames(string name)
    {
        Assert.False(ChartConversion.IsValidSongFolderName(name));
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
    public void HwaCache_Load_RejectsNegativeBmsLength()
    {
        string dir = Path.Combine(_tempDir, "NegativeCacheLen");
        Directory.CreateDirectory(dir);
        File.WriteAllLines(Path.Combine(dir, HwaCacheStore.CacheFileName), new[]
        {
            "#version=" + ModMetadata.CacheFormatVersion,
            "Normal|chart.bms|-10|123456|music.ogg|cover.png",
            "Hard|hard.bms|512|123456|music.ogg|",
        });

        var loaded = HwaCacheStore.Load(dir, ModMetadata.CacheFormatVersion);

        Assert.False(loaded.ContainsKey("Normal"));
        Assert.True(loaded.ContainsKey("Hard"));
        Assert.Equal(512, loaded["Hard"].BmsLength);
    }

    [Fact]
    public void HwaCache_Save_SkipsNullAndBlankDifficultyEntries()
    {
        string dir = Path.Combine(_tempDir, "NullCacheEntry");
        Directory.CreateDirectory(dir);
        HwaCacheStore.Save(dir, ModMetadata.CacheFormatVersion, new HwaCacheEntry[]
        {
            null,
            new() { Difficulty = "   ", BmsName = "bad.bms", BmsLength = 1, BmsLastWriteUtcTicks = 1, AudioFileName = "music.ogg" },
            new() { Difficulty = "Normal", BmsName = "ok.bms", BmsLength = 42, BmsLastWriteUtcTicks = 99, AudioFileName = "music.ogg" },
        });

        var loaded = HwaCacheStore.Load(dir, ModMetadata.CacheFormatVersion);
        var entry = Assert.Single(loaded.Values);
        Assert.Equal("Normal", entry.Difficulty);
        Assert.Equal(42, entry.BmsLength);
    }

    [Theory]
    [InlineData("CON")]
    [InlineData("prn")]
    [InlineData("AUX")]
    [InlineData("nul")]
    [InlineData("COM1")]
    [InlineData("LPT9")]
    [InlineData("CON.png")]
    [InlineData("nul.txt")]
    [InlineData("Song.")]
    [InlineData("Song ")]
    public void IsValidSongFolderName_RejectsWindowsReservedNamesAndTrailingDotOrSpace(string name)
    {
        Assert.False(ChartConversion.IsValidSongFolderName(name));
    }

    [Theory]
    [InlineData("CON1", true)]
    [InlineData("CONSOLE", true)]
    public void IsValidSongFolderName_AllowsNonReservedPrefixNames(string name, bool expected)
    {
        Assert.Equal(expected, ChartConversion.IsValidSongFolderName(name));
    }

    [Theory]
    [InlineData("CON.png")]
    [InlineData("nul.PNG")]
    public void ResolveStageCoverFileName_RejectsWindowsReservedPngNames(string input)
    {
        Assert.Null(ChartConversion.ResolveStageCoverFileName(input));
    }

    [Fact]
    public void HwaCache_Load_RejectsNegativeTicksAndReportsReadErrorViaCallback()
    {
        string dir = Path.Combine(_tempDir, "NegativeTicksAndWarning");
        Directory.CreateDirectory(dir);
        string cachePath = Path.Combine(dir, HwaCacheStore.CacheFileName);
        File.WriteAllLines(cachePath, new[]
        {
            "#version=" + ModMetadata.CacheFormatVersion,
            "Normal|chart.bms|10|-5|music.ogg|",
            "Hard|hard.bms|512|123456|music.ogg|",
        });

        var loaded = HwaCacheStore.Load(dir, ModMetadata.CacheFormatVersion);
        Assert.False(loaded.ContainsKey("Normal"));
        Assert.True(loaded.ContainsKey("Hard"));

        string warning = null;
        using (new FileStream(cachePath, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
        {
            var lockedLoaded = HwaCacheStore.Load(dir, ModMetadata.CacheFormatVersion, msg => warning = msg);
            Assert.Empty(lockedLoaded);
        }

        Assert.NotNull(warning);
        Assert.Contains(HwaCacheStore.CacheFileName, warning);
    }

    [Fact]
    public void HwaCache_Save_SkipsDelimiterAndNewlineInjectionAndAtomicallyReplaces()
    {
        string dir = Path.Combine(_tempDir, "DelimiterCache");
        Directory.CreateDirectory(dir);

        HwaCacheStore.Save(dir, ModMetadata.CacheFormatVersion, new[]
        {
            new HwaCacheEntry { Difficulty = "Hard", BmsName = "v1.bms", BmsLength = 10, BmsLastWriteUtcTicks = 1, AudioFileName = "music.ogg" },
        });
        HwaCacheStore.Save(dir, ModMetadata.CacheFormatVersion, new[]
        {
            new HwaCacheEntry { Difficulty = "Bad|Diff", BmsName = "a.bms", BmsLength = 1, BmsLastWriteUtcTicks = 1, AudioFileName = "music.ogg" },
            new HwaCacheEntry { Difficulty = "Normal", BmsName = "a\nb.bms", BmsLength = 1, BmsLastWriteUtcTicks = 1, AudioFileName = "music.ogg" },
            new HwaCacheEntry { Difficulty = "Easy", BmsName = "e.bms", BmsLength = 1, BmsLastWriteUtcTicks = 1, AudioFileName = "m|usic.ogg" },
            new HwaCacheEntry { Difficulty = "Star", BmsName = "s.bms", BmsLength = 1, BmsLastWriteUtcTicks = 1, AudioFileName = "music.ogg", StageCoverFile = "a\r\nb.png" },
            new HwaCacheEntry { Difficulty = "Hard", BmsName = "v2.bms", BmsLength = 20, BmsLastWriteUtcTicks = 2, AudioFileName = "music.ogg" },
        });

        Assert.False(File.Exists(Path.Combine(dir, HwaCacheStore.CacheFileName + ".tmp")));
        var loaded = HwaCacheStore.Load(dir, ModMetadata.CacheFormatVersion);
        var entry = Assert.Single(loaded.Values);
        Assert.Equal("v2.bms", entry.BmsName);
        Assert.Equal(20, entry.BmsLength);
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

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Parser_DecodesUtf32BomBmsFiles(bool bigEndian)
    {
        string bms = "#TITLE 유니코드32\r\n#ARTIST 화영왕\r\n#BPM 170\r\n#WAV01 Default.wav\r\n#00011:0100\r\n";
        Encoding enc = new UTF32Encoding(bigEndian: bigEndian, byteOrderMark: true);
        string filePath = Path.Combine(_tempDir, bigEndian ? "utf32be.bms" : "utf32le.bms");
        File.WriteAllText(filePath, bms, enc);

        var chart = BmsParser.Parse(filePath);

        Assert.Equal("유니코드32", chart.Title);
        Assert.Equal("화영왕", chart.Artist);
        Assert.Equal(170.0, chart.InitialBpm, 3);
        Assert.Equal("Default.wav", chart.WavDefs["01"]);
    }

    [Theory]
    [InlineData("CONIN$")]
    [InlineData("CONOUT$")]
    [InlineData("conin$.png")]
    [InlineData("CONOUT$.txt")]
    public void IsValidSongFolderName_RejectsConinAndConout(string name)
    {
        Assert.False(ChartConversion.IsValidSongFolderName(name));
    }

    [Theory]
    [InlineData("CONIN$.png")]
    [InlineData("conout$.PNG")]
    public void ResolveStageCoverFileName_RejectsConinAndConoutPng(string input)
    {
        Assert.Null(ChartConversion.ResolveStageCoverFileName(input));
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
    public void HwaCache_NullSafety_SelectOrphanedSongFoldersAndSave()
    {
        Assert.Empty(HwaCacheStore.SelectOrphanedSongFolders(null, null));

        string dir = Path.Combine(_tempDir, "NullSaveCache");
        Directory.CreateDirectory(dir);
        HwaCacheStore.Save(dir, ModMetadata.CacheFormatVersion, new[]
        {
            new HwaCacheEntry { Difficulty = "Hard", BmsName = "a.bms", BmsLength = 10, BmsLastWriteUtcTicks = 1, AudioFileName = "music.ogg" },
        });
        HwaCacheStore.Save(dir, ModMetadata.CacheFormatVersion, null);

        var loaded = HwaCacheStore.Load(dir, ModMetadata.CacheFormatVersion);
        Assert.Single(loaded);
        Assert.Equal("a.bms", loaded["Hard"].BmsName);

        var orphans = HwaCacheStore.SelectOrphanedSongFolders(new[] { dir }, null);
        Assert.Equal(new[] { dir }, orphans);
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

    /// <summary>Only one #RANDOM/#IF and #SWITCH branch is read; every branch used to be merged into one chart (v0.5.6).</summary>
    [Fact]
    public void ParseContent_BranchedChart_ReadsOnlyOneBranch()
    {
        var chart = BmsParser.ParseContent(string.Join("\n",
            "#BPM 120",
            "#WAV01 note.wav",
            "#RANDOM 2",
            "#IF 1",
            "#00111:01",
            "#ENDIF",
            "#IF 2",
            "#00112:01",
            "#ENDIF",
            "#ENDRANDOM",
            "#SWITCH 2",
            "#CASE 2",
            "#00112:01",
            "#SKIP",
            "#CASE 1",
            "#00113:01",
            "#SKIP",
            "#DEF",
            "#00112:01",
            "#ENDSW"));

        Assert.Equal(new[] { "11", "13" }, chart.Measures[1].Keys.OrderBy(c => c).ToArray());
        Assert.Contains("#RANDOM/#IF", chart.BranchNote);
        Assert.Null(BmsParser.ParseContent("#BPM 120\n#00111:01\n").BranchNote);
    }

    /// <summary>A read-only source used to leave a read-only copy that could never be updated or deleted again (v0.5.6).</summary>
    [Fact]
    public void CopyIfChanged_ReadOnlySource_LeavesReplaceableCopy()
    {
        string dir = Path.Combine(Path.GetTempPath(), "unb_ro_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        string src = Path.Combine(dir, "a.ogg"), dest = Path.Combine(dir, "b.ogg");
        try
        {
            File.WriteAllText(src, "one");
            File.SetAttributes(src, FileAttributes.ReadOnly);
            Assert.True(ChartConversion.CopyIfChanged(src, dest));
            Assert.False(new FileInfo(dest).IsReadOnly);

            // A read-only copy left by an older version is replaced too.
            File.SetAttributes(dest, FileAttributes.ReadOnly);
            File.SetAttributes(src, FileAttributes.Normal);
            File.WriteAllText(src, "changed");
            Assert.True(ChartConversion.CopyIfChanged(src, dest));
            Assert.Equal("changed", File.ReadAllText(dest));
        }
        finally
        {
            foreach (var f in Directory.GetFiles(dir)) File.SetAttributes(f, FileAttributes.Normal);
            Directory.Delete(dir, true);
        }
    }

    [Fact]
    public void HwaCache_Load_ReadsWhileAnotherProcessKeepsItOpen()
    {
        string dir = Path.Combine(_tempDir, "SharedCache");
        Directory.CreateDirectory(dir);
        string cachePath = Path.Combine(dir, HwaCacheStore.CacheFileName);
        HwaCacheStore.Save(dir, ModMetadata.CacheFormatVersion, new[]
        {
            new HwaCacheEntry { Difficulty = "Hard", BmsName = "chart.bms", BmsLength = 123, BmsLastWriteUtcTicks = 456, AudioFileName = "music.ogg", StageCoverFile = "cover.png" },
        });

        using var writer = new FileStream(cachePath, FileMode.Open, FileAccess.ReadWrite, FileShare.ReadWrite);
        var loaded = HwaCacheStore.Load(dir, ModMetadata.CacheFormatVersion);

        Assert.Single(loaded);
        Assert.Equal("chart.bms", loaded["Hard"].BmsName);
    }

    [Fact]
    public void HwaCache_Save_OverwritesReadOnlyCacheAndReadOnlyTmpFile()
    {
        string dir = Path.Combine(_tempDir, "ReadOnlyCache");
        Directory.CreateDirectory(dir);
        string cachePath = Path.Combine(dir, HwaCacheStore.CacheFileName);
        string tmpPath = cachePath + ".tmp";

        HwaCacheStore.Save(dir, ModMetadata.CacheFormatVersion, new[]
        {
            new HwaCacheEntry { Difficulty = "Easy", BmsName = "v1.bms", BmsLength = 10, BmsLastWriteUtcTicks = 1, AudioFileName = "music.ogg" },
        });
        File.WriteAllText(tmpPath, "stale");
        File.SetAttributes(cachePath, FileAttributes.ReadOnly);
        File.SetAttributes(tmpPath, FileAttributes.ReadOnly);

        try
        {
            HwaCacheStore.Save(dir, ModMetadata.CacheFormatVersion, new[]
            {
                new HwaCacheEntry { Difficulty = "Hard", BmsName = "v2.bms", BmsLength = 20, BmsLastWriteUtcTicks = 2, AudioFileName = "music.ogg" },
            });

            Assert.False(File.Exists(tmpPath));
            var loaded = HwaCacheStore.Load(dir, ModMetadata.CacheFormatVersion);
            Assert.Equal("v2.bms", Assert.Single(loaded.Values).BmsName);
        }
        finally
        {
            if (File.Exists(cachePath)) File.SetAttributes(cachePath, FileAttributes.Normal);
            if (File.Exists(tmpPath)) File.SetAttributes(tmpPath, FileAttributes.Normal);
        }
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
    public void CopyIfChanged_CopiesAtomicallyWhileSourceIsOpenAndOverwritesReadOnlyTmp()
    {
        string src = Path.Combine(_tempDir, "open_audio.ogg");
        string dest = Path.Combine(_tempDir, "dest_audio.ogg");
        string tmp = dest + ".tmp";
        File.WriteAllText(src, "audio-payload");
        File.WriteAllText(tmp, "stale-tmp");
        File.SetAttributes(tmp, FileAttributes.ReadOnly);

        try
        {
            using (new FileStream(src, FileMode.Open, FileAccess.ReadWrite, FileShare.ReadWrite))
            {
                Assert.True(ChartConversion.CopyIfChanged(src, dest));
            }

            Assert.False(File.Exists(tmp));
            Assert.Equal("audio-payload", File.ReadAllText(dest));
            Assert.Equal(new FileInfo(src).LastWriteTimeUtc, new FileInfo(dest).LastWriteTimeUtc);
            Assert.False(ChartConversion.CopyIfChanged(src, dest));
        }
        finally
        {
            if (File.Exists(tmp)) File.SetAttributes(tmp, FileAttributes.Normal);
            if (File.Exists(dest)) File.SetAttributes(dest, FileAttributes.Normal);
        }
    }

    [Fact]
    public void GetOwnedFileNames_IncludesLeftoverMediaAndAudioTmpFiles()
    {
        string dir = Path.Combine(_tempDir, "OwnedTmp");
        Directory.CreateDirectory(dir);
        File.WriteAllLines(Path.Combine(dir, HwaCacheStore.CacheFileName), new[] { "#version=" + ModMetadata.CacheFormatVersion });
        string[] files = { "music.ogg.tmp", "cover.png.tmp", "video.webm.tmp", "Hard.txt.tmp", "notes.md.tmp" };
        foreach (var f in files)
            File.WriteAllText(Path.Combine(dir, f), "x");

        var owned = HwaCacheStore.GetOwnedFileNames(dir);

        Assert.Contains("music.ogg.tmp", owned);
        Assert.Contains("cover.png.tmp", owned);
        Assert.Contains("video.webm.tmp", owned);
        Assert.Contains("Hard.txt.tmp", owned);
        Assert.DoesNotContain("notes.md.tmp", owned);
    }

    [Theory]
    [InlineData("CLOCK$")]
    [InlineData("clock$.png")]
    [InlineData("a<b")]
    [InlineData("a>b")]
    [InlineData("a:b")]
    [InlineData("a\"b")]
    [InlineData("a|b")]
    [InlineData("a?b")]
    [InlineData("a*b")]
    [InlineData("a\tb")]
    [InlineData("a\nb")]
    [InlineData("a\0b")]
    public void IsValidSongFolderName_RejectsClockAndCrossPlatformInvalidChars(string name)
    {
        Assert.False(ChartConversion.IsValidSongFolderName(name));
    }

    [Fact]
    public void SelectAudioFile_SinglePassRespectsPriorityAndIgnoresAppleDouble()
    {
        var files = new[]
        {
            "._music.ogg",
            "keysound.wav",
            "audio.ogg",
            "song.mp3",
            "BGM.WAV",
            "MUSIC.MP3",
        };
        Assert.Equal("MUSIC.MP3", ChartConversion.SelectAudioFile(files));

        var withBest = new[] { "BGM.ogg", "music.mp3", "music.OGG", "._music.ogg" };
        Assert.Equal("music.OGG", ChartConversion.SelectAudioFile(withBest));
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
    public void BmsParser_ParseContent_TrimsHeaderAndMeasureValues()
    {
        string bms = "  #TITLE\t  Trimmed Song \t\n  #WAV01 \t Default.wav \t \n  #BPM \t 145.25 \t \n  #00011: \t 0100 \t \n";
        var chart = BmsParser.ParseContent(bms);

        Assert.Equal("Trimmed Song", chart.Title);
        Assert.Equal("Default.wav", chart.WavDefs["01"]);
        Assert.Equal(145.25, chart.InitialBpm, 3);
        Assert.Equal(new[] { "01", "00" }, chart.GetChannel(0, "11"));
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

    [Fact]
    public void BmsParser_ReadAllBytesShared_HandlesFilesLargerThanOneMegabyte()
    {
        string path = Path.Combine(_tempDir, "large.bms");
        int payloadLen = 1024 * 1024 + 12345;
        var data = new byte[payloadLen];
        Array.Fill(data, (byte)'#');
        File.WriteAllBytes(path, data);

        byte[] read = BmsParser.ReadAllBytesShared(path);
        Assert.Equal(payloadLen, read.Length);
        Assert.Equal((byte)'#', read[0]);
        Assert.Equal((byte)'#', read[^1]);
    }

    [Fact]
    public void HwaCache_GetOwnedFileNames_DoesNotMatchNestedDoubleTmpFiles()
    {
        string dir = Path.Combine(_tempDir, "NestedTmp");
        Directory.CreateDirectory(dir);
        File.WriteAllLines(Path.Combine(dir, HwaCacheStore.CacheFileName), new[] { "#version=" + ModMetadata.CacheFormatVersion });
        string[] files =
        {
            "music.ogg.tmp",
            "music.ogg.tmp.tmp",
            "Hard.txt.tmp",
            "Hard.txt.tmp.tmp",
            HwaCacheStore.CacheFileName + ".tmp",
            HwaCacheStore.CacheFileName + ".tmp.tmp",
        };
        foreach (var f in files)
            File.WriteAllText(Path.Combine(dir, f), "x");

        var owned = HwaCacheStore.GetOwnedFileNames(dir);

        Assert.Contains("music.ogg.tmp", owned);
        Assert.Contains("Hard.txt.tmp", owned);
        Assert.Contains(HwaCacheStore.CacheFileName + ".tmp", owned);
        Assert.DoesNotContain("music.ogg.tmp.tmp", owned);
        Assert.DoesNotContain("Hard.txt.tmp.tmp", owned);
        Assert.DoesNotContain(HwaCacheStore.CacheFileName + ".tmp.tmp", owned);
    }

    [Fact]
    public void HwaCache_Save_WritesUtf8WithoutBomAndSortsEntriesByDifficulty()
    {
        string dir = Path.Combine(_tempDir, "CacheUtf8NoBom");
        Directory.CreateDirectory(dir);
        HwaCacheStore.Save(dir, ModMetadata.CacheFormatVersion, new[]
        {
            new HwaCacheEntry { Difficulty = "Star", BmsName = "s.bms", BmsLength = 1, BmsLastWriteUtcTicks = 1, AudioFileName = "music.ogg" },
            new HwaCacheEntry { Difficulty = "Beginner", BmsName = "b.bms", BmsLength = 2, BmsLastWriteUtcTicks = 2, AudioFileName = "music.ogg" },
            new HwaCacheEntry { Difficulty = "Hard", BmsName = "h.bms", BmsLength = 3, BmsLastWriteUtcTicks = 3, AudioFileName = "music.ogg" },
        });

        string cachePath = Path.Combine(dir, HwaCacheStore.CacheFileName);
        byte[] raw = File.ReadAllBytes(cachePath);
        Assert.True(raw.Length >= 3);
        Assert.False(raw[0] == 0xEF && raw[1] == 0xBB && raw[2] == 0xBF);

        string[] lines = File.ReadAllLines(cachePath);
        Assert.Equal("#version=" + ModMetadata.CacheFormatVersion, lines[0]);
        Assert.StartsWith("Beginner|", lines[1]);
        Assert.StartsWith("Hard|", lines[2]);
        Assert.StartsWith("Star|", lines[3]);
    }

    [Theory]
    [InlineData("._cover.png")]
    [InlineData("\"._art.PNG\"")]
    [InlineData(" ._jacket.png ")]
    public void ResolveStageCoverFileName_RejectsAppleDoublePng(string input)
    {
        Assert.Null(ChartConversion.ResolveStageCoverFileName(input));
    }

    [Fact]
    public void FindStageCover_SkipsAppleDoubleEvenIfPresentOnDisk()
    {
        string dir = Path.Combine(_tempDir, "StageAppleDouble");
        Directory.CreateDirectory(dir);
        File.WriteAllBytes(Path.Combine(dir, "._cover.png"), new byte[] { 1 });
        string real = Path.Combine(dir, "real.png");
        File.WriteAllBytes(real, new byte[] { 2 });

        Assert.Equal(real, ChartConversion.FindStageCover(dir, new[] { "._cover.png", "real.png" }));
        Assert.Null(ChartConversion.FindStageCover(dir, new[] { "._cover.png" }));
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

    [Theory]
    [InlineData("song Easy Hard.bms", "Hard")]
    [InlineData("song Hard Easy 2.bms", "Easy")]
    [InlineData("song_Unbeatable_Star.bms", "Star")]
    [InlineData("song_Beginner_Expert.bms", "UNBEATABLE")]
    public void ResolveDifficulty_UsesLastWordBoundedMatchAcrossMultipleNames(string filename, string expected)
    {
        Assert.Equal(expected, ChartConversion.ResolveDifficulty(Path.Combine(_tempDir, filename), "MultiDiff"));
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
    public void HwaCache_MediaFileNameConstants_MatchMirroredMediaArray()
    {
        Assert.Equal(
            new[] { HwaCacheStore.CoverFileName, HwaCacheStore.VideoMp4FileName, HwaCacheStore.VideoWebmFileName },
            HwaCacheStore.MirroredMediaFileNames);
    }

    [Fact]
    public void SelectOrphanedSongFolders_HandlesTrailingSeparators()
    {
        string root = Path.Combine(_tempDir, "TrailingSlashCustomSongs");
        string live = Path.Combine(root, "Live");
        string orphan = Path.Combine(root, "Orphan");
        Directory.CreateDirectory(live);
        Directory.CreateDirectory(orphan);

        var entry = new[] { new HwaCacheEntry { Difficulty = "Hard", BmsName = "a.bms", BmsLength = 1, BmsLastWriteUtcTicks = 1, AudioFileName = "music.ogg" } };
        HwaCacheStore.Save(live, ModMetadata.CacheFormatVersion, entry);
        HwaCacheStore.Save(orphan, ModMetadata.CacheFormatVersion, entry);

        var orphans = HwaCacheStore.SelectOrphanedSongFolders(
            new[] { live + Path.DirectorySeparatorChar, orphan + Path.AltDirectorySeparatorChar },
            new[] { "Live" });

        Assert.Single(orphans);
        Assert.Equal(orphan + Path.AltDirectorySeparatorChar, orphans[0]);
    }

    [Fact]
    public void GetFolderName_HandlesNullEmptyAndTrailingSeparators()
    {
        Assert.Equal(string.Empty, UnbeatableExporter.GetFolderName(null));
        Assert.Equal(string.Empty, UnbeatableExporter.GetFolderName(string.Empty));
        Assert.Equal("SongA", UnbeatableExporter.GetFolderName(Path.Combine(_tempDir, "SongA") + Path.DirectorySeparatorChar));
        Assert.Equal("SongB", UnbeatableExporter.GetFolderName(Path.Combine(_tempDir, "SongB") + Path.AltDirectorySeparatorChar));
    }

    [Fact]
    public void DeleteOwnedFiles_MissingDirectoryReturnsFalse_AndRemovesAppleDoubleAudio()
    {
        Assert.False(HwaCacheStore.DeleteOwnedFiles(Path.Combine(_tempDir, "does-not-exist")));

        string orphanDir = Path.Combine(_tempDir, "AppleDoubleOrphan");
        Directory.CreateDirectory(orphanDir);
        File.WriteAllText(Path.Combine(orphanDir, "._music.ogg"), "appledouble");
        File.WriteAllText(Path.Combine(orphanDir, "Hard.txt"), "chart");
        HwaCacheStore.Save(orphanDir, ModMetadata.CacheFormatVersion, new[]
        {
            new HwaCacheEntry { Difficulty = "Hard", BmsName = "a.bms", BmsLength = 1, BmsLastWriteUtcTicks = 1, AudioFileName = "music.ogg" }
        });

        Assert.True(HwaCacheStore.DeleteOwnedFiles(orphanDir));
        Assert.False(Directory.Exists(orphanDir));
    }

    [Fact]
    public void BmsParser_ReadAllBytesShared_ReadsEmptyAndLockedFiles()
    {
        string emptyPath = Path.Combine(_tempDir, "empty.bms");
        File.WriteAllBytes(emptyPath, Array.Empty<byte>());
        Assert.Empty(BmsParser.ReadAllBytesShared(emptyPath));

        string lockedPath = Path.Combine(_tempDir, "locked.bms");
        byte[] expected = System.Text.Encoding.UTF8.GetBytes("#BPM 140\n");
        File.WriteAllBytes(lockedPath, expected);
        using (var fs = new FileStream(lockedPath, FileMode.Open, FileAccess.ReadWrite, FileShare.ReadWrite | FileShare.Delete))
        {
            Assert.Equal(expected, BmsParser.ReadAllBytesShared(lockedPath));
        }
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
    public void BmsChart_IsEmptyToken_HandlesNullEmptyZerosAndValues()
    {
        Assert.True(BmsChart.IsEmptyToken(null));
        Assert.True(BmsChart.IsEmptyToken(string.Empty));
        Assert.True(BmsChart.IsEmptyToken("00"));
        Assert.True(BmsChart.IsEmptyToken("0000"));
        Assert.False(BmsChart.IsEmptyToken("01"));
    }
}
