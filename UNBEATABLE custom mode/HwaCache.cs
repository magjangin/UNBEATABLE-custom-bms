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
        if (string.IsNullOrWhiteSpace(outDir)) return entries;

        string cachePath = Path.Combine(outDir, CacheFileName);
        if (!File.Exists(cachePath)) return entries;

        try
        {
            string[] lines = File.ReadAllLines(cachePath);
            if (lines.Length == 0 || !string.Equals(lines[0].Trim(), "#version=" + expectedVersion, StringComparison.Ordinal))
                return entries;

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

        return entries;
    }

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
