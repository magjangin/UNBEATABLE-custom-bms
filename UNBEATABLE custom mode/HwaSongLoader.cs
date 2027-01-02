using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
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
    private const int MaxWarningsPerChart = 20;

    private sealed class ConversionStats
    {
        public int SongFolders;
        public int ConvertedCharts;
        public int CachedCharts;
        public int FailedCharts;
        public int FailedSongs;
        public int RemovedSongs;
    }

    public static void ConvertAll(MelonLogger.Instance logger, bool pruneOrphanedSongs = true)
    {
        if (logger == null) return;

        string gameRoot;
        string persistentData;
        try
        {
            gameRoot = MelonEnvironment.GameRootDirectory;
            persistentData = Application.persistentDataPath;
        }
        catch (Exception ex)
        {
            logger.Warning($"HwaSongLoader: failed to query game/persistent directories ({ex.Message}) - skipping conversion.");
            return;
        }

        if (string.IsNullOrWhiteSpace(gameRoot) || string.IsNullOrWhiteSpace(persistentData))
        {
            logger.Warning("HwaSongLoader: GameRootDirectory or persistentDataPath is unavailable - skipping conversion.");
            return;
        }

        var sw = Stopwatch.StartNew();
        if (!TryPrepareDirectories(gameRoot, persistentData, logger, out _, out string customSongsRoot, out bool hwaRootExisted, out string[] songDirs))
            return;

        var stats = new ConversionStats { SongFolders = songDirs.Length };

        foreach (var songDir in songDirs)
        {
            try
            {
                ConvertOne(songDir, customSongsRoot, stats, logger);
            }
            catch (Exception ex)
            {
                // Folder-level failure (unlisted folder, locked audio, unwritable CustomSongs/<song>), not
                // one chart - counted separately so the summary line does not over-report chart failures.
                stats.FailedSongs++;
                logger.Error($"Failed to convert '{songDir}': {ex}");
            }
        }

        if (pruneOrphanedSongs && hwaRootExisted)
        {
            try
            {
                PruneOrphanedSongs(customSongsRoot, songDirs, stats, logger);
            }
            catch (Exception ex)
            {
                logger.Warning($"HwaSongLoader: orphaned-song cleanup failed ({ex.Message}) - continuing.");
            }
        }

        sw.Stop();
        logger.Msg($"HwaSongLoader: {stats.SongFolders} folder(s) scanned ({stats.ConvertedCharts} converted, {stats.CachedCharts} cached, {stats.FailedCharts} failed, {stats.FailedSongs} folder(s) failed, {stats.RemovedSongs} orphaned song(s) removed) in {sw.ElapsedMilliseconds}ms.");
    }

    private static bool TryPrepareDirectories(
        string gameRoot,
        string persistentData,
        MelonLogger.Instance logger,
        out string hwaRoot,
        out string customSongsRoot,
        out bool hwaRootExisted,
        out string[] songDirs)
    {
        hwaRoot = Path.Combine(gameRoot, "hwa");
        customSongsRoot = Path.Combine(persistentData, "CustomSongs");
        hwaRootExisted = false;
        songDirs = Array.Empty<string>();
        try
        {
            // A missing hwa/ means a fresh or different install sharing the same persistentDataPath
            // (e.g. a second, downgraded copy of the game): none of the converted songs came from it.
            hwaRootExisted = Directory.Exists(hwaRoot);
            Directory.CreateDirectory(hwaRoot);
            Directory.CreateDirectory(customSongsRoot);
            songDirs = Directory.GetDirectories(hwaRoot);
            return true;
        }
        catch (Exception ex)
        {
            // Runs inside OnInitializeMelon: an unwritable or missing folder must surface as one clear log
            // line instead of an unhandled exception out of the mod's initializer.
            logger.Error($"HwaSongLoader: cannot prepare '{hwaRoot}' or '{customSongsRoot}' ({ex.Message}) - skipping conversion.");
            return false;
        }
    }

    /// <summary>
    /// A CustomSongs/&lt;song&gt;/ folder this mod created (it holds ".hwa-cache") whose hwa/&lt;song&gt;/ source
    /// is gone would otherwise stay in song select forever. Only the files the mod itself wrote are
    /// removed (HwaCacheStore.DeleteOwnedFiles); the folder is deleted only if nothing else is left.
    /// Folders without ".hwa-cache" (native custom songs, -customsongs users) are never touched.
    /// Everything removed is a regenerable copy of hwa/&lt;song&gt;/.
    /// </summary>
    private static void PruneOrphanedSongs(string customSongsRoot, string[] songDirs, ConversionStats stats, MelonLogger.Instance logger)
    {
        var liveSongNames = new string[songDirs.Length];
        for (int i = 0; i < songDirs.Length; i++)
            liveSongNames[i] = UnbeatableExporter.GetFolderName(songDirs[i]);

        var orphans = HwaCacheStore.SelectOrphanedSongFolders(
            Directory.GetDirectories(customSongsRoot),
            liveSongNames);

        foreach (var outDir in orphans)
        {
            string songName = UnbeatableExporter.GetFolderName(outDir);
            bool removed = HwaCacheStore.DeleteOwnedFiles(
                outDir,
                (path, ex) => logger.Warning($"'{songName}': could not remove orphaned '{Path.GetFileName(path)}' ({ex.Message}) - will retry next launch."));

            if (removed)
            {
                stats.RemovedSongs++;
                logger.Msg($"'{songName}': removed converted song - its 'hwa/{songName}' source folder no longer exists.");
            }
        }
    }

    private static void ConvertOne(string songDir, string customSongsRoot, ConversionStats stats, MelonLogger.Instance logger)
    {
        string songName = UnbeatableExporter.GetFolderName(songDir);
        if (!ChartConversion.IsValidSongFolderName(songName))
        {
            logger.Warning($"Skipping folder '{songName}' - invalid or reserved Windows folder name.");
            return;
        }

        string[] songFiles = Directory.GetFiles(songDir);

        var bmsPaths = CollectSortedBmsFiles(songFiles);
        if (bmsPaths.Count == 0)
            return;

        string audioPath = ChartConversion.SelectAudioFile(songFiles);
        if (audioPath == null)
        {
            logger.Warning($"'{songName}' has a chart but no music/bgm/song/audio file (.ogg/.mp3/.wav) next to it - skipped.");
            return;
        }

        // Nothing is written to CustomSongs/<song> until at least one chart converts (or is cached), and
        // ".hwa-cache" is saved before the audio/media copies. Every folder the mod creates therefore carries
        // the marker that orphan cleanup relies on; a folder whose charts never converted used to keep a
        // copied (tens of MB) audio file that nothing would ever remove.
        string outDir = Path.Combine(customSongsRoot, songName);
        string audioFileName = Path.GetFileName(audioPath);
        string[] existingOutFiles = Directory.Exists(outDir) ? Directory.GetFiles(outDir) : Array.Empty<string>();

        var cache = HwaCacheStore.Load(outDir, ModMetadata.CacheFormatVersion, msg => logger.Warning($"'{songName}': {msg}"));
        var existingTxtNames = cache.Count > 0 ? CollectExistingTxtFileNames(existingOutFiles) : null;
        var charts = new SongCharts();
        foreach (var bmsPath in bmsPaths)
            ConvertChart(bmsPath, songName, outDir, audioFileName, cache, existingTxtNames, charts, stats, logger);

        if (charts.Claimed.Count == 0)
        {
            logger.Warning($"'{songName}': none of the {bmsPaths.Count} BMS file(s) produced a chart - leaving any previously converted files in place.");
            return;
        }

        Directory.CreateDirectory(outDir);
        if (charts.AnyConverted || charts.NextCache.Count != cache.Count)
        {
            HwaCacheStore.Save(outDir, ModMetadata.CacheFormatVersion, charts.NextCache.Values);
        }

        SyncSongOutputs(songDir, outDir, songName, audioPath, audioFileName, existingOutFiles, charts, logger);
    }

    private static HashSet<string> CollectExistingTxtFileNames(string[] existingOutFiles)
    {
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        for (int i = 0; i < existingOutFiles.Length; i++)
        {
            string fileName = Path.GetFileName(existingOutFiles[i]);
            if (ChartConversion.HasTxtExtension(fileName))
                names.Add(fileName);
        }
        return names;
    }

    private static List<string> CollectSortedBmsFiles(string[] songFiles)
    {
        var bmsPaths = new List<string>();
        for (int i = 0; i < songFiles.Length; i++)
        {
            if (ChartConversion.IsBmsFile(songFiles[i]))
                bmsPaths.Add(songFiles[i]);
        }
        if (bmsPaths.Count > 1)
            bmsPaths.Sort(StringComparer.OrdinalIgnoreCase);
        return bmsPaths;
    }

    private static void SyncSongOutputs(
        string songDir,
        string outDir,
        string songName,
        string audioPath,
        string audioFileName,
        string[] existingOutFiles,
        SongCharts charts,
        MelonLogger.Instance logger)
    {
        ChartConversion.CopyIfChanged(audioPath, Path.Combine(outDir, audioFileName));

        // A chart kept from an earlier run (preserved) still names the audio it was exported with, and the
        // game takes a custom song's audio from whichever .txt it reads first - so older audio stays until
        // every chart has converted against the new one.
        if (!ChartConversion.KeepsPreviousChart(existingOutFiles, charts.Preserved))
            PruneStaleAudio(existingOutFiles, audioFileName, songName, logger);

        SyncCover(songDir, outDir, songName, charts, logger);
        SyncOptionalMedia(songDir, outDir, HwaCacheStore.VideoMp4FileName, songName, logger);
        SyncOptionalMedia(songDir, outDir, HwaCacheStore.VideoWebmFileName, songName, logger);

        var liveDifficulties = new List<string>(charts.Claimed.Count + charts.Preserved.Count);
        foreach (var diff in charts.Claimed.Keys)
            liveDifficulties.Add(diff);
        foreach (var diff in charts.Preserved)
            liveDifficulties.Add(diff);
        PruneStaleCharts(existingOutFiles, songName, liveDifficulties, logger);
    }

    /// <summary>What became of each difficulty of one song during this run.</summary>
    private sealed class SongCharts
    {
        // difficulty -> the BMS that claimed it, so a second chart landing on the same difficulty
        // can be reported instead of silently losing to AddBeatmapToCustomSong's swallowed
        // "Duplicate difficulty" throw.
        public readonly Dictionary<string, string> Claimed = new(StringComparer.OrdinalIgnoreCase);

        // Difficulties whose BMS failed to convert this run (exception or 0 notes). Their previously
        // exported .txt is kept so one broken edit does not delete a chart that used to work.
        public readonly HashSet<string> Preserved = new(StringComparer.OrdinalIgnoreCase);

        public readonly Dictionary<string, HwaCacheEntry> NextCache = new(StringComparer.OrdinalIgnoreCase);

        // #STAGEFILE covers in the order the difficulties were claimed: the first one that exists wins.
        public readonly List<string> StageCovers = new();
        public bool AnyConverted;

        public void Claim(HwaCacheEntry entry)
        {
            Claimed[entry.Difficulty] = entry.BmsName;
            Preserved.Remove(entry.Difficulty);
            NextCache[entry.Difficulty] = entry;
            if (!string.IsNullOrWhiteSpace(entry.StageCoverFile))
                StageCovers.Add(entry.StageCoverFile);
        }
    }

    private static void ConvertChart(string bmsPath, string songName, string outDir, string audioFileName,
        Dictionary<string, HwaCacheEntry> cache, HashSet<string> existingTxtNames, SongCharts charts, ConversionStats stats, MelonLogger.Instance logger)
    {
        string bmsName = Path.GetFileName(bmsPath);
        string difficulty = null;
        try
        {
            difficulty = ChartConversion.ResolveDifficulty(bmsPath, songName, logger.Warning);
            if (charts.Claimed.TryGetValue(difficulty, out var owner))
            {
                logger.Warning($"'{songName}': '{bmsName}' also resolves to {difficulty}, already taken by '{owner}' - skipped. Give it a different difficulty name or trailing number (1-{ChartConversion.SelectableDifficulties.Length}).");
                return;
            }

            var bmsInfo = new FileInfo(bmsPath);
            if (IsCacheHit(cache, difficulty, bmsName, bmsInfo, audioFileName, existingTxtNames, out var cached))
            {
                charts.Claim(cached);
                stats.CachedCharts++;
                return;
            }

            var chart = ExportChart(bmsPath, bmsName, songName, outDir, audioFileName, difficulty, logger);
            if (chart == null)
            {
                charts.Preserved.Add(difficulty);
                return;
            }

            charts.Claim(new HwaCacheEntry
            {
                Difficulty = difficulty,
                BmsName = bmsName,
                BmsLength = bmsInfo.Length,
                BmsLastWriteUtcTicks = bmsInfo.LastWriteTimeUtc.Ticks,
                AudioFileName = audioFileName,
                StageCoverFile = ChartConversion.ResolveStageCoverFileName(chart.StageFile) ?? string.Empty
            });
            charts.AnyConverted = true;
            stats.ConvertedCharts++;
        }
        catch (Exception ex)
        {
            stats.FailedCharts++;
            if (difficulty != null && !charts.Claimed.ContainsKey(difficulty))
                charts.Preserved.Add(difficulty);
            logger.Error($"'{songName}': failed to convert '{bmsName}': {ex}");
        }
    }

    private static bool IsCacheHit(
        Dictionary<string, HwaCacheEntry> cache,
        string difficulty,
        string bmsName,
        FileInfo bmsInfo,
        string audioFileName,
        HashSet<string> existingTxtNames,
        out HwaCacheEntry cached)
    {
        return cache.TryGetValue(difficulty, out cached) &&
            string.Equals(cached.BmsName, bmsName, StringComparison.OrdinalIgnoreCase) &&
            cached.BmsLength == bmsInfo.Length &&
            cached.BmsLastWriteUtcTicks == bmsInfo.LastWriteTimeUtc.Ticks &&
            string.Equals(cached.AudioFileName, audioFileName, StringComparison.OrdinalIgnoreCase) &&
            existingTxtNames != null &&
            existingTxtNames.Contains(difficulty + ".txt");
    }

    /// <summary>Writes one BMS as "&lt;difficulty&gt;.txt". Returns null (nothing written) when it has no playable notes.</summary>
    private static BmsChart ExportChart(string bmsPath, string bmsName, string songName, string outDir, string audioFileName, string difficulty, MelonLogger.Instance logger)
    {
        int warnings = 0;
        void LogChartWarning(string message)
        {
            if (++warnings <= MaxWarningsPerChart)
                logger.Warning(message);
        }

        var chart = BmsParser.Parse(bmsPath);
        if (chart.BranchNote != null)
            LogChartWarning($"'{songName}': '{bmsName}' {chart.BranchNote}");
        var timing = new BmsTiming(chart);
        var notes = ChartConversion.BuildNotes(chart, timing, songName, LogChartWarning);
        var channel18Events = ChartConversion.CollectChannel18Events(chart, timing, songName, LogChartWarning);
        if (warnings > MaxWarningsPerChart)
            logger.Warning($"'{songName}': '{bmsName}' suppressed {warnings - MaxWarningsPerChart} additional chart warning(s).");
        if (notes.Count == 0)
        {
            logger.Warning($"'{songName}': '{bmsName}' converted to 0 notes (wavDefs={chart.WavDefs.Count}, measures={chart.MaxMeasure + 1}, cellWidth={chart.CellWidth}) - check that it uses channels 11/12/16 (Right) or 13/14/15 (Left) with #WAVxxx names matching a known note type.");
            return null;
        }

        string creator = string.IsNullOrWhiteSpace(chart.Artist) ? ModMetadata.Author : chart.Artist;
        UnbeatableExporter.Export(chart, timing, notes, channel18Events, outDir, audioFileName, difficulty, creator);

        int realTurns = 0;
        for (int i = 0; i < channel18Events.Count; i++)
        {
            if (channel18Events[i].IsRealTurn)
                realTurns++;
        }
        int centerFlourishes = channel18Events.Count - realTurns;
        logger.Msg($"Converted '{songName}' [{difficulty}] from '{bmsName}' ({notes.Count} notes, {realTurns} real turns, {centerFlourishes} center-camera flourishes, {chart.MaxMeasure + 1} measures) -> {outDir}");
        return chart;
    }

    /// <summary>
    /// cover.png from the song folder, else the first #STAGEFILE image that exists (names come from the
    /// cache, so no BMS is parsed again on cache hits), else no cover at all.
    /// </summary>
    private static void SyncCover(string songDir, string outDir, string songName, SongCharts charts, MelonLogger.Instance logger)
    {
        string coverSrc = Path.Combine(songDir, HwaCacheStore.CoverFileName);
        string coverDest = Path.Combine(outDir, HwaCacheStore.CoverFileName);
        if (File.Exists(coverSrc))
        {
            TryCopyOptionalMedia(coverSrc, coverDest, songName, HwaCacheStore.CoverFileName, logger);
            return;
        }

        string stageCover = ChartConversion.FindStageCover(songDir, charts.StageCovers);
        if (stageCover != null)
            TryCopyOptionalMedia(stageCover, coverDest, songName, HwaCacheStore.CoverFileName, logger);
        else
            RemoveStaleMediaIfExists(coverDest, HwaCacheStore.CoverFileName, songName, logger);
    }

    private static void SyncOptionalMedia(string songDir, string outDir, string fileName, string songName, MelonLogger.Instance logger)
    {
        string src = Path.Combine(songDir, fileName);
        string dest = Path.Combine(outDir, fileName);
        if (File.Exists(src))
            TryCopyOptionalMedia(src, dest, songName, fileName, logger);
        else
            RemoveStaleMediaIfExists(dest, fileName, songName, logger);
    }

    private static void RemoveStaleMediaIfExists(string dest, string fileName, string songName, MelonLogger.Instance logger)
    {
        if (HwaCacheStore.TryDeleteIfExists(
            dest,
            (_, ex) => logger.Warning($"'{songName}': could not remove stale '{fileName}' ({ex.Message}) - continuing.")))
        {
            logger.Msg($"'{songName}': removed stale '{fileName}' - source file was removed.");
        }
    }

    private static void TryCopyOptionalMedia(string src, string dest, string songName, string fileName, MelonLogger.Instance logger)
    {
        try
        {
            ChartConversion.CopyIfChanged(src, dest);
        }
        catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException || ex is ArgumentException || ex is NotSupportedException)
        {
            logger.Warning($"'{songName}': could not copy optional '{fileName}' ({ex.Message}) - continuing.");
        }
    }

    private static void PruneStaleAudio(string[] existingOutFiles, string activeAudioFileName, string songName, MelonLogger.Instance logger)
    {
        foreach (var existing in existingOutFiles)
        {
            if (!ChartConversion.IsAudioFile(existing)) continue;

            string fileName = Path.GetFileName(existing);
            if (string.Equals(fileName, activeAudioFileName, StringComparison.OrdinalIgnoreCase)) continue;

            if (TryDeleteFile(existing, songName, $"stale audio '{fileName}'", logger))
                logger.Msg($"'{songName}': removed stale audio '{fileName}' (replaced by '{activeAudioFileName}').");
        }
    }

    /// <summary>
    /// LoadCustoms() parses every *.txt in the song folder, so a chart left behind by an earlier
    /// run (under a difficulty that no longer has a BMS) would keep showing up as a phantom
    /// entry. Only runs once at least one chart converted, and difficulties whose BMS failed this run
    /// are passed in as live too, so a bad run never wipes a good one.
    /// </summary>
    private static void PruneStaleCharts(string[] existingOutFiles, string songName, IEnumerable<string> liveDifficulties, MelonLogger.Instance logger)
    {
        foreach (var path in ChartConversion.SelectStaleChartFiles(existingOutFiles, liveDifficulties))
        {
            string txtName = Path.GetFileName(path);
            if (TryDeleteFile(path, songName, $"stale '{txtName}'", logger))
                logger.Msg($"'{songName}': removed stale '{txtName}' - no BMS in the hwa folder maps to that difficulty any more.");
        }
    }

    private static bool TryDeleteFile(string path, string songName, string description, MelonLogger.Instance logger)
    {
        return HwaCacheStore.TryDelete(
            path,
            (_, ex) => logger.Warning($"'{songName}': could not remove {description} ({ex.Message}) - continuing."));
    }
}
