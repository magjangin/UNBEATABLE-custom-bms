using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;

namespace BmsToUnbeatable;

/// <summary>A fully-resolved note ready to be written as one [HitObjects] line.</summary>
public struct OutNote
{
    public double TimeMs;
    public int HeightIndex; // 0=Top, 1=Low, 2=Mid
    public int SideIndex;   // 0=Right, 1=Left
    public bool IsHoldType; // Hold/Double/Spam - carries an end time
    public int HitSound;    // 0=Normal, 2=Whistle, 4=Finish (matches HitObjectInfo.HitSound bits)
    public bool IsBrawl;    // forces hitSample[0]="3" regardless of HitSound
    public double? EndTimeMs;
}

public static class UnbeatableExporter
{
    // x-values chosen so that (x * 6 / 512) + 1 lands on lane 3 (Top), 4 (Low) and 6 (Mid).
    private static readonly int[] XForHeight = { 200, 300, 480 };

    // x chosen so that (x * 6 / 512) + 1 lands on lane 5 (Flip).
    private const int FlipX = 380;
    private const int OsuYCenter = 192;
    private const int HitObjectCircle = 1;
    private const int HitObjectHold = 128;
    private const int Channel18RealTurnHitSound = 0;
    private const int Channel18NothingHitSound = 2;
    private const double MsPerMinute = 60000.0;
    private const string BrawlHitSample = "3";
    private const string NormalHitSample = "0";

    internal static readonly UTF8Encoding Utf8NoBom = new(encoderShouldEmitUTF8Identifier: false);

    public static void Export(
        BmsChart chart,
        BmsTiming timing,
        List<OutNote> notes,
        List<(double TimeMs, bool IsRealTurn)> channel18Events,
        string songFolder,
        string audioFileNameInFolder,
        string difficultyName,
        string creator)
    {
        if (chart == null) throw new ArgumentNullException(nameof(chart));
        if (timing == null) throw new ArgumentNullException(nameof(timing));
        if (string.IsNullOrWhiteSpace(songFolder)) throw new ArgumentException("Song folder path cannot be empty.", nameof(songFolder));
        if (string.IsNullOrWhiteSpace(difficultyName)) throw new ArgumentException("Difficulty name cannot be empty.", nameof(difficultyName));

        Directory.CreateDirectory(songFolder);

        int noteCount = notes?.Count ?? 0;
        int flipCount = channel18Events?.Count ?? 0;
        int estimatedCapacity = Math.Max(512, (noteCount + flipCount) * 32 + 512);
        var sb = new StringBuilder(estimatedCapacity);
        WriteHeader(sb, chart, songFolder, audioFileNameInFolder, difficultyName, creator);
        WriteTimingPoints(sb, timing);
        WriteHitObjects(sb, BuildTimeline(notes, channel18Events));
        SaveAtomically(Path.Combine(songFolder, difficultyName + ".txt"), sb.ToString());
    }

    private static void WriteHeader(StringBuilder sb, BmsChart chart, string songFolder, string audioFileName, string difficultyName, string creator)
    {
        string fallbackTitle = BmsParser.Compose(GetFolderName(songFolder));
        string title = SanitizeHeaderValue(string.IsNullOrWhiteSpace(chart.Title)
            ? (string.IsNullOrWhiteSpace(fallbackTitle) ? "Untitled" : fallbackTitle)
            : chart.Title);
        string artist = SanitizeHeaderValue(chart.Artist);

        sb.Append("osu file format v14\r\n");
        sb.Append("\r\n");
        sb.Append("[General]\r\n");
        sb.Append("AudioFilename: ").Append(SanitizeHeaderValue(audioFileName)).Append("\r\n");
        sb.Append("AudioLeadIn: 0\r\n");
        sb.Append("PreviewTime: -1\r\n");
        sb.Append("Countdown: 0\r\n");
        sb.Append("\r\n");
        sb.Append("[Metadata]\r\n");
        sb.Append("Title:").Append(title).Append("\r\n");
        sb.Append("TitleUnicode:").Append(title).Append("\r\n");
        sb.Append("Artist:").Append(artist).Append("\r\n");
        sb.Append("ArtistUnicode:").Append(artist).Append("\r\n");
        sb.Append("Creator:").Append(SanitizeHeaderValue(creator)).Append("\r\n");
        sb.Append("Version:").Append(SanitizeHeaderValue(difficultyName)).Append("\r\n");
        sb.Append("Source:").Append(SanitizeHeaderValue(chart.Genre)).Append("\r\n");
        sb.Append("\r\n");
    }

    private static void WriteTimingPoints(StringBuilder sb, BmsTiming timing)
    {
        sb.Append("[TimingPoints]\r\n");
        foreach (var (timeMs, bpm) in timing.BpmTimeline)
        {
            if (!BmsTiming.IsFinite(timeMs) || !BmsTiming.IsFinitePositive(bpm)) continue;
            double beatLength = MsPerMinute / bpm;
            if (!BmsTiming.IsFinitePositive(beatLength)) continue;
            sb.AppendFormat(CultureInfo.InvariantCulture, "{0:F0},{1:F6},4,1,0,100,1,0\r\n", timeMs, beatLength);
        }
        sb.Append("\r\n");
    }

    private enum HitKind { Note, RealTurn, CenterCamera }

    /// <summary>
    /// Merges real notes with the channel-18 flip events into one time-ordered stream.
    ///  - RealTurn     -> hitSound=Normal, toggleCenter=false -> player.ChangeSide() fires
    ///                    for real (the character actually turns), and updates currentSide.
    ///  - CenterCamera -> hitSound=Whistle, toggleCenter=true -> camera re-centers only,
    ///                    side is untouched.
    /// Real turns come before notes at identical TimeMs so a simultaneous Flip updates currentSide
    /// first instead of causing a double-flip / inverted side.
    /// </summary>
    private static List<(double TimeMs, HitKind Kind, int Seq, OutNote Note)> BuildTimeline(
        List<OutNote> notes, List<(double TimeMs, bool IsRealTurn)> channel18Events)
    {
        int noteCount = notes?.Count ?? 0;
        int flipCount = channel18Events?.Count ?? 0;
        var timeline = new List<(double TimeMs, HitKind Kind, int Seq, OutNote Note)>(noteCount + flipCount);
        if (notes != null)
        {
            foreach (var note in notes)
                timeline.Add((note.TimeMs, HitKind.Note, timeline.Count, note));
        }
        if (channel18Events != null)
        {
            foreach (var (timeMs, isRealTurn) in channel18Events)
                timeline.Add((timeMs, isRealTurn ? HitKind.RealTurn : HitKind.CenterCamera, timeline.Count, default));
        }

        timeline.Sort(static (a, b) =>
        {
            int cmp = a.TimeMs.CompareTo(b.TimeMs);
            if (cmp != 0) return cmp;
            cmp = (a.Kind != HitKind.RealTurn).CompareTo(b.Kind != HitKind.RealTurn);
            return cmp != 0 ? cmp : a.Seq.CompareTo(b.Seq);
        });
        return timeline;
    }

    // The game's own parser tracks "side" as a running toggle (starts at Right, flips on
    // every non-toggleCenter lane-5 hit), not as per-note data - so a note only lands on the
    // intended side if we emit exactly the Flip hits needed to match, immediately before it.
    // That bookkeeping also runs as a safety net on top of whatever the manual flip events did.
    private static void WriteHitObjects(StringBuilder sb, List<(double TimeMs, HitKind Kind, int Seq, OutNote Note)> timeline)
    {
        sb.Append("[HitObjects]\r\n");
        int currentSide = 0; // 0 = Right (engine default), 1 = Left
        string separator = "";
        foreach (var (timeMs, kind, _, note) in timeline)
        {
            if (!BmsTiming.IsExportableTime(timeMs)) continue;
            if (kind == HitKind.Note && !IsExportableNote(note)) continue;

            if (kind != HitKind.Note || note.SideIndex != currentSide)
            {
                sb.Append(separator).AppendFormat(CultureInfo.InvariantCulture, "{0},{1},{2:F0},{3},{4},0:0:0:0:",
                    FlipX, OsuYCenter, timeMs, HitObjectCircle,
                    kind == HitKind.CenterCamera ? Channel18NothingHitSound : Channel18RealTurnHitSound);
                separator = "\r\n";
                if (kind != HitKind.CenterCamera) currentSide = 1 - currentSide;
            }
            if (kind != HitKind.Note) continue;

            sb.Append(separator).AppendFormat(CultureInfo.InvariantCulture, "{0},{1},{2:F0},{3},{4},",
                XForHeight[note.HeightIndex], OsuYCenter, timeMs, note.IsHoldType ? HitObjectHold : HitObjectCircle, note.HitSound);
            if (note.EndTimeMs.HasValue)
                sb.AppendFormat(CultureInfo.InvariantCulture, "{0:F0}:", note.EndTimeMs.Value);
            sb.Append(note.IsBrawl ? BrawlHitSample : NormalHitSample).Append(":0:0:0:");
            separator = "\r\n";
        }
    }

    private static bool IsExportableNote(OutNote note)
    {
        if (note.HeightIndex < 0 || note.HeightIndex >= XForHeight.Length) return false;
        if (note.SideIndex != 0 && note.SideIndex != 1) return false;
        if (!note.EndTimeMs.HasValue) return !note.IsHoldType;
        return BmsTiming.IsExportableTime(note.EndTimeMs.Value) && note.EndTimeMs.Value > note.TimeMs;
    }

    internal static string GetFolderName(string path) =>
        string.IsNullOrEmpty(path)
            ? string.Empty
            : Path.GetFileName(path.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar));

    internal static void ClearReadOnly(string path)
    {
        if (string.IsNullOrWhiteSpace(path)) return;
        var info = new FileInfo(path);
        if (info.Exists && info.IsReadOnly)
            info.IsReadOnly = false;
    }

    internal static void TryDeleteTempFile(string tmpPath)
    {
        if (string.IsNullOrWhiteSpace(tmpPath)) return;
        try
        {
            var info = new FileInfo(tmpPath);
            if (!info.Exists) return;
            if (info.IsReadOnly)
                info.IsReadOnly = false;
            info.Delete();
        }
        catch { /* best-effort cleanup */ }
    }

    internal static void ReplaceFileAtomically(string tmpPath, string targetPath)
    {
        try
        {
            var targetInfo = new FileInfo(targetPath);
            if (targetInfo.Exists)
            {
                if (targetInfo.IsReadOnly)
                    targetInfo.IsReadOnly = false;
                File.Replace(tmpPath, targetPath, destinationBackupFileName: null, ignoreMetadataErrors: true);
            }
            else
            {
                File.Move(tmpPath, targetPath);
            }
        }
        finally
        {
            TryDeleteTempFile(tmpPath);
        }
    }

    private static void SaveAtomically(string path, string text)
    {
        string tmpPath = path + ".tmp";
        try
        {
            ClearReadOnly(tmpPath);
            File.WriteAllText(tmpPath, text, Utf8NoBom);
        }
        catch
        {
            TryDeleteTempFile(tmpPath);
            throw;
        }
        ReplaceFileAtomically(tmpPath, path);
    }

    private static readonly char[] HeaderControlChars = { '\r', '\n', '\0' };

    private static string SanitizeHeaderValue(string value)
    {
        if (string.IsNullOrEmpty(value)) return string.Empty;
        if (value.IndexOfAny(HeaderControlChars) < 0) return value;
        return value.Replace('\r', ' ').Replace('\n', ' ').Replace("\0", string.Empty).Trim();
    }
}
