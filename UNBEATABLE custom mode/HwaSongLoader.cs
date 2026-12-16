using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using BmsToUnbeatable;
using MelonLoader;
using MelonLoader.Utils;
using UnityEngine;

namespace UnbeatableCustomMode;

/// <summary>
/// On startup, scans "&lt;GameRoot&gt;/hwa/&lt;songName&gt;/" folders for BMS charts + an audio file,
/// converts every chart in the folder (one per difficulty) into the game's native CustomSongs
/// format, and drops them into Application.persistentDataPath/CustomSongs so the untouched
/// ArcadeSongDatabase pipeline picks it up (see Patches.cs).
/// </summary>
public static class HwaSongLoader
{
    private const string CacheFileName = ".hwa-cache";
    private const string CacheFormatVersion = "v0.2.12";

    private sealed class ConversionStats
    {
        public int SongFolders;
        public int ConvertedCharts;
        public int CachedCharts;
        public int FailedCharts;
    }

    private sealed class CacheEntry
    {
        public string Difficulty;
        public string BmsName;
        public long BmsLength;
        public long BmsLastWriteUtcTicks;
        public string AudioFileName;
    }

    public static void ConvertAll(MelonLogger.Instance logger)
    {
        string gameRoot = MelonEnvironment.GameRootDirectory;
        string persistentData = Application.persistentDataPath;
        if (string.IsNullOrWhiteSpace(gameRoot) || string.IsNullOrWhiteSpace(persistentData))
        {
            logger.Warning("HwaSongLoader: GameRootDirectory or persistentDataPath is unavailable - skipping conversion.");
            return;
        }

        var sw = Stopwatch.StartNew();
        string hwaRoot = Path.Combine(gameRoot, "hwa");
        Directory.CreateDirectory(hwaRoot);

        string customSongsRoot = Path.Combine(persistentData, "CustomSongs");
        Directory.CreateDirectory(customSongsRoot);

        string[] songDirs = Directory.GetDirectories(hwaRoot);
        var stats = new ConversionStats { SongFolders = songDirs.Length };

        foreach (var songDir in songDirs)
        {
            try
            {
                ConvertOne(songDir, customSongsRoot, stats, logger);
            }
            catch (Exception ex)
            {
                stats.FailedCharts++;
                logger.Error($"Failed to convert '{songDir}': {ex}");
            }
        }

        sw.Stop();
        logger.Msg($"HwaSongLoader: {stats.SongFolders} folder(s) scanned ({stats.ConvertedCharts} converted, {stats.CachedCharts} cached, {stats.FailedCharts} failed) in {sw.ElapsedMilliseconds}ms.");
    }

    private static void ConvertOne(string songDir, string customSongsRoot, ConversionStats stats, MelonLogger.Instance logger)
    {
        string songName = Path.GetFileName(songDir);
        string[] songFiles = Directory.GetFiles(songDir);

        var bmsPaths = songFiles
            .Where(f => ChartConversion.BmsExtensions.Contains(Path.GetExtension(f).ToLowerInvariant()))
            .OrderBy(f => f, StringComparer.OrdinalIgnoreCase)
            .ToList();
        if (bmsPaths.Count == 0)
        {
            return;
        }

        string audioPath = ChartConversion.SelectAudioFile(songFiles);
        if (audioPath == null)
        {
            logger.Warning($"'{songName}' has a chart but no music/bgm/song/audio file (.ogg/.mp3/.wav) next to it - skipped.");
            return;
        }

        string outDir = Path.Combine(customSongsRoot, songName);
        Directory.CreateDirectory(outDir);

        string audioFileName = Path.GetFileName(audioPath);
        CopyIfChanged(audioPath, Path.Combine(outDir, audioFileName));

        string[] existingOutFiles = Directory.GetFiles(outDir);
        PruneStaleAudio(existingOutFiles, audioFileName, songName, logger);

        SyncOptionalMedia(songDir, outDir, "cover.png", songName, logger);
        SyncOptionalMedia(songDir, outDir, "video.mp4", songName, logger);
        SyncOptionalMedia(songDir, outDir, "video.webm", songName, logger);

        var cache = LoadCache(outDir);
        var nextCache = new Dictionary<string, CacheEntry>(StringComparer.OrdinalIgnoreCase);
        bool cacheDirty = false;

        // difficulty -> the BMS that claimed it, so a second chart landing on the same difficulty
        // can be reported instead of silently losing to AddBeatmapToCustomSong's swallowed
        // "Duplicate difficulty" throw.
        var claimed = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        foreach (var bmsPath in bmsPaths)
        {
            string bmsName = Path.GetFileName(bmsPath);
            try
            {
                string difficulty = ChartConversion.ResolveDifficulty(bmsPath, songName, logger.Warning);
                if (claimed.TryGetValue(difficulty, out var owner))
                {
                    logger.Warning($"'{songName}': '{bmsName}' also resolves to {difficulty}, already taken by '{owner}' - skipped. Give it a different difficulty name or trailing number (1-{ChartConversion.SelectableDifficulties.Length}).");
                    continue;
                }

                var bmsInfo = new FileInfo(bmsPath);
                string txtPath = Path.Combine(outDir, difficulty + ".txt");

                if (cache.TryGetValue(difficulty, out var cached) &&
                    string.Equals(cached.BmsName, bmsName, StringComparison.OrdinalIgnoreCase) &&
                    cached.BmsLength == bmsInfo.Length &&
                    cached.BmsLastWriteUtcTicks == bmsInfo.LastWriteTimeUtc.Ticks &&
                    string.Equals(cached.AudioFileName, audioFileName, StringComparison.OrdinalIgnoreCase) &&
                    File.Exists(txtPath))
                {
                    claimed[difficulty] = bmsName;
                    nextCache[difficulty] = cached;
                    stats.CachedCharts++;
                    continue;
                }

                var chart = BmsParser.Parse(bmsPath);
                var timing = new BmsTiming(chart);
                var notes = ChartConversion.BuildNotes(chart, timing, songName, logger.Warning);
                var channel18Events = ChartConversion.CollectChannel18Events(chart, timing, songName, logger.Warning);
                if (notes.Count == 0)
                {
                    logger.Warning($"'{songName}': '{bmsName}' converted to 0 notes (cell width detected: {chart.CellWidth}) - check that it uses channels 11/12/16 (Right) or 13/14/15 (Left) with #WAVxxx names matching a known note type.");
                    continue;
                }

                string creator = string.IsNullOrWhiteSpace(chart.Artist) ? "hwa" : chart.Artist;
                UnbeatableExporter.Export(chart, timing, notes, channel18Events, outDir, audioFileName, difficulty, creator);
                claimed[difficulty] = bmsName;
                nextCache[difficulty] = new CacheEntry
                {
                    Difficulty = difficulty,
                    BmsName = bmsName,
                    BmsLength = bmsInfo.Length,
                    BmsLastWriteUtcTicks = bmsInfo.LastWriteTimeUtc.Ticks,
                    AudioFileName = audioFileName
                };
                cacheDirty = true;
                stats.ConvertedCharts++;

                int realTurns = channel18Events.Count(e => e.IsRealTurn);
                int centerFlourishes = channel18Events.Count - realTurns;
                logger.Msg($"Converted '{songName}' [{difficulty}] from '{bmsName}' ({notes.Count} notes, {realTurns} real turns, {centerFlourishes} center-camera flourishes, {chart.MaxMeasure + 1} measures) -> {outDir}");
            }
            catch (Exception ex)
            {
                stats.FailedCharts++;
                logger.Error($"'{songName}': failed to convert '{bmsName}': {ex}");
            }
        }

        if (claimed.Count == 0)
        {
            logger.Warning($"'{songName}': none of the {bmsPaths.Count} BMS file(s) produced a chart - leaving any previously converted .txt in place.");
            return;
        }

        if (cacheDirty || nextCache.Count != cache.Count)
        {
            SaveCache(outDir, nextCache.Values);
        }

        PruneStaleCharts(existingOutFiles, songName, claimed.Keys, logger);
    }

    private static void SyncOptionalMedia(string songDir, string outDir, string fileName, string songName, MelonLogger.Instance logger)
    {
        string src = Path.Combine(songDir, fileName);
        string dest = Path.Combine(outDir, fileName);
        if (File.Exists(src))
        {
            CopyIfChanged(src, dest);
        }
        else if (File.Exists(dest))
        {
            if (TryDeleteFile(dest, songName, $"stale '{fileName}'", logger))
                logger.Msg($"'{songName}': removed stale '{fileName}' - source file was removed.");
        }
    }

    private static void PruneStaleAudio(string[] existingOutFiles, string activeAudioFileName, string songName, MelonLogger.Instance logger)
    {
        foreach (var existing in existingOutFiles)
        {
            string ext = Path.GetExtension(existing).ToLowerInvariant();
            if (!ChartConversion.AudioExtensions.Contains(ext)) continue;

            string fileName = Path.GetFileName(existing);
            if (string.Equals(fileName, activeAudioFileName, StringComparison.OrdinalIgnoreCase)) continue;

            if (TryDeleteFile(existing, songName, $"stale audio '{fileName}'", logger))
                logger.Msg($"'{songName}': removed stale audio '{fileName}' (replaced by '{activeAudioFileName}').");
        }
    }

    /// <summary>
    /// Startup-time bottleneck fix: audio/BGA files can be tens of MB and ConvertAll runs on every
    /// game launch, so skip the copy when the destination already has the same size and mtime.
    /// File.Copy preserves the source's last-write time, which is what makes the check valid.
    /// </summary>
    private static void CopyIfChanged(string src, string dest)
    {
        if (string.Equals(Path.GetFullPath(src), Path.GetFullPath(dest), StringComparison.OrdinalIgnoreCase))
            return;

        if (File.Exists(dest))
        {
            var s = new FileInfo(src);
            var d = new FileInfo(dest);
            if (s.Length == d.Length && s.LastWriteTimeUtc == d.LastWriteTimeUtc) return;
        }
        File.Copy(src, dest, overwrite: true);
    }

    /// <summary>
    /// LoadCustoms() parses every *.txt in the song folder, so a chart left behind by an earlier
    /// run (under a difficulty that no longer has a BMS) would keep showing up as a phantom
    /// entry. Only runs once at least one chart converted, so a bad run never wipes a good one.
    /// </summary>
    private static void PruneStaleCharts(string[] existingOutFiles, string songName, IEnumerable<string> liveDifficulties, MelonLogger.Instance logger)
    {
        var keep = new HashSet<string>(liveDifficulties.Select(d => d + ".txt"), StringComparer.OrdinalIgnoreCase);
        foreach (var path in existingOutFiles)
        {
            if (!path.EndsWith(".txt", StringComparison.OrdinalIgnoreCase)) continue;

            string txtName = Path.GetFileName(path);
            if (keep.Contains(txtName)) continue;

            if (TryDeleteFile(path, songName, $"stale '{txtName}'", logger))
                logger.Msg($"'{songName}': removed stale '{txtName}' - no BMS in the hwa folder maps to that difficulty any more.");
        }
    }

    private static bool TryDeleteFile(string path, string songName, string description, MelonLogger.Instance logger)
    {
        try
        {
            File.Delete(path);
            return true;
        }
        catch (Exception ex)
        {
            logger.Warning($"'{songName}': could not remove {description} ({ex.Message}) - continuing.");
            return false;
        }
    }

    private static Dictionary<string, CacheEntry> LoadCache(string outDir)
    {
        var entries = new Dictionary<string, CacheEntry>(StringComparer.OrdinalIgnoreCase);
        string cachePath = Path.Combine(outDir, CacheFileName);
        if (!File.Exists(cachePath)) return entries;

        try
        {
            string[] lines = File.ReadAllLines(cachePath);
            if (lines.Length == 0 || !string.Equals(lines[0].Trim(), "#version=" + CacheFormatVersion, StringComparison.Ordinal))
                return entries;

            for (int i = 1; i < lines.Length; i++)
            {
                string line = lines[i].Trim();
                if (line.Length == 0) continue;

                string[] parts = line.Split('|');
                if (parts.Length != 5) continue;

                if (!long.TryParse(parts[2], NumberStyles.Integer, CultureInfo.InvariantCulture, out long len)) continue;
                if (!long.TryParse(parts[3], NumberStyles.Integer, CultureInfo.InvariantCulture, out long ticks)) continue;

                entries[parts[0]] = new CacheEntry
                {
                    Difficulty = parts[0],
                    BmsName = parts[1],
                    BmsLength = len,
                    BmsLastWriteUtcTicks = ticks,
                    AudioFileName = parts[4]
                };
            }
        }
        catch
        {
            entries.Clear();
        }

        return entries;
    }

    private static void SaveCache(string outDir, IEnumerable<CacheEntry> entries)
    {
        string cachePath = Path.Combine(outDir, CacheFileName);
        string tmpPath = cachePath + ".tmp";
        var lines = new List<string> { "#version=" + CacheFormatVersion };
        foreach (var e in entries.OrderBy(x => x.Difficulty, StringComparer.OrdinalIgnoreCase))
        {
            lines.Add(string.Format(
                CultureInfo.InvariantCulture,
                "{0}|{1}|{2}|{3}|{4}",
                e.Difficulty,
                e.BmsName,
                e.BmsLength,
                e.BmsLastWriteUtcTicks,
                e.AudioFileName));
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
