using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;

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

    public static Dictionary<string, HwaCacheEntry> Load(string outDir, string expectedVersion)
    {
        var entries = new Dictionary<string, HwaCacheEntry>(StringComparer.OrdinalIgnoreCase);
        if (expectedVersion == null) return entries;
        ReadEntries(outDir, expectedVersion, entries);
        return entries;
    }

    /// <summary>Optional media the loader mirrors from hwa/&lt;song&gt;/ (cover may come from #STAGEFILE).</summary>
    public static readonly string[] MirroredMediaFileNames = { "cover.png", "video.mp4", "video.webm" };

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
        var live = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var name in liveSongNames)
        {
            if (!string.IsNullOrEmpty(name))
                live.Add(name);
        }

        var orphans = new List<string>();
        foreach (var dir in customSongDirs)
        {
            if (string.IsNullOrWhiteSpace(dir)) continue;
            string name = Path.GetFileName(dir.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar));
            if (!live.Contains(name) && IsConvertedSongFolder(dir))
                orphans.Add(dir);
        }
        return orphans;
    }

    /// <summary>
    /// File names the mod itself writes into a converted song folder: every cached difficulty's
    /// "&lt;difficulty&gt;.txt", the copied audio (only names with an audio extension), the media it
    /// mirrors, leftover ".tmp" files of its atomic writes, and ".hwa-cache" itself - always last.
    /// Reads cache files of any format version. Empty when the folder has no ".hwa-cache", i.e. it is
    /// not a folder this mod created. Only plain file names are returned (no separators or ".."),
    /// because the cache is a hand-editable text file.
    /// </summary>
    public static List<string> GetOwnedFileNames(string outDir)
    {
        var names = new List<string>();
        if (!IsConvertedSongFolder(outDir))
            return names;

        var entries = new Dictionary<string, HwaCacheEntry>(StringComparer.OrdinalIgnoreCase);
        ReadEntries(outDir, null, entries);

        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        void Add(string name)
        {
            if (IsPlainFileName(name) && seen.Add(name))
                names.Add(name);
        }

        foreach (var entry in entries.Values)
        {
            Add(entry.Difficulty + ".txt");
            Add(entry.Difficulty + ".txt.tmp");
            if (IsAudioFileName(entry.AudioFileName))
                Add(entry.AudioFileName);
        }
        foreach (var media in MirroredMediaFileNames)
            Add(media);
        Add(CacheFileName + ".tmp");
        Add(CacheFileName);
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
        var owned = GetOwnedFileNames(outDir);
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
            if (Directory.GetFileSystemEntries(outDir).Length == 0)
                Directory.Delete(outDir);
        }
        catch (Exception ex)
        {
            onDeleteFailed?.Invoke(outDir, ex);
        }
        return true;
    }

    private static bool TryDelete(string path, Action<string, Exception> onDeleteFailed)
    {
        try
        {
            if (File.Exists(path))
                File.Delete(path);
            return true;
        }
        catch (Exception ex)
        {
            onDeleteFailed?.Invoke(path, ex);
            return false;
        }
    }

    private static bool IsAudioFileName(string name)
    {
        if (string.IsNullOrEmpty(name)) return false;
        foreach (var ext in ChartConversion.AudioExtensions)
        {
            if (name.EndsWith(ext, StringComparison.OrdinalIgnoreCase))
                return true;
        }
        return false;
    }

    // expectedVersion == null accepts any "#version=" header (used to clean up folders of older builds).
    private static void ReadEntries(string outDir, string expectedVersion, Dictionary<string, HwaCacheEntry> entries)
    {
        if (string.IsNullOrWhiteSpace(outDir)) return;

        string cachePath = Path.Combine(outDir, CacheFileName);
        if (!File.Exists(cachePath)) return;

        try
        {
            string[] lines = File.ReadAllLines(cachePath);
            if (lines.Length == 0) return;

            string header = lines[0].Trim();
            if (expectedVersion != null
                ? !string.Equals(header, "#version=" + expectedVersion, StringComparison.Ordinal)
                : !header.StartsWith("#version=", StringComparison.Ordinal))
                return;

            for (int i = 1; i < lines.Length; i++)
            {
                string line = lines[i].Trim();
                if (line.Length == 0) continue;

                string[] parts = line.Split('|');
                if (parts.Length < 5 || parts.Length > 6) continue;
                if (string.IsNullOrWhiteSpace(parts[0]) || string.IsNullOrWhiteSpace(parts[1])) continue;

                if (!long.TryParse(parts[2], NumberStyles.Integer, CultureInfo.InvariantCulture, out long len)) continue;
                if (!long.TryParse(parts[3], NumberStyles.Integer, CultureInfo.InvariantCulture, out long ticks)) continue;

                entries[parts[0]] = new HwaCacheEntry
                {
                    Difficulty = parts[0],
                    BmsName = parts[1],
                    BmsLength = len,
                    BmsLastWriteUtcTicks = ticks,
                    AudioFileName = parts[4],
                    StageCoverFile = parts.Length == 6 ? parts[5] : string.Empty
                };
            }
        }
        catch
        {
            entries.Clear();
        }
    }

    private static bool IsPlainFileName(string name) =>
        !string.IsNullOrWhiteSpace(name) &&
        name != "." && name != ".." &&
        name.IndexOfAny(Path.GetInvalidFileNameChars()) < 0 &&
        name.IndexOf('/') < 0 && name.IndexOf('\\') < 0;

    public static void Save(string outDir, string version, IEnumerable<HwaCacheEntry> entries)
    {
        string cachePath = Path.Combine(outDir, CacheFileName);
        string tmpPath = cachePath + ".tmp";
        var lines = new List<string> { "#version=" + version };
        foreach (var e in entries.OrderBy(x => x.Difficulty, StringComparer.OrdinalIgnoreCase))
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
            File.WriteAllLines(tmpPath, lines);
            if (File.Exists(cachePath))
                File.Delete(cachePath);
            File.Move(tmpPath, cachePath);
        }
        finally
        {
            if (File.Exists(tmpPath))
            {
                try { File.Delete(tmpPath); } catch { /* best-effort cleanup */ }
            }
        }
    }
}
