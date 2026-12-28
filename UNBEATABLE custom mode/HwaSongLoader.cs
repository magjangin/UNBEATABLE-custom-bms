using System;
using System.Collections.Generic;
using System.Diagnostics;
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
        string gameRoot = MelonEnvironment.GameRootDirectory;
        string persistentData = Application.persistentDataPath;
        if (string.IsNullOrWhiteSpace(gameRoot) || string.IsNullOrWhiteSpace(persistentData))
        {
            logger.Warning("HwaSongLoader: GameRootDirectory or persistentDataPath is unavailable - skipping conversion.");
            return;
        }

        var sw = Stopwatch.StartNew();
        string hwaRoot = Path.Combine(gameRoot, "hwa");
        string customSongsRoot = Path.Combine(persistentData, "CustomSongs");
        string[] songDirs;
        bool hwaRootExisted;
        try
        {
            // A missing hwa/ means a fresh or different install sharing the same persistentDataPath
            // (e.g. a second, downgraded copy of the game): none of the converted songs came from it.
            hwaRootExisted = Directory.Exists(hwaRoot);
            Directory.CreateDirectory(hwaRoot);
            Directory.CreateDirectory(customSongsRoot);
            songDirs = Directory.GetDirectories(hwaRoot);
        }
        catch (Exception ex)
        {
            // Runs inside OnInitializeMelon: an unwritable or missing folder must surface as one clear log
            // line instead of an unhandled exception out of the mod's initializer.
            logger.Error($"HwaSongLoader: cannot prepare '{hwaRoot}' or '{customSongsRoot}' ({ex.Message}) - skipping conversion.");
            return;
        }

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

    /// <summary>
    /// A CustomSongs/&lt;song&gt;/ folder this mod created (it holds ".hwa-cache") whose hwa/&lt;song&gt;/ source
    /// is gone would otherwise stay in song select forever. Only the files the mod itself wrote are
    /// removed (HwaCacheStore.DeleteOwnedFiles); the folder is deleted only if nothing else is left.
    /// Folders without ".hwa-cache" (native custom songs, -customsongs users) are never touched.
    /// Everything removed is a regenerable copy of hwa/&lt;song&gt;/.
    /// </summary>
    private static void PruneOrphanedSongs(string customSongsRoot, string[] songDirs, ConversionStats stats, MelonLogger.Instance logger)
    {
        var orphans = HwaCacheStore.SelectOrphanedSongFolders(
            Directory.GetDirectories(customSongsRoot),
            songDirs.Select(Path.GetFileName));

        foreach (var outDir in orphans)
        {
            string songName = Path.GetFileName(outDir);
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
        string songName = Path.GetFileName(songDir.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar));
        if (!ChartConversion.IsValidSongFolderName(songName))
        {
            logger.Warning($"Skipping folder '{songName}' - invalid or reserved Windows folder name.");
            return;
        }

        string[] songFiles = Directory.GetFiles(songDir);

        var bmsPaths = songFiles
            .Where(ChartConversion.IsBmsFile)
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

        // Nothing is written to CustomSongs/<song> until at least one chart converts (or is cached), and
        // ".hwa-cache" is saved before the audio/media copies. Every folder the mod creates therefore carries
        // the marker that orphan cleanup relies on; a folder whose charts never converted used to keep a
        // copied (tens of MB) audio file that nothing would ever remove.
        string outDir = Path.Combine(customSongsRoot, songName);
        string audioFileName = Path.GetFileName(audioPath);
        string[] existingOutFiles = Directory.Exists(outDir) ? Directory.GetFiles(outDir) : new string[0];

        var cache = HwaCacheStore.Load(outDir, ModMetadata.CacheFormatVersion, msg => logger.Warning($"'{songName}': {msg}"));
        var nextCache = new Dictionary<string, HwaCacheEntry>(StringComparer.OrdinalIgnoreCase);
        bool cacheDirty = false;

        // difficulty -> the BMS that claimed it, so a second chart landing on the same difficulty
        // can be reported instead of silently losing to AddBeatmapToCustomSong's swallowed
        // "Duplicate difficulty" throw.
        var claimed = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var claimedOrder = new List<string>(bmsPaths.Count);

        // Difficulties whose BMS failed to convert this run (exception or 0 notes). Their previously
        // exported .txt is kept so one broken edit does not delete a chart that used to work.
        var preserved = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var bmsPath in bmsPaths)
        {
            string bmsName = Path.GetFileName(bmsPath);
            string difficulty = null;
            try
            {
                difficulty = ChartConversion.ResolveDifficulty(bmsPath, songName, logger.Warning);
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
                    claimedOrder.Add(difficulty);
                    preserved.Remove(difficulty);
                    nextCache[difficulty] = cached;
                    stats.CachedCharts++;
                    continue;
                }

                int chartWarnings = 0;
                int suppressedWarnings = 0;
                void LogChartWarning(string message)
                {
                    if (chartWarnings < MaxWarningsPerChart)
                    {
                        chartWarnings++;
                        logger.Warning(message);
                    }
                    else
                    {
                        suppressedWarnings++;
                    }
                }

                var chart = BmsParser.Parse(bmsPath);
                if (chart.BranchNote != null)
                    LogChartWarning($"'{songName}': '{bmsName}' {chart.BranchNote}");
                var timing = new BmsTiming(chart);
                var notes = ChartConversion.BuildNotes(chart, timing, songName, LogChartWarning);
                var channel18Events = ChartConversion.CollectChannel18Events(chart, timing, songName, LogChartWarning);
                if (suppressedWarnings > 0)
                    logger.Warning($"'{songName}': '{bmsName}' suppressed {suppressedWarnings} additional chart warning(s).");
                if (notes.Count == 0)
                {
                    logger.Warning($"'{songName}': '{bmsName}' converted to 0 notes (wavDefs={chart.WavDefs.Count}, measures={chart.MaxMeasure + 1}, cellWidth={chart.CellWidth}) - check that it uses channels 11/12/16 (Right) or 13/14/15 (Left) with #WAVxxx names matching a known note type.");
                    preserved.Add(difficulty);
                    continue;
                }

                string creator = string.IsNullOrWhiteSpace(chart.Artist) ? "hwa" : chart.Artist;
                UnbeatableExporter.Export(chart, timing, notes, channel18Events, outDir, audioFileName, difficulty, creator);
                claimed[difficulty] = bmsName;
                claimedOrder.Add(difficulty);
                preserved.Remove(difficulty);
                nextCache[difficulty] = new HwaCacheEntry
                {
                    Difficulty = difficulty,
                    BmsName = bmsName,
                    BmsLength = bmsInfo.Length,
                    BmsLastWriteUtcTicks = bmsInfo.LastWriteTimeUtc.Ticks,
                    AudioFileName = audioFileName,
                    StageCoverFile = ChartConversion.ResolveStageCoverFileName(chart.StageFile) ?? string.Empty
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
                if (difficulty != null && !claimed.ContainsKey(difficulty))
                    preserved.Add(difficulty);
                logger.Error($"'{songName}': failed to convert '{bmsName}': {ex}");
            }
        }

        if (claimed.Count == 0)
        {
            logger.Warning($"'{songName}': none of the {bmsPaths.Count} BMS file(s) produced a chart - leaving any previously converted files in place.");
            return;
        }

        Directory.CreateDirectory(outDir);
        if (cacheDirty || nextCache.Count != cache.Count)
        {
            HwaCacheStore.Save(outDir, ModMetadata.CacheFormatVersion, nextCache.Values);
        }

        ChartConversion.CopyIfChanged(audioPath, Path.Combine(outDir, audioFileName));

        // A chart kept from an earlier run (preserved) still names the audio it was exported with, and the
        // game takes a custom song's audio from whichever .txt it reads first - so older audio stays until
        // every chart has converted against the new one.
        if (!ChartConversion.KeepsPreviousChart(existingOutFiles, preserved))
            PruneStaleAudio(existingOutFiles, audioFileName, songName, logger);

        bool hasExplicitCover = File.Exists(Path.Combine(songDir, "cover.png"));
        if (hasExplicitCover)
            SyncOptionalMedia(songDir, outDir, "cover.png", songName, logger);
        SyncOptionalMedia(songDir, outDir, "video.mp4", songName, logger);
        SyncOptionalMedia(songDir, outDir, "video.webm", songName, logger);

        // Sync #STAGEFILE fallback cover or prune stale cover.png using cached StageCoverFile metadata
        // (no BMS re-parsing needed on cache hits).
        if (!hasExplicitCover)
        {
            string coverDest = Path.Combine(outDir, "cover.png");
            var stageCoverNames = new List<string>(claimedOrder.Count);
            foreach (string diff in claimedOrder)
            {
                if (nextCache.TryGetValue(diff, out var entry))
                    stageCoverNames.Add(entry.StageCoverFile);
            }
            string stageCover = ChartConversion.FindStageCover(songDir, stageCoverNames);

            if (stageCover != null)
            {
                ChartConversion.CopyIfChanged(stageCover, coverDest);
            }
            else if (File.Exists(coverDest))
            {
                if (TryDeleteFile(coverDest, songName, "stale 'cover.png'", logger))
                    logger.Msg($"'{songName}': removed stale 'cover.png' - source file was removed.");
            }
        }

        PruneStaleCharts(existingOutFiles, songName, claimed.Keys.Concat(preserved), logger);
    }

    private static void SyncOptionalMedia(string songDir, string outDir, string fileName, string songName, MelonLogger.Instance logger)
    {
        string src = Path.Combine(songDir, fileName);
        string dest = Path.Combine(outDir, fileName);
        if (File.Exists(src))
        {
            ChartConversion.CopyIfChanged(src, dest);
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
        try
        {
            ChartConversion.ClearReadOnly(path);
            File.Delete(path);
            return true;
        }
        catch (Exception ex)
        {
            logger.Warning($"'{songName}': could not remove {description} ({ex.Message}) - continuing.");
            return false;
        }
    }
}
