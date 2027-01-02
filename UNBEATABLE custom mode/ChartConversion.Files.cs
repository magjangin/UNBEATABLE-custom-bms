using System;
using System.Collections.Generic;
using System.IO;
using BmsToUnbeatable;

namespace UnbeatableCustomMode;

public static partial class ChartConversion
{
    public static readonly string[] BmsExtensions = { ".bms", ".bme", ".bml" };
    public static readonly string[] AudioExtensions = { ".ogg", ".mp3", ".wav" };
    private static readonly string[] PreferredAudioStems = { "music", "bgm", "song", "audio" };

    private static readonly StringComparison PathComparison =
        Path.DirectorySeparatorChar == '\\' ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
    // Cached because Path.GetInvalidFileNameChars() allocates a fresh array copy on every call.
    private static readonly char[] InvalidFileNameChars = Path.GetInvalidFileNameChars();

    private static readonly char[] CrossPlatformInvalidFileNameChars = { '<', '>', ':', '"', '/', '\\', '|', '?', '*' };

    private static readonly HashSet<string> WindowsReservedNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "CON", "PRN", "AUX", "NUL", "CLOCK$", "CONIN$", "CONOUT$",
        "COM1", "COM2", "COM3", "COM4", "COM5", "COM6", "COM7", "COM8", "COM9",
        "LPT1", "LPT2", "LPT3", "LPT4", "LPT5", "LPT6", "LPT7", "LPT8", "LPT9"
    };

    /// <summary>
    /// True when <paramref name="path"/> ends with ".txt" (case-insensitive). Unlike <see cref="IsAudioFile"/>
    /// and <see cref="IsBmsFile"/>, macOS AppleDouble files ("._*.txt") are included so stale-chart and orphan
    /// cleanup still remove them.
    /// </summary>
    internal static bool HasTxtExtension(string path) =>
        !string.IsNullOrEmpty(path) && path.EndsWith(".txt", StringComparison.OrdinalIgnoreCase);

    public static bool IsAudioFile(string path) => HasExtension(path, AudioExtensions);

    public static bool IsBmsFile(string path) => HasExtension(path, BmsExtensions);

    private static bool HasExtension(string path, string[] extensions)
    {
        if (string.IsNullOrEmpty(path)) return false;
        // macOS leaves an AppleDouble twin ("._easy.bms", "._music.ogg") next to every file it copies to a USB
        // drive or network share. It has the real extension and sorts first, so it used to win over the real file.
        if (IsMacAppleDouble(path)) return false;
        return FindExtensionIndex(path, extensions) >= 0;
    }

    private static bool IsMacAppleDouble(string path)
    {
        int start = path.LastIndexOfAny(PathSeparators) + 1;
        return path.Length - start >= 2 && path[start] == '.' && path[start + 1] == '_';
    }

    private static int FindExtensionIndex(string path, string[] extensions)
    {
        if (string.IsNullOrEmpty(path)) return -1;
        for (int i = 0; i < extensions.Length; i++)
        {
            if (path.EndsWith(extensions[i], StringComparison.OrdinalIgnoreCase))
                return i;
        }
        return -1;
    }

    private static int GetAudioExtensionRank(string path)
    {
        int idx = FindExtensionIndex(path, AudioExtensions);
        return idx >= 0 ? idx : AudioExtensions.Length;
    }

    /// <summary>
    /// Selects the song's BGM file from a directory's file list.
    /// Prefers music.* &gt; bgm.* &gt; song.* &gt; audio.* (with .ogg &gt; .mp3 &gt; .wav),
    /// and returns null instead of grabbing a random keysound .wav when none match.
    /// </summary>
    public static string SelectAudioFile(IEnumerable<string> songFiles)
    {
        if (songFiles == null) return null;

        string best = null;
        int bestStemIndex = PreferredAudioStems.Length;
        int bestExtRank = AudioExtensions.Length;

        foreach (var file in songFiles)
        {
            if (!IsAudioFile(file)) continue;

            int stemIndex = GetPreferredAudioStemIndex(file);
            if (stemIndex < 0 || stemIndex > bestStemIndex) continue;

            int extRank = GetAudioExtensionRank(file);
            if (stemIndex < bestStemIndex || extRank < bestExtRank)
            {
                bestStemIndex = stemIndex;
                bestExtRank = extRank;
                best = file;
                if (bestStemIndex == 0 && bestExtRank == 0)
                    return best;
            }
        }

        return best;
    }

    private static int GetPreferredAudioStemIndex(string path)
    {
        int start = path.LastIndexOfAny(PathSeparators) + 1;
        int dot = path.LastIndexOf('.');
        int end = dot > start ? dot : path.Length;
        int stemLen = end - start;
        for (int i = 0; i < PreferredAudioStems.Length; i++)
        {
            string stem = PreferredAudioStems[i];
            if (stemLen == stem.Length && string.Compare(path, start, stem, 0, stemLen, StringComparison.OrdinalIgnoreCase) == 0)
                return i;
        }
        return -1;
    }

    public static bool IsValidSongFolderName(string name)
    {
        if (string.IsNullOrWhiteSpace(name)) return false;
        string trimmed = name.Trim();
        if (trimmed == "." || trimmed == "..") return false;
        // Windows strips trailing dots/spaces on directory and file creation, which causes cache/path mismatches.
        char last = name[name.Length - 1];
        if (last == '.' || char.IsWhiteSpace(last)) return false;
        if (name.IndexOfAny(CrossPlatformInvalidFileNameChars) >= 0) return false;
        if (name.IndexOfAny(InvalidFileNameChars) >= 0) return false;
        for (int i = 0; i < name.Length; i++)
        {
            if (name[i] < 0x20) return false;
        }
        return !IsWindowsReservedName(trimmed);
    }

    private static bool IsWindowsReservedName(string name)
    {
        int dot = name.IndexOf('.');
        string baseName = (dot >= 0 ? name.Substring(0, dot) : name).TrimEnd(' ', '.');
        return WindowsReservedNames.Contains(baseName);
    }

    /// <summary>
    /// Validates and normalizes a BMS #STAGEFILE value as a safe local .png filename,
    /// returning null when empty, non-.png, or containing path traversal characters.
    /// </summary>
    public static string ResolveStageCoverFileName(string stageFile)
    {
        if (string.IsNullOrWhiteSpace(stageFile)) return null;

        string trimmed = stageFile.Trim().Trim('"', '\'').Trim();
        if (IsMacAppleDouble(trimmed)) return null;
        if (!trimmed.EndsWith(".png", StringComparison.OrdinalIgnoreCase)) return null;
        if (!IsValidSongFolderName(trimmed)) return null;
        return trimmed;
    }

    /// <summary>
    /// Returns the full path of the first existing .png among the given #STAGEFILE names (in chart
    /// order), or null. Each name is re-validated with <see cref="ResolveStageCoverFileName"/> because it
    /// may come straight from a hand-editable ".hwa-cache", so "..\x.png" can never escape the folder.
    /// </summary>
    public static string FindStageCover(string songDir, IEnumerable<string> stageCoverFileNames)
    {
        if (string.IsNullOrWhiteSpace(songDir) || stageCoverFileNames == null) return null;

        string dirFull;
        try
        {
            dirFull = Path.GetFullPath(songDir).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)
                + Path.DirectorySeparatorChar;
        }
        catch (Exception ex) when (IsInvalidPathException(ex))
        {
            return null;
        }

        string firstChecked = null;
        HashSet<string> checkedNames = null;
        StringComparer nameComparer = PathComparison == StringComparison.OrdinalIgnoreCase
            ? StringComparer.OrdinalIgnoreCase
            : StringComparer.Ordinal;
        foreach (var name in stageCoverFileNames)
        {
            string fileName = ResolveStageCoverFileName(name);
            if (fileName == null) continue;

            if (firstChecked == null)
            {
                firstChecked = fileName;
            }
            else if (string.Equals(firstChecked, fileName, PathComparison))
            {
                continue;
            }
            else
            {
                checkedNames ??= new HashSet<string>(nameComparer) { firstChecked };
                if (!checkedNames.Add(fileName))
                    continue;
            }

            try
            {
                string candidate = Path.Combine(songDir, fileName);
                string candidateFull = Path.GetFullPath(candidate);
                if (!candidateFull.StartsWith(dirFull, PathComparison)) continue;
                if (File.Exists(candidate)) return candidate;
            }
            catch (Exception ex) when (IsInvalidPathException(ex))
            {
                continue;
            }
        }

        return null;
    }

    private static bool IsInvalidPathException(Exception ex) =>
        ex is ArgumentException || ex is NotSupportedException || ex is PathTooLongException;

    /// <summary>
    /// Returns the exported "&lt;difficulty&gt;.txt" files in <paramref name="existingOutFiles"/> that no
    /// live difficulty owns any more. Non-.txt files (audio, cover, .hwa-cache) are never returned.
    /// </summary>
    public static List<string> SelectStaleChartFiles(IEnumerable<string> existingOutFiles, IEnumerable<string> liveDifficulties)
    {
        var stale = new List<string>();
        if (existingOutFiles == null) return stale;

        var keep = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        if (liveDifficulties != null)
        {
            foreach (var difficulty in liveDifficulties)
            {
                if (!string.IsNullOrEmpty(difficulty))
                    keep.Add(difficulty + ".txt");
            }
        }

        foreach (var path in existingOutFiles)
        {
            if (!HasTxtExtension(path)) continue;
            if (!keep.Contains(Path.GetFileName(path)))
                stale.Add(path);
        }
        return stale;
    }

    /// <summary>
    /// True when one of <paramref name="existingOutFiles"/> is the "&lt;difficulty&gt;.txt" of a difficulty
    /// whose BMS failed this run, i.e. an earlier export is being kept and may still name older audio.
    /// </summary>
    public static bool KeepsPreviousChart(IEnumerable<string> existingOutFiles, ICollection<string> preservedDifficulties)
    {
        if (existingOutFiles == null || preservedDifficulties == null || preservedDifficulties.Count == 0) return false;

        foreach (var path in existingOutFiles)
        {
            if (!HasTxtExtension(path)) continue;
            if (preservedDifficulties.Contains(Path.GetFileNameWithoutExtension(path)))
                return true;
        }
        return false;
    }

    /// <summary>
    /// Copies <paramref name="src"/> over <paramref name="dest"/> unless the destination already has the
    /// same size and last-write time (File.Copy preserves the source's last-write time, which is what
    /// makes the check valid). Audio/BGA files can be tens of MB and the mod converts on every launch.
    /// Returns true when a copy actually happened.
    /// </summary>
    public static bool CopyIfChanged(string src, string dest)
    {
        if (string.Equals(Path.GetFullPath(src), Path.GetFullPath(dest), PathComparison))
            return false;

        var srcInfo = new FileInfo(src);
        var destInfo = new FileInfo(dest);
        if (destInfo.Exists && srcInfo.Length == destInfo.Length && srcInfo.LastWriteTimeUtc == destInfo.LastWriteTimeUtc)
            return false;

        // Copy via a shared read stream into a temp file and atomically replace so an open audio/image
        // editor does not cause sharing violations and an interrupted copy never leaves a partial file.
        // Do not copy the read-only flag (songs taken from a CD, a zip or some sync folders).
        string tmpPath = dest + ".tmp";
        try
        {
            ClearReadOnly(tmpPath);
            using (var input = new FileStream(src, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
            using (var output = new FileStream(tmpPath, FileMode.Create, FileAccess.Write, FileShare.None))
            {
                input.CopyTo(output);
            }
            File.SetLastWriteTimeUtc(tmpPath, srcInfo.LastWriteTimeUtc);
        }
        catch
        {
            UnbeatableExporter.TryDeleteTempFile(tmpPath);
            throw;
        }

        UnbeatableExporter.ReplaceFileAtomically(tmpPath, dest);
        return true;
    }

    /// <summary>Drops the read-only flag from a file the mod generated, so it can be replaced or deleted.</summary>
    public static void ClearReadOnly(string path) => UnbeatableExporter.ClearReadOnly(path);
}
