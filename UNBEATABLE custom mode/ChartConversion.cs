using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text.RegularExpressions;
using BmsToUnbeatable;

namespace UnbeatableCustomMode;

/// <summary>
/// Pure-C# conversion helpers (difficulty resolution, audio selection, note/hold building,
/// channel-18 event collection) decoupled from Unity/MelonLoader so they can be unit-tested directly.
/// </summary>
public static class ChartConversion
{
    public static readonly string[] BmsExtensions = { ".bms", ".bme", ".bml" };
    public static readonly string[] AudioExtensions = { ".ogg", ".mp3", ".wav" };
    private static readonly string[] PreferredAudioStems = { "music", "bgm", "song", "audio" };

    // BeatmapIndex.selectableDifficulties, in index order (read straight out of the game's
    // Resources/BeatmapIndex asset). These are the only difficulties the song-select filter can
    // cycle to. The game derives a custom chart's difficulty from its file name alone
    // (Song.AddBeatmapToCustomSong: first BeatmapIndex.difficulties entry the lower-cased name
    // contains), so the mod always exports "<one of these>.txt".
    public static readonly string[] SelectableDifficulties =
        { "Beginner", "Easy", "Normal", "Hard", "UNBEATABLE", "Star" };

    public const string FallbackDifficulty = "Normal";

    // Not RegexOptions.Compiled: it only ever sees a few dozen short file names per launch, and on
    // the game's Mono runtime emitting/JIT-ing the compiled matcher costs more startup time than it saves.
    private static readonly Regex DifficultyWordRegex = new(
        @"(?<![A-Za-z0-9])(Beginner|Easy|Normal|Hard|UNBEATABLE|Expert|Star)(?![A-Za-z0-9])",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant,
        TimeSpan.FromMilliseconds(250));

    private static readonly char[] PathSeparators = { '/', '\\' };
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

    // channel -> (Side: 0=Right, 1=Left; Height: 0=Top, 1=Low, 2=Mid)
    private static readonly Dictionary<string, (int Side, int Height)> ChannelMap = new(StringComparer.Ordinal)
    {
        { "16", (0, 0) }, // Right, Top
        { "11", (0, 2) }, // Right, Mid
        { "12", (0, 1) }, // Right, Low
        { "13", (1, 0) }, // Left, Top
        { "14", (1, 2) }, // Left, Mid
        { "15", (1, 1) }, // Left, Low
    };

    // WAV filename (minus "_end"/" end" suffix and extension) -> (IsHold, HitSound bits, IsBrawl).
    // HitSound values match HitObjectInfo.HitSound: 0=Normal, 2=Whistle, 4=Finish.
    private static readonly Dictionary<string, (bool IsHold, int HitSound, bool IsBrawl)> TypeEncoding =
        new(StringComparer.OrdinalIgnoreCase)
    {
        { "Default",   (false, 0, false) },
        { "Dodge",     (false, 2, false) },
        { "Setpiece",  (false, 4, false) },
        { "Hold",      (true,  0, false) },
        { "Double",    (true,  2, false) },
        { "Spam",      (true,  4, false) },   // Mid-lane only
        { "Freestyle", (false, 0, false) },   // Mid-lane only
        { "Nothing",   (false, 2, false) },   // Mid-lane only
        { "Brawl",     (false, 0, true) },
    };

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

    /// <summary>
    /// Picks the difficulty a BMS exports under, in order of preference:
    ///   1. a word-bounded difficulty name in the filename ("song Hard 2026.bms" -&gt; Hard);
    ///   2. a trailing number on the filename ("hwa2.bms" -&gt; 2 -&gt; Easy), 1-based into
    ///      <see cref="SelectableDifficulties"/>;
    ///   3. <see cref="FallbackDifficulty"/>.
    /// </summary>
    public static string ResolveDifficulty(string bmsPath, string songName, Action<string> logWarning = null)
    {
        if (string.IsNullOrWhiteSpace(bmsPath))
        {
            logWarning?.Invoke($"'{songName}': empty BMS path - defaulting to {FallbackDifficulty}.");
            return FallbackDifficulty;
        }

        string stem = Path.GetFileNameWithoutExtension(bmsPath);

        Match lastMatch = null;
        for (Match match = DifficultyWordRegex.Match(stem); match.Success; match = match.NextMatch())
            lastMatch = match;
        if (lastMatch != null)
            return NormalizeDifficultyName(lastMatch.Value);

        if (TryParseTrailingDifficultyIndex(stem, out int index))
        {
            if (index >= 1 && index <= SelectableDifficulties.Length)
                return SelectableDifficulties[index - 1];

            string bmsName = Path.GetFileName(bmsPath);
            logWarning?.Invoke($"'{songName}': '{bmsName}' ends in {index}, outside the 1-{SelectableDifficulties.Length} difficulty range ({string.Join(", ", SelectableDifficulties)}) - falling back to {FallbackDifficulty}.");
            return FallbackDifficulty;
        }

        logWarning?.Invoke($"'{songName}': '{Path.GetFileName(bmsPath)}' has no difficulty name and no trailing difficulty number - defaulting to {FallbackDifficulty}. Rename it like 'hwa4.bms' (4 = Hard) or 'song Hard.bms' to choose.");
        return FallbackDifficulty;
    }

    private static bool TryParseTrailingDifficultyIndex(string stem, out int index)
    {
        int digitStart = stem.Length;
        // ASCII only: char.IsDigit also accepts full-width/other Unicode digits that int.TryParse
        // then rejects, which turned "hwa\uFF14.bms" into a misleading "no trailing number" warning.
        while (digitStart > 0 && stem[digitStart - 1] >= '0' && stem[digitStart - 1] <= '9')
        {
            digitStart--;
        }

        if (digitStart < stem.Length)
            return int.TryParse(stem.Substring(digitStart), NumberStyles.Integer, CultureInfo.InvariantCulture, out index);

        index = 0;
        return false;
    }

    public static bool TryNormalizeDifficulty(string token, out string normalized)
    {
        normalized = null;
        if (string.IsNullOrWhiteSpace(token)) return false;

        string trimmed = token.Trim();
        if (trimmed.Equals("Expert", StringComparison.OrdinalIgnoreCase))
        {
            normalized = "UNBEATABLE";
            return true;
        }

        foreach (var diff in SelectableDifficulties)
        {
            if (trimmed.Equals(diff, StringComparison.OrdinalIgnoreCase))
            {
                normalized = diff;
                return true;
            }
        }

        return false;
    }

    private static string NormalizeDifficultyName(string token) =>
        TryNormalizeDifficulty(token, out var normalized) ? normalized : FallbackDifficulty;

    // Channel 18 carries two distinct WAV references:
    //  - "Flip"    -> a REAL flip (player.ChangeSide() actually fires - the character turns for real)
    //  - "Nothing" -> a toggleCenter flip (camera re-centers, but side does NOT change)
    public static List<(double TimeMs, bool IsRealTurn)> CollectChannel18Events(
        BmsChart chart,
        BmsTiming timing,
        string songName,
        Action<string> logWarning = null)
    {
        var events = new List<(double TimeMs, bool IsRealTurn)>();
        if (chart == null || timing == null) return events;
        int lastMeasure = chart.MaxMeasure;
        for (int measure = 0; measure <= lastMeasure; measure++)
        {
            if (!chart.Measures.TryGetValue(measure, out var chans)) continue;
            if (!chans.ContainsKey("18") || !chart.HasNonEmptyChannel(measure, "18")) continue;

            var tokens = chart.GetChannel(measure, "18");
            for (int i = 0; i < tokens.Count; i++)
            {
                string token = tokens[i];
                if (BmsChart.IsEmptyToken(token)) continue;

                string name = chart.WavDefs.TryGetValue(token, out var filename)
                    ? SafeGetFileNameWithoutExtension(filename)
                    : null;

                bool? isRealTurn = name switch
                {
                    _ when string.Equals(name, "Flip", StringComparison.OrdinalIgnoreCase) => true,
                    _ when string.Equals(name, "Nothing", StringComparison.OrdinalIgnoreCase) => false,
                    _ => null
                };

                if (isRealTurn == null)
                {
                    logWarning?.Invoke($"'{songName}': channel 18 hit references '{name ?? token}', expected 'Flip' or 'Nothing' - skipped.");
                    continue;
                }

                double t = timing.GetTime(measure, (double)i / tokens.Count);
                if (!BmsTiming.IsExportableTime(t))
                {
                    LogOutOfRangeTime(logWarning, songName, measure, "18");
                    continue;
                }
                events.Add((t, isRealTurn.Value));
            }
        }
        return events;
    }

    private static void LogOutOfRangeTime(Action<string> logWarning, string songName, int measure, string channel) =>
        logWarning?.Invoke($"'{songName}': measure {measure} channel {channel} hit has an out-of-range time (check #BPM/#STOP/#xxx02 values) - skipped.");

    private readonly record struct RawHit(double TimeMs, int Seq, int Height, int Side, string BaseType);

    private sealed class HoldKeyComparer : IEqualityComparer<(int Side, int Height, string BaseType)>
    {
        public static readonly HoldKeyComparer Instance = new();

        public bool Equals((int Side, int Height, string BaseType) x, (int Side, int Height, string BaseType) y) =>
            x.Side == y.Side &&
            x.Height == y.Height &&
            string.Equals(x.BaseType, y.BaseType, StringComparison.OrdinalIgnoreCase);

        public int GetHashCode((int Side, int Height, string BaseType) obj)
        {
            unchecked
            {
                int hash = (obj.Side * 397) ^ obj.Height;
                return (hash * 397) ^ StringComparer.OrdinalIgnoreCase.GetHashCode(obj.BaseType ?? string.Empty);
            }
        }
    }

    public static List<OutNote> BuildNotes(
        BmsChart chart,
        BmsTiming timing,
        string songName,
        Action<string> logWarning = null)
    {
        if (chart == null || timing == null) return new List<OutNote>();
        var raw = CollectRawHits(chart, timing, songName, logWarning);
        raw.Sort(static (a, b) =>
        {
            int cmp = a.TimeMs.CompareTo(b.TimeMs);
            return cmp != 0 ? cmp : a.Seq.CompareTo(b.Seq);
        });
        return PairAndResolveNotes(raw, songName, logWarning);
    }

    private static List<RawHit> CollectRawHits(
        BmsChart chart,
        BmsTiming timing,
        string songName,
        Action<string> logWarning)
    {
        var raw = new List<RawHit>();
        int seq = 0;
        int lastMeasure = chart.MaxMeasure;
        for (int measure = 0; measure <= lastMeasure; measure++)
        {
            if (!chart.Measures.TryGetValue(measure, out var chans)) continue;

            foreach (var entry in ChannelMap)
            {
                string channel = entry.Key;
                if (!chans.ContainsKey(channel) || !chart.HasNonEmptyChannel(measure, channel)) continue;

                int side = entry.Value.Side;
                int height = entry.Value.Height;
                var tokens = chart.GetChannel(measure, channel);
                for (int i = 0; i < tokens.Count; i++)
                {
                    string token = tokens[i];
                    if (BmsChart.IsEmptyToken(token)) continue;
                    if (!chart.WavDefs.TryGetValue(token, out var filename))
                    {
                        logWarning?.Invoke($"'{songName}': channel {channel} references undefined #WAV{token} - skipped.");
                        continue;
                    }

                    string name = StripHoldEndSuffix(SafeGetFileNameWithoutExtension(filename));
                    double t = timing.GetTime(measure, (double)i / tokens.Count);
                    if (!BmsTiming.IsExportableTime(t))
                    {
                        LogOutOfRangeTime(logWarning, songName, measure, channel);
                        continue;
                    }
                    raw.Add(new RawHit(t, seq++, height, side, name));
                }
            }
        }
        return raw;
    }

    private static List<OutNote> PairAndResolveNotes(
        List<RawHit> raw,
        string songName,
        Action<string> logWarning)
    {
        var pendingStart = new Dictionary<(int Side, int Height, string BaseType), RawHit>(HoldKeyComparer.Instance);
        var outNotes = new List<(OutNote Note, int Seq)>(raw.Count);
        int outSeq = 0;

        for (int i = 0; i < raw.Count; i++)
        {
            var hit = raw[i];
            if (!TypeEncoding.TryGetValue(hit.BaseType, out var enc))
            {
                logWarning?.Invoke($"'{songName}': unknown note type WAV name '{hit.BaseType}' - skipped.");
                continue;
            }

            if (enc.IsHold)
            {
                TryPairHoldNote(hit, enc.HitSound, pendingStart, outNotes, ref outSeq, songName, logWarning);
                continue;
            }

            outNotes.Add((new OutNote
            {
                TimeMs = hit.TimeMs,
                HeightIndex = hit.Height,
                SideIndex = hit.Side,
                IsHoldType = false,
                HitSound = enc.HitSound,
                IsBrawl = enc.IsBrawl,
                EndTimeMs = null
            }, outSeq++));
        }

        foreach (var kvp in pendingStart)
        {
            logWarning?.Invoke(string.Format(
                CultureInfo.InvariantCulture,
                "'{0}': unmatched '{1}' start with no paired end at {2:F0}ms (Side={3},Height={4}) - dropped.",
                songName, kvp.Key.BaseType, kvp.Value.TimeMs, kvp.Key.Side, kvp.Key.Height));
        }

        outNotes.Sort(static (a, b) =>
        {
            int cmp = a.Note.TimeMs.CompareTo(b.Note.TimeMs);
            return cmp != 0 ? cmp : a.Seq.CompareTo(b.Seq);
        });

        var result = new List<OutNote>(outNotes.Count);
        for (int i = 0; i < outNotes.Count; i++)
            result.Add(outNotes[i].Note);
        return result;
    }

    private static void TryPairHoldNote(
        RawHit hit,
        int hitSound,
        Dictionary<(int Side, int Height, string BaseType), RawHit> pendingStart,
        List<(OutNote Note, int Seq)> outNotes,
        ref int outSeq,
        string songName,
        Action<string> logWarning)
    {
        var key = (hit.Side, hit.Height, hit.BaseType);
        if (!pendingStart.TryGetValue(key, out var start))
        {
            pendingStart[key] = hit;
            return;
        }

        if (hit.TimeMs <= start.TimeMs)
        {
            logWarning?.Invoke(string.Format(
                CultureInfo.InvariantCulture,
                "'{0}': ignoring '{1}' hit at {2:F0}ms because it is not after pending start at {3:F0}ms (Side={4},Height={5}).",
                songName, hit.BaseType, hit.TimeMs, start.TimeMs, hit.Side, hit.Height));
            return;
        }

        outNotes.Add((new OutNote
        {
            TimeMs = start.TimeMs,
            HeightIndex = start.Height,
            SideIndex = start.Side,
            IsHoldType = true,
            HitSound = hitSound,
            IsBrawl = false,
            EndTimeMs = hit.TimeMs
        }, outSeq++));
        pendingStart.Remove(key);
    }

    /// <summary>
    /// Extracts the filename stem without calling Path.GetFileNameWithoutExtension, which throws
    /// ArgumentException on net472 when a #WAV definition contains quotes or illegal path characters.
    /// </summary>
    public static string SafeGetFileNameWithoutExtension(string rawPath)
    {
        if (string.IsNullOrWhiteSpace(rawPath)) return string.Empty;

        string s = rawPath.Trim().Trim('"', '\'').Trim();
        int slash = s.LastIndexOfAny(PathSeparators);
        if (slash >= 0)
            s = s.Substring(slash + 1);

        int dot = s.LastIndexOf('.');
        if (dot > 0)
            s = s.Substring(0, dot);

        return s.Trim();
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

        string dirFull = Path.GetFullPath(songDir).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)
            + Path.DirectorySeparatorChar;

        foreach (var name in stageCoverFileNames)
        {
            string fileName = ResolveStageCoverFileName(name);
            if (fileName == null) continue;

            string candidate = Path.Combine(songDir, fileName);
            string candidateFull = Path.GetFullPath(candidate);
            if (!candidateFull.StartsWith(dirFull, PathComparison)) continue;
            if (File.Exists(candidate)) return candidate;
        }

        return null;
    }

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
            if (string.IsNullOrEmpty(path) || !path.EndsWith(".txt", StringComparison.OrdinalIgnoreCase)) continue;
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
            if (string.IsNullOrEmpty(path) || !path.EndsWith(".txt", StringComparison.OrdinalIgnoreCase)) continue;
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
        if (File.Exists(dest))
        {
            var destInfo = new FileInfo(dest);
            if (srcInfo.Length == destInfo.Length && srcInfo.LastWriteTimeUtc == destInfo.LastWriteTimeUtc)
                return false;
        }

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

    public static string StripHoldEndSuffix(string name)
    {
        if (string.IsNullOrEmpty(name)) return string.Empty;

        if (name.EndsWith(" end", StringComparison.OrdinalIgnoreCase))
            return name.Substring(0, name.Length - " end".Length).Trim();

        if (name.EndsWith("_end", StringComparison.OrdinalIgnoreCase))
            return name.Substring(0, name.Length - "_end".Length).Trim();

        return name;
    }
}
