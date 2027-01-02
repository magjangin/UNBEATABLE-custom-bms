using System.Text;
using BmsToUnbeatable;
using UnbeatableCustomMode;
using Xunit;

namespace UNBEATABLE.Tests;

/// <summary>BMS 읽기·인코딩</summary>
public sealed partial class BmsConversionTests
{
    [Fact]
    public void Parse_ReadsChartWhileAnotherProgramKeepsItOpen()
    {
        string path = Path.Combine(_tempDir, "open.bms");
        File.WriteAllText(path, "#TITLE 봄날\n#BPM 150\n");
        using var editor = new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.ReadWrite);
        Assert.Equal("봄날", BmsParser.Parse(path).Title);
        Assert.StartsWith("#TITLE 봄날", BmsParser.ReadBmsText(path));
    }

    [Theory]
    [InlineData('\u3000')]
    [InlineData('\u00A0')]
    public void Parser_ReadsHeadersSeparatedByFullWidthBlanks(char blank)
    {
        var chart = BmsParser.ParseContent($"#BPM{blank}160\n#WAV01{blank}Default.wav\n#00011:01000100\n");
        Assert.Equal(160, chart.InitialBpm, 3);
        Assert.Equal(new[] { "01", "00", "01", "00" }, chart.GetChannel(0, "11"));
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
    public void BmsChart_IsEmptyToken_HandlesNullEmptyZerosAndValues()
    {
        Assert.True(BmsChart.IsEmptyToken(null));
        Assert.True(BmsChart.IsEmptyToken(string.Empty));
        Assert.True(BmsChart.IsEmptyToken("00"));
        Assert.True(BmsChart.IsEmptyToken("0000"));
        Assert.False(BmsChart.IsEmptyToken("01"));
    }

    [Fact]
    public void BmsParser_ParseContent_SkipsBlankAndCommentLinesAndTrimsLeadingWhitespace()
    {
        string bms = string.Join("\n",
            "",
            "   ",
            "// comment line",
            "  * remark",
            "  #",
            "  #TITLE   Commented Song  ",
            "  #BPM   150  ",
            "  #BPM01   180  ",
            "  #STOP01\u300048",
            "  #00011:0100  ");

        var chart = BmsParser.ParseContent(bms);
        Assert.Equal("Commented Song", chart.Title);
        Assert.Equal(150.0, chart.InitialBpm, 3);
        Assert.Equal(180.0, chart.BpmDefs["01"], 3);
        Assert.Equal(48.0, chart.StopDefs["01"], 3);
        Assert.Equal(new[] { "01", "00" }, chart.GetChannel(0, "11"));
    }

    [Fact]
    public void BmsChart_HasNonEmptyChannel_ChecksAllDuplicateLayersAndChannelCellWidths()
    {
        var chart = new BmsChart { CellWidth = 3, BpmCellWidth = 4, StopCellWidth = 5 };
        Assert.Equal(2, chart.GetChannelCellWidth("03"));
        Assert.Equal(4, chart.GetChannelCellWidth("08"));
        Assert.Equal(5, chart.GetChannelCellWidth("09"));
        Assert.Equal(3, chart.GetChannelCellWidth("11"));

        chart.AddChannelData(0, "11", "0000");
        chart.AddChannelData(0, "11", "0001");
        Assert.True(chart.HasNonEmptyChannel(0, "11"));

        chart.AddChannelData(1, "12", "0000");
        chart.AddChannelData(1, "12", "0000");
        Assert.False(chart.HasNonEmptyChannel(1, "12"));

        Assert.Empty(BmsChart.Tokenize(null, 2));
        Assert.Empty(BmsChart.Tokenize("0102", 0));
    }

    [Fact]
    public void BmsParser_ParseDirectiveLine_DispatchesCaseInsensitivelyAndIgnoresUnknownDirectives()
    {
        string bms = string.Join("\n",
            "#player 1",
            "#RANK 3",
            "#PLAYLEVEL 10",
            "#comment ignored",
            "#STOP ignored_without_id",
            "#title Lower Title",
            "#ArTiSt Mixed Artist",
            "#GeNrE Mixed Genre",
            "#stagefile cover_mix.png",
            "#bpm 144",
            "#bPm01 180",
            "#wAv01 Default.wav",
            "#sToP01 24",
            "#\u0130GNORED 1");

        var chart = BmsParser.ParseContent(bms);
        Assert.Equal("Lower Title", chart.Title);
        Assert.Equal("Mixed Artist", chart.Artist);
        Assert.Equal("Mixed Genre", chart.Genre);
        Assert.Equal("cover_mix.png", chart.StageFile);
        Assert.Equal(144.0, chart.InitialBpm, 3);
        Assert.Equal(180.0, chart.BpmDefs["01"], 3);
        Assert.Equal("Default.wav", chart.WavDefs["01"]);
        Assert.Equal(24.0, chart.StopDefs["01"], 3);
    }

    [Fact]
    public void BmsParser_HeaderDirectiveWithoutValue_SetsEmptyString()
    {
        var chart = BmsParser.ParseContent("#TITLE First\n#TITLE\n#STAGEFILE art.png\n#STAGEFILE\n");
        Assert.Equal(string.Empty, chart.Title);
        Assert.Equal(string.Empty, chart.StageFile);
    }
}
