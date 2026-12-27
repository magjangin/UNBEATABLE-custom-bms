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

    private static readonly UTF8Encoding Utf8NoBom = new(encoderShouldEmitUTF8Identifier: false);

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
        Directory.CreateDirectory(songFolder);

        string fallbackTitle = string.IsNullOrWhiteSpace(songFolder)
            ? ""
            : BmsParser.Compose(Path.GetFileName(songFolder.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)));
        string title = SanitizeHeaderValue(string.IsNullOrWhiteSpace(chart.Title)
            ? (string.IsNullOrWhiteSpace(fallbackTitle) ? "Untitled" : fallbackTitle)
            : chart.Title);
        string artist = SanitizeHeaderValue(chart.Artist);
        string genre = SanitizeHeaderValue(chart.Genre);
        string safeCreator = SanitizeHeaderValue(creator);
        string safeDifficulty = SanitizeHeaderValue(difficultyName);
        string safeAudio = SanitizeHeaderValue(audioFileNameInFolder);

        int estimatedCapacity = Math.Max(512, (notes.Count + channel18Events.Count) * 32 + 512);
        var sb = new StringBuilder(estimatedCapacity);
        var inv = CultureInfo.InvariantCulture;

        sb.Append("osu file format v14\r\n");
        sb.Append("\r\n");
        sb.Append("[General]\r\n");
        sb.Append("AudioFilename: ").Append(safeAudio).Append("\r\n");
        sb.Append("AudioLeadIn: 0\r\n");
        sb.Append("PreviewTime: -1\r\n");
        sb.Append("Countdown: 0\r\n");
        sb.Append("\r\n");
        sb.Append("[Metadata]\r\n");
        sb.Append("Title:").Append(title).Append("\r\n");
        sb.Append("TitleUnicode:").Append(title).Append("\r\n");
        sb.Append("Artist:").Append(artist).Append("\r\n");
        sb.Append("ArtistUnicode:").Append(artist).Append("\r\n");
        sb.Append("Creator:").Append(safeCreator).Append("\r\n");
        sb.Append("Version:").Append(safeDifficulty).Append("\r\n");
        sb.Append("Source:").Append(genre).Append("\r\n");
        sb.Append("\r\n");
        sb.Append("[TimingPoints]\r\n");

        foreach (var (timeMs, bpm) in timing.BpmTimeline)
        {
            if (!IsFinite(timeMs) || !IsFinite(bpm) || bpm <= 0) continue;
            double beatLength = 60000.0 / bpm;
            if (!IsFinite(beatLength) || beatLength <= 0) continue;
            sb.AppendFormat(inv, "{0:F0},{1:F6},4,1,0,100,1,0\r\n", timeMs, beatLength);
        }

        sb.Append("\r\n");
        sb.Append("[HitObjects]\r\n");

        // Merge real notes with the channel-18 flip events into one time-ordered stream.
        //  - IsRealTurn=true  -> hitSound=Normal, toggleCenter=false -> player.ChangeSide() fires
        //                        for real (the character actually turns), and updates currentSide.
        //  - IsRealTurn=false -> hitSound=Whistle, toggleCenter=true -> camera re-centers only,
        //                        side is untouched.
        // The automatic side-bookkeeping below (triggered by note.SideIndex mismatches) still runs
        // as a correctness safety net on top of whatever the manual "Flip" events already did.
        var timeline = new List<(double TimeMs, int Kind, int Seq, OutNote Note)>(notes.Count + channel18Events.Count);
        int seq = 0;
        for (int i = 0; i < notes.Count; i++)
            timeline.Add((notes[i].TimeMs, 0, seq++, notes[i]));
        for (int i = 0; i < channel18Events.Count; i++)
            timeline.Add((channel18Events[i].TimeMs, channel18Events[i].IsRealTurn ? 1 : 2, seq++, default));

        // The game's own parser tracks "side" as a running toggle (starts at Right, flips on
        // every non-toggleCenter lane-5 hit), not as per-note data - so a note only lands on the
        // intended side if we emit exactly the Flip hits needed to match, immediately before it.
        // Order real turns (Kind == 1) before notes at identical TimeMs so a simultaneous Flip
        // updates currentSide first instead of causing a double-flip / inverted side.
        timeline.Sort((a, b) =>
        {
            int cmp = a.TimeMs.CompareTo(b.TimeMs);
            if (cmp != 0) return cmp;
            int aIsRealTurn = a.Kind == 1 ? 0 : 1;
            int bIsRealTurn = b.Kind == 1 ? 0 : 1;
            cmp = aIsRealTurn.CompareTo(bIsRealTurn);
            if (cmp != 0) return cmp;
            return a.Seq.CompareTo(b.Seq);
        });

        int currentSide = 0; // 0 = Right (engine default), 1 = Left
        bool firstHitObj = true;
        for (int i = 0; i < timeline.Count; i++)
        {
            var entry = timeline[i];
            if (!IsExportableTime(entry.TimeMs)) continue;

            if (entry.Kind == 2)
            {
                if (!firstHitObj) sb.Append("\r\n");
                firstHitObj = false;
                sb.AppendFormat(inv, "{0},192,{1:F0},1,2,0:0:0:0:", FlipX, entry.TimeMs);
                continue;
            }
            if (entry.Kind == 1)
            {
                if (!firstHitObj) sb.Append("\r\n");
                firstHitObj = false;
                sb.AppendFormat(inv, "{0},192,{1:F0},1,0,0:0:0:0:", FlipX, entry.TimeMs);
                currentSide = 1 - currentSide;
                continue;
            }

            var note = entry.Note;
            if (note.HeightIndex < 0 || note.HeightIndex >= XForHeight.Length) continue;
            if (note.SideIndex != 0 && note.SideIndex != 1) continue;
            if (note.IsHoldType && !note.EndTimeMs.HasValue) continue;
            if (note.EndTimeMs.HasValue && (!IsExportableTime(note.EndTimeMs.Value) || note.EndTimeMs.Value <= note.TimeMs))
                continue;

            if (note.SideIndex != currentSide)
            {
                if (!firstHitObj) sb.Append("\r\n");
                firstHitObj = false;
                sb.AppendFormat(inv, "{0},192,{1:F0},1,0,0:0:0:0:", FlipX, note.TimeMs);
                currentSide = note.SideIndex;
            }

            int x = XForHeight[note.HeightIndex];
            int type = note.IsHoldType ? 128 : 1;
            string hs0 = note.IsBrawl ? "3" : "0";

            if (!firstHitObj) sb.Append("\r\n");
            firstHitObj = false;
            if (note.EndTimeMs.HasValue)
            {
                sb.AppendFormat(inv, "{0},192,{1:F0},{2},{3},{4:F0}:{5}:0:0:0:",
                    x, note.TimeMs, type, note.HitSound, note.EndTimeMs.Value, hs0);
            }
            else
            {
                sb.AppendFormat(inv, "{0},192,{1:F0},{2},{3},{4}:0:0:0:",
                    x, note.TimeMs, type, note.HitSound, hs0);
            }
        }

        string txtPath = Path.Combine(songFolder, difficultyName + ".txt");
        string tmpPath = txtPath + ".tmp";
        try
        {
            File.WriteAllText(tmpPath, sb.ToString(), Utf8NoBom);
            if (File.Exists(txtPath))
                File.Replace(tmpPath, txtPath, destinationBackupFileName: null, ignoreMetadataErrors: true);
            else
                File.Move(tmpPath, txtPath);
        }
        finally
        {
            if (File.Exists(tmpPath))
            {
                try { File.Delete(tmpPath); } catch { /* best-effort cleanup */ }
            }
        }
    }

    private static bool IsFinite(double value) =>
        !double.IsNaN(value) && !double.IsInfinity(value);

    private static bool IsExportableTime(double timeMs) =>
        !double.IsNaN(timeMs) && timeMs >= 0.0 && timeMs <= int.MaxValue;

    private static string SanitizeHeaderValue(string value)
    {
        if (string.IsNullOrEmpty(value)) return string.Empty;
        if (value.IndexOf('\r') < 0 && value.IndexOf('\n') < 0) return value;
        return value.Replace('\r', ' ').Replace('\n', ' ').Trim();
    }
}
