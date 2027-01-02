using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using BmsToUnbeatable;

namespace UnbeatableCustomMode;

public sealed class HwaCacheEntry
{
    public string Difficulty;
    public string BmsName;
    public long BmsLength;
    public long BmsLastWriteUtcTicks;
    public string AudioFileName;
    public string StageCoverFile;
}

/// <summary>
/// Pure-C# serializer/deserializer for the per-song ".hwa-cache" file (never *.txt so
/// ArcadeSongDatabase.LoadCustoms() ignores it). Decoupled from Unity/MelonLoader for unit testing.
/// </summary>
public static class HwaCacheStore
{
    public const string CacheFileName = ".hwa-cache";
    public const string CoverFileName = "cover.png";
    public const string VideoMp4FileName = "video.mp4";
    public const string VideoWebmFileName = "video.webm";

    /// <summary>Optional media the loader mirrors from hwa/&lt;song&gt;/ (cover may come from #STAGEFILE).</summary>
    public static readonly string[] MirroredMediaFileNames = { CoverFileName, VideoMp4FileName, VideoWebmFileName };

    private static readonly char[] CacheDelimiterChars = { '|', '\r', '\n', '\0' };

    public static Dictionary<string, HwaCacheEntry> Load(string outDir, string expectedVersion, Action<string> onWarning = null)
    {
        var entries = new Dictionary<string, HwaCacheEntry>(StringComparer.OrdinalIgnoreCase);
        if (string.IsNullOrWhiteSpace(outDir) || expectedVersion == null) return entries;

        string cachePath = Path.Combine(outDir, CacheFileName);
        if (!File.Exists(cachePath)) return entries;

        try
        {
            string[] lines = BmsParser.ReadAllLinesShared(cachePath);
            if (lines.Length == 0 || lines[0] == null || !string.Equals(lines[0].Trim(), "#version=" + expectedVersion, StringComparison.Ordinal))
                return entries;

            for (int i = 1; i < lines.Length; i++)
            {
                if (TryParseEntry(lines[i], out var entry))
                    entries[entry.Difficulty] = entry;
            }
        }
        catch (Exception ex)
        {
            entries.Clear();
            onWarning?.Invoke($"failed to read '{CacheFileName}' ({ex.Message}) - will re-convert charts.");
        }

        return entries;
    }

    private static bool TryParseEntry(string rawLine, out HwaCacheEntry entry)
    {
        entry = null;
        if (string.IsNullOrEmpty(rawLine) || rawLine.IndexOf('\0') >= 0) return false;
        string line = rawLine.Trim();
        if (line.Length == 0) return false;

        string[] parts = line.Split('|');
        if (parts.Length < 5 || parts.Length > 6) return false;
        if (string.IsNullOrWhiteSpace(parts[0]) || string.IsNullOrWhiteSpace(parts[1])) return false;

        if (!long.TryParse(parts[2], NumberStyles.Integer, CultureInfo.InvariantCulture, out long len) || len < 0) return false;
        if (!long.TryParse(parts[3], NumberStyles.Integer, CultureInfo.InvariantCulture, out long ticks) || ticks < 0) return false;

        entry = new HwaCacheEntry
        {
            Difficulty = parts[0],
            BmsName = parts[1],
            BmsLength = len,
            BmsLastWriteUtcTicks = ticks,
            AudioFileName = parts[4],
            StageCoverFile = parts.Length == 6 ? parts[5] : string.Empty
        };
        return true;
    }

    /// <summary>True when <paramref name="outDir"/> holds a ".hwa-cache", i.e. this mod created it.</summary>
    public static bool IsConvertedSongFolder(string outDir) =>
        !string.IsNullOrWhiteSpace(outDir) && File.Exists(Path.Combine(outDir, CacheFileName));

    /// <summary>
    /// The CustomSongs/&lt;song&gt;/ folders this mod converted (they hold ".hwa-cache") whose
    /// hwa/&lt;song&gt; source is no longer in <paramref name="liveSongNames"/>. Folders without a cache
    /// file - native custom songs, songs added for "-customsongs" - are never returned.
    /// </summary>
    public static List<string> SelectOrphanedSongFolders(IEnumerable<string> customSongDirs, IEnumerable<string> liveSongNames)
    {
        var orphans = new List<string>();
        if (customSongDirs == null) return orphans;

        var live = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        if (liveSongNames != null)
        {
            foreach (var name in liveSongNames)
            {
                if (!string.IsNullOrEmpty(name))
                    live.Add(name);
            }
        }

        foreach (var dir in customSongDirs)
        {
            if (string.IsNullOrWhiteSpace(dir)) continue;
            string name = UnbeatableExporter.GetFolderName(dir);
            if (!live.Contains(name) && IsConvertedSongFolder(dir))
                orphans.Add(dir);
        }
        return orphans;
    }

    /// <summary>
    /// Files of a converted song folder that this mod manages - exactly the set a normal conversion
    /// run already overwrites or prunes in that folder: every "*.txt" chart (PruneStaleCharts), every
    /// .ogg/.mp3/.wav (PruneStaleAudio), the mirrored media, leftover ".tmp" files of its own atomic
    /// writes, and ".hwa-cache" itself - always last. Listed from the folder, not from the cache, so a
    /// chart kept after a failed re-conversion (not in the new cache) or written under an older cache
    /// version is included. Empty when the folder has no ".hwa-cache", i.e. this mod did not create it.
    /// </summary>
    public static List<string> GetOwnedFileNames(string outDir)
    {
        var names = new List<string>();
        if (!IsConvertedSongFolder(outDir))
            return names;

        foreach (var path in Directory.GetFiles(outDir))
        {
            string name = Path.GetFileName(path);
            if (!string.Equals(name, CacheFileName, StringComparison.OrdinalIgnoreCase) && IsManagedFileName(name))
                names.Add(name);
        }

        names.Sort(StringComparer.OrdinalIgnoreCase);
        names.Add(CacheFileName);
        return names;
    }

    /// <summary>
    /// Deletes the <see cref="GetOwnedFileNames"/> files of an orphaned converted-song folder. ".hwa-cache"
    /// goes last and only once every other owned file is gone, so a locked file keeps the folder
    /// recognisable and is retried on the next launch. The folder itself is removed only when nothing
    /// else (e.g. a file the user put there) is left. Returns true when ".hwa-cache" was removed.
    /// </summary>
    public static bool DeleteOwnedFiles(string outDir, Action<string, Exception> onDeleteFailed = null)
    {
        List<string> owned;
        try
        {
            owned = GetOwnedFileNames(outDir);
        }
        catch (Exception ex)
        {
            onDeleteFailed?.Invoke(outDir, ex);
            return false;
        }
        if (owned.Count == 0) return false;

        bool allRemoved = true;
        foreach (var fileName in owned)
        {
            if (string.Equals(fileName, CacheFileName, StringComparison.OrdinalIgnoreCase)) continue;

            string path = Path.Combine(outDir, fileName);
            if (!TryDelete(path, onDeleteFailed))
                allRemoved = false;
        }

        if (!allRemoved || !TryDelete(Path.Combine(outDir, CacheFileName), onDeleteFailed))
            return false;

        try
        {
            if (Directory.Exists(outDir) && Directory.GetFileSystemEntries(outDir).Length == 0)
                Directory.Delete(outDir);
        }
        catch (Exception ex)
        {
            onDeleteFailed?.Invoke(outDir, ex);
        }
        return true;
    }

    internal static bool TryDelete(string path, Action<string, Exception> onDeleteFailed) =>
        TryDeleteCore(path, onDeleteFailed, out _);

    /// <summary>
    /// Deletes <paramref name="path"/> if it exists (clearing read-only first) with a single <see cref="FileInfo"/>
    /// check. Returns true only when the file actually existed and was deleted.
    /// </summary>
    internal static bool TryDeleteIfExists(string path, Action<string, Exception> onDeleteFailed) =>
        TryDeleteCore(path, onDeleteFailed, out bool deleted) && deleted;

    private static bool TryDeleteCore(string path, Action<string, Exception> onDeleteFailed, out bool deleted)
    {
        deleted = false;
        try
        {
            if (string.IsNullOrWhiteSpace(path)) return true;
            var info = new FileInfo(path);
            if (!info.Exists) return true;
            if (info.IsReadOnly)
                info.IsReadOnly = false;
            info.Delete();
            deleted = true;
            return true;
        }
        catch (Exception ex)
        {
            onDeleteFailed?.Invoke(path, ex);
            return false;
        }
    }

    private static bool IsManagedFileName(string name)
    {
        if (string.IsNullOrEmpty(name)) return false;
        if (name.EndsWith(".tmp", StringComparison.OrdinalIgnoreCase))
        {
            string baseName = name.Substring(0, name.Length - 4);
            return string.Equals(baseName, CacheFileName, StringComparison.OrdinalIgnoreCase) ||
                IsManagedBaseFileName(baseName);
        }
        return IsManagedBaseFileName(name);
    }

    private static bool IsManagedBaseFileName(string name)
    {
        if (string.IsNullOrEmpty(name)) return false;
        if (ChartConversion.HasTxtExtension(name))
            return true;

        foreach (var media in MirroredMediaFileNames)
        {
            if (string.Equals(name, media, StringComparison.OrdinalIgnoreCase))
                return true;
        }

        // Do not delegate to ChartConversion.IsAudioFile because it skips macOS AppleDouble ("._*")
        // files, while orphan cleanup should still remove any leftover "._music.ogg" copy.
        foreach (var audioExt in ChartConversion.AudioExtensions)
        {
            if (name.EndsWith(audioExt, StringComparison.OrdinalIgnoreCase))
                return true;
        }
        return false;
    }

    public static void Save(string outDir, string version, IEnumerable<HwaCacheEntry> entries)
    {
        if (string.IsNullOrWhiteSpace(outDir) || version == null || entries == null) return;

        string cachePath = Path.Combine(outDir, CacheFileName);
        string tmpPath = cachePath + ".tmp";
        var validEntries = new List<HwaCacheEntry>();
        foreach (var entry in entries)
        {
            if (IsValidCacheEntry(entry))
                validEntries.Add(entry);
        }
        validEntries.Sort(static (a, b) => StringComparer.OrdinalIgnoreCase.Compare(a.Difficulty, b.Difficulty));

        var lines = new List<string>(validEntries.Count + 1) { "#version=" + version };
        foreach (var e in validEntries)
        {
            lines.Add(string.Format(
                CultureInfo.InvariantCulture,
                "{0}|{1}|{2}|{3}|{4}|{5}",
                e.Difficulty,
                e.BmsName,
                e.BmsLength,
                e.BmsLastWriteUtcTicks,
                e.AudioFileName,
                e.StageCoverFile ?? string.Empty));
        }

        try
        {
            ChartConversion.ClearReadOnly(tmpPath);
            File.WriteAllLines(tmpPath, lines, UnbeatableExporter.Utf8NoBom);
        }
        catch
        {
            UnbeatableExporter.TryDeleteTempFile(tmpPath);
            throw;
        }
        UnbeatableExporter.ReplaceFileAtomically(tmpPath, cachePath);
    }

    private static bool IsValidCacheEntry(HwaCacheEntry entry) =>
        entry != null &&
        !string.IsNullOrWhiteSpace(entry.Difficulty) &&
        !string.IsNullOrWhiteSpace(entry.BmsName) &&
        entry.BmsLength >= 0 &&
        entry.BmsLastWriteUtcTicks >= 0 &&
        !ContainsCacheDelimiter(entry.Difficulty) &&
        !ContainsCacheDelimiter(entry.BmsName) &&
        !ContainsCacheDelimiter(entry.AudioFileName) &&
        !ContainsCacheDelimiter(entry.StageCoverFile);

    private static bool ContainsCacheDelimiter(string value) =>
        !string.IsNullOrEmpty(value) && value.IndexOfAny(CacheDelimiterChars) >= 0;
}
