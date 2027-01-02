using System.Text;
using BmsToUnbeatable;
using UnbeatableCustomMode;
using Xunit;

namespace UNBEATABLE.Tests;

/// <summary>캐시와 결과 폴더 청소</summary>
public sealed partial class BmsConversionTests
{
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
    public void HwaCacheStore_TryDeleteIfExists_ReturnsFalseWhenMissingAndTrueWhenDeleted()
    {
        string missing = Path.Combine(_tempDir, "never-existed.png");
        Assert.False(HwaCacheStore.TryDeleteIfExists(missing, null));
        Assert.False(HwaCacheStore.TryDeleteIfExists("   ", null));

        string target = Path.Combine(_tempDir, "stale-readonly.png");
        File.WriteAllText(target, "img");
        File.SetAttributes(target, FileAttributes.ReadOnly);

        Assert.True(HwaCacheStore.TryDeleteIfExists(target, null));
        Assert.False(File.Exists(target));
        Assert.False(HwaCacheStore.TryDeleteIfExists(target, null));
    }

    [Fact]
    public void HwaCache_Save_SkipsNulByteInEntryFields()
    {
        string dir = Path.Combine(_tempDir, "NulCacheEntry");
        Directory.CreateDirectory(dir);
        HwaCacheStore.Save(dir, ModMetadata.CacheFormatVersion, new[]
        {
            new HwaCacheEntry { Difficulty = "Hard", BmsName = "bad\0.bms", BmsLength = 10, BmsLastWriteUtcTicks = 1, AudioFileName = "music.ogg" },
            new HwaCacheEntry { Difficulty = "Normal", BmsName = "ok.bms", BmsLength = 20, BmsLastWriteUtcTicks = 2, AudioFileName = "music.ogg" },
        });

        var loaded = HwaCacheStore.Load(dir, ModMetadata.CacheFormatVersion);
        var entry = Assert.Single(loaded.Values);
        Assert.Equal("Normal", entry.Difficulty);
    }

    [Fact]
    public void HwaCache_Load_And_IsConvertedSongFolder_HandleInvalidArguments()
    {
        Assert.Empty(HwaCacheStore.Load(null, ModMetadata.CacheFormatVersion));
        Assert.Empty(HwaCacheStore.Load("   ", ModMetadata.CacheFormatVersion));
        Assert.Empty(HwaCacheStore.Load(_tempDir, null));
        Assert.False(HwaCacheStore.IsConvertedSongFolder(null));
        Assert.False(HwaCacheStore.IsConvertedSongFolder("   "));
        Assert.False(HwaCacheStore.IsConvertedSongFolder(Path.Combine(_tempDir, "missing")));
    }

    [Fact]
    public void HwaCache_Load_RejectsHandEditedLineContainingNulByte()
    {
        string dir = Path.Combine(_tempDir, "NulLoadCache");
        Directory.CreateDirectory(dir);
        string cachePath = Path.Combine(dir, HwaCacheStore.CacheFileName);
        File.WriteAllText(
            cachePath,
            "#version=" + ModMetadata.CacheFormatVersion + "\n" +
            "Hard|bad\0name.bms|10|1|music.ogg|\n" +
            "Easy|ok.bms|20|2|music.ogg|\n");

        var loaded = HwaCacheStore.Load(dir, ModMetadata.CacheFormatVersion);
        var entry = Assert.Single(loaded.Values);
        Assert.Equal("Easy", entry.Difficulty);
    }

    [Fact]
    public void HwaCache_DeleteOwnedFiles_RemovesCacheButKeepsUserOnlyFolder()
    {
        string dir = Path.Combine(_tempDir, "UserOnlyRemainder");
        Directory.CreateDirectory(dir);
        HwaCacheStore.Save(dir, ModMetadata.CacheFormatVersion, new[]
        {
            new HwaCacheEntry { Difficulty = "Hard", BmsName = "a.bms", BmsLength = 1, BmsLastWriteUtcTicks = 1, AudioFileName = "music.ogg" }
        });
        File.WriteAllText(Path.Combine(dir, "readme.md"), "user note");

        Assert.True(HwaCacheStore.DeleteOwnedFiles(dir));
        Assert.False(HwaCacheStore.IsConvertedSongFolder(dir));
        Assert.True(File.Exists(Path.Combine(dir, "readme.md")));
    }
}
