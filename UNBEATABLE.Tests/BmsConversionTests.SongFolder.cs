using System.Text;
using BmsToUnbeatable;
using UnbeatableCustomMode;
using Xunit;

namespace UNBEATABLE.Tests;

/// <summary>곡 폴더·난이도·음원·표지 고르기</summary>
public sealed partial class BmsConversionTests
{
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

    [Theory]
    [InlineData(" . ")]
    [InlineData(" .. ")]
    [InlineData(".. ")]
    [InlineData(" .")]
    public void IsValidSongFolderName_RejectsWhitespacePaddedDotNames(string name)
    {
        Assert.False(ChartConversion.IsValidSongFolderName(name));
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
    public void GetFolderName_HandlesNullEmptyAndTrailingSeparators()
    {
        Assert.Equal(string.Empty, UnbeatableExporter.GetFolderName(null));
        Assert.Equal(string.Empty, UnbeatableExporter.GetFolderName(string.Empty));
        Assert.Equal("SongA", UnbeatableExporter.GetFolderName(Path.Combine(_tempDir, "SongA") + Path.DirectorySeparatorChar));
        Assert.Equal("SongB", UnbeatableExporter.GetFolderName(Path.Combine(_tempDir, "SongB") + Path.AltDirectorySeparatorChar));
    }

    [Fact]
    public void FindStageCover_InvalidSongDirChars_ReturnsNullWithoutThrowing()
    {
        Assert.Null(ChartConversion.FindStageCover("bad\0dir", new[] { "cover.png" }));
    }

    [Fact]
    public void SelectAudioFile_BreaksTiesByExtensionRankAndSkipsNullEntries()
    {
        Assert.Equal("bgm.ogg", ChartConversion.SelectAudioFile(new[] { null, "   ", "bgm.wav", "bgm.mp3", "bgm.ogg" }));
        Assert.Equal("bgm.mp3", ChartConversion.SelectAudioFile(new[] { "bgm.wav", "bgm.mp3" }));
        Assert.Null(ChartConversion.SelectAudioFile(Array.Empty<string>()));
    }

    [Theory]
    [InlineData("hwa0.bms")]
    [InlineData("hwa7.bms")]
    public void ResolveDifficulty_OutOfRangeTrailingNumbersFallBackWithWarning(string filename)
    {
        string warning = null;
        string actual = ChartConversion.ResolveDifficulty(Path.Combine(_tempDir, filename), "RangeTest", msg => warning = msg);

        Assert.Equal(ChartConversion.FallbackDifficulty, actual);
        Assert.NotNull(warning);
        Assert.Contains("outside the 1-6 difficulty range", warning);
    }

    [Fact]
    public void ResolveDifficulty_OverflowingTrailingDigits_WarnsOutOfRange()
    {
        string warning = null;
        string actual = ChartConversion.ResolveDifficulty(
            Path.Combine(_tempDir, "hwa999999999999999999999.bms"),
            "OverflowDiff",
            msg => warning = msg);

        Assert.Equal(ChartConversion.FallbackDifficulty, actual);
        Assert.NotNull(warning);
        Assert.Contains("999999999999999999999", warning);
        Assert.Contains("outside the 1-6 difficulty range", warning);
    }

    [Fact]
    public void FindStageCover_DeduplicatesRepeatedCandidatesAndFindsLaterCover()
    {
        string dir = Path.Combine(_tempDir, "StageDedup");
        Directory.CreateDirectory(dir);
        string later = Path.Combine(dir, "later.png");
        File.WriteAllBytes(later, new byte[] { 1 });

        var candidates = new[] { "missing.png", "MISSING.PNG", "missing.png", "other.png", "other.png", "later.png" };
        Assert.Equal(later, ChartConversion.FindStageCover(dir, candidates));
    }
}
