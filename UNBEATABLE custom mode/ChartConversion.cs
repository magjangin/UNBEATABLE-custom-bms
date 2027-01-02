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
public static partial class ChartConversion
{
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
        try
        {
            for (Match match = DifficultyWordRegex.Match(stem); match.Success; match = match.NextMatch())
                lastMatch = match;
        }
        catch (RegexMatchTimeoutException)
        {
            logWarning?.Invoke($"'{songName}': difficulty name scan timed out for '{Path.GetFileName(bmsPath)}' - trying trailing number.");
            lastMatch = null;
        }
        if (lastMatch != null)
            return NormalizeDifficultyName(lastMatch.Value);

        if (TryParseTrailingDifficultyIndex(stem, out int index, out string overflowDigits))
        {
            if (index >= 1 && index <= SelectableDifficulties.Length)
                return SelectableDifficulties[index - 1];

            string bmsName = Path.GetFileName(bmsPath);
            string displayIndex = overflowDigits ?? index.ToString(CultureInfo.InvariantCulture);
            logWarning?.Invoke($"'{songName}': '{bmsName}' ends in {displayIndex}, outside the 1-{SelectableDifficulties.Length} difficulty range ({string.Join(", ", SelectableDifficulties)}) - falling back to {FallbackDifficulty}.");
            return FallbackDifficulty;
        }

        logWarning?.Invoke($"'{songName}': '{Path.GetFileName(bmsPath)}' has no difficulty name and no trailing difficulty number - defaulting to {FallbackDifficulty}. Rename it like 'hwa4.bms' (4 = Hard) or 'song Hard.bms' to choose.");
        return FallbackDifficulty;
    }

    private static bool TryParseTrailingDifficultyIndex(string stem, out int index, out string overflowDigits)
    {
        int digitStart = stem.Length;
        // ASCII only: char.IsDigit also accepts full-width/other Unicode digits that int.TryParse
        // then rejects, which turned "hwa\uFF14.bms" into a misleading "no trailing number" warning.
        while (digitStart > 0 && stem[digitStart - 1] >= '0' && stem[digitStart - 1] <= '9')
        {
            digitStart--;
        }

        if (digitStart < stem.Length)
        {
            string digits = stem.Substring(digitStart);
            if (int.TryParse(digits, NumberStyles.Integer, CultureInfo.InvariantCulture, out index))
            {
                overflowDigits = null;
                return true;
            }

            index = -1;
            overflowDigits = digits;
            return true;
        }

        index = 0;
        overflowDigits = null;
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
        double lastTimeMs = double.NegativeInfinity;
        bool needsSort = false;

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
                int prevCount = outNotes.Count;
                TryPairHoldNote(hit, enc.HitSound, pendingStart, outNotes, ref outSeq, songName, logWarning);
                if (outNotes.Count > prevCount)
                    TrackSortOrder(outNotes[outNotes.Count - 1].Note.TimeMs, ref lastTimeMs, ref needsSort);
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
            TrackSortOrder(hit.TimeMs, ref lastTimeMs, ref needsSort);
        }

        foreach (var kvp in pendingStart)
        {
            logWarning?.Invoke(string.Format(
                CultureInfo.InvariantCulture,
                "'{0}': unmatched '{1}' start with no paired end at {2:F0}ms (Side={3},Height={4}) - dropped.",
                songName, kvp.Key.BaseType, kvp.Value.TimeMs, kvp.Key.Side, kvp.Key.Height));
        }

        // outSeq increases strictly with insertion order, so sorting is only needed when a completed
        // hold was emitted with an earlier start time than a previously added note.
        if (needsSort)
        {
            outNotes.Sort(static (a, b) =>
            {
                int cmp = a.Note.TimeMs.CompareTo(b.Note.TimeMs);
                return cmp != 0 ? cmp : a.Seq.CompareTo(b.Seq);
            });
        }

        var result = new List<OutNote>(outNotes.Count);
        for (int i = 0; i < outNotes.Count; i++)
            result.Add(outNotes[i].Note);
        return result;
    }

    private static void TrackSortOrder(double timeMs, ref double lastTimeMs, ref bool needsSort)
    {
        if (timeMs < lastTimeMs)
            needsSort = true;
        else
            lastTimeMs = timeMs;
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
