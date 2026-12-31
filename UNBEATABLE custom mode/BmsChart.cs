using System;
using System.Collections.Generic;

namespace BmsToUnbeatable;

public sealed class BmsChart
{
    private const int MaxMergedSlots = 65536;

    public string Title = "";
    public string Artist = "";
    public string Genre = "";
    public string StageFile = "";
    public double InitialBpm = 130.0;

    /// <summary>One-line note for the log when the chart had #RANDOM/#IF branches, otherwise null.</summary>
    public string BranchNote;

    public Dictionary<string, double> BpmDefs = new(StringComparer.OrdinalIgnoreCase);   // #BPMxx -> value
    public Dictionary<string, double> StopDefs = new(StringComparer.OrdinalIgnoreCase);  // #STOPxx -> value (in 1/192 of a whole measure)
    public Dictionary<string, string> WavDefs = new(StringComparer.OrdinalIgnoreCase);   // #WAVxxx -> filename

    // measure -> channel -> raw object string (e.g. "0011000000000000")
    public Dictionary<int, Dictionary<string, string>> Measures = new();

    // Stores all raw lines when duplicate (measure, channel) lines appear in the same chart.
    private readonly Dictionary<(int Measure, string Channel), List<string>> _channelLayers = new();
    private int _maxMeasure;

    // Cell width in characters for WAV measure-data slot codes (minimum 2).
    // Timing channels use their own widths: "03" is always 2-char hex; "08"/"09" use BpmCellWidth/StopCellWidth.
    public int CellWidth = 2;
    public int BpmCellWidth = 2;
    public int StopCellWidth = 2;

    public int MaxMeasure => Measures.Count == 0 ? 0 : _maxMeasure;

    public void AddChannelData(int measure, string channel, string data)
    {
        if (measure < 0 || string.IsNullOrEmpty(channel)) return;

        if (measure > _maxMeasure)
            _maxMeasure = measure;

        if (!Measures.TryGetValue(measure, out var chans))
        {
            chans = new Dictionary<string, string>(StringComparer.Ordinal);
            Measures[measure] = chans;
        }

        if (channel == "02" || !chans.TryGetValue(channel, out var existing))
        {
            chans[channel] = data ?? string.Empty;
            return;
        }

        if (string.IsNullOrEmpty(data)) return;

        if (!_channelLayers.TryGetValue((measure, channel), out var layers))
        {
            layers = new List<string> { existing };
            _channelLayers[(measure, channel)] = layers;
        }
        layers.Add(data);
    }

    public int GetChannelCellWidth(string channel) => channel switch
    {
        "03" => 2,
        "08" => BpmCellWidth,
        "09" => StopCellWidth,
        _ => CellWidth
    };

    public bool HasNonEmptyChannel(int measure, string channel)
    {
        if (_channelLayers.TryGetValue((measure, channel), out var layers))
        {
            foreach (var layer in layers)
            {
                if (!IsEmptyToken(layer)) return true;
            }
            return false;
        }

        if (Measures.TryGetValue(measure, out var chans) && chans.TryGetValue(channel, out var raw))
        {
            return !IsEmptyToken(raw);
        }

        return false;
    }

    public IReadOnlyList<string> GetChannel(int measure, string channel)
    {
        int width = GetChannelCellWidth(channel);

        if (_channelLayers.TryGetValue((measure, channel), out var layers))
        {
            return MergeLayers(layers, width);
        }

        if (Measures.TryGetValue(measure, out var chans) && chans.TryGetValue(channel, out var raw))
            return Tokenize(raw, width);

        return Array.Empty<string>();
    }

    private static string[] MergeLayers(List<string> layers, int width)
    {
        if (width <= 0) return Array.Empty<string>();

        int mergedCount = 1;
        bool hasAnySlot = false;
        foreach (var raw in layers)
        {
            int count = raw.Length / width;
            if (count <= 0) continue;
            hasAnySlot = true;
            mergedCount = LcmCapped(mergedCount, count, MaxMergedSlots);
        }

        if (!hasAnySlot) return Array.Empty<string>();

        string empty = GetEmptyToken(width);
        var merged = new string[mergedCount];
        for (int i = 0; i < mergedCount; i++)
        {
            merged[i] = empty;
        }

        foreach (var raw in layers)
        {
            int layerCount = raw.Length / width;
            if (layerCount <= 0) continue;

            for (int i = 0; i < layerCount; i++)
            {
                int offset = i * width;
                if (IsAllZeros(raw, offset, width)) continue;

                int destIdx = (int)((long)i * mergedCount / layerCount);
                merged[destIdx] = raw.Substring(offset, width);
            }
        }

        return merged;
    }

    private static int LcmCapped(int a, int b, int cap)
    {
        if (a <= 0 || b <= 0) return Math.Max(a, b);
        int reduced = a / Gcd(a, b);
        if (reduced > cap / b)
            return Math.Min(cap, Math.Max(a, b));
        return reduced * b;
    }

    private static int Gcd(int a, int b)
    {
        while (b != 0)
        {
            int t = a % b;
            a = b;
            b = t;
        }
        return a;
    }

    // Materialized (not an iterator) so callers can index/Count it without re-tokenizing.
    public static string[] Tokenize(string raw, int width)
    {
        if (string.IsNullOrEmpty(raw) || width <= 0) return Array.Empty<string>();

        int count = raw.Length / width;
        if (count == 0) return Array.Empty<string>();

        string empty = GetEmptyToken(width);
        var result = new string[count];
        for (int i = 0; i < count; i++)
        {
            int offset = i * width;
            result[i] = IsAllZeros(raw, offset, width) ? empty : raw.Substring(offset, width);
        }
        return result;
    }

    public static bool IsEmptyToken(string token)
    {
        if (string.IsNullOrEmpty(token)) return true;
        foreach (char c in token)
            if (c != '0') return false;
        return true;
    }

    private static bool IsAllZeros(string s, int offset, int length)
    {
        for (int i = 0; i < length; i++)
        {
            if (s[offset + i] != '0') return false;
        }
        return true;
    }

    private static string GetEmptyToken(int width) => width switch
    {
        2 => "00",
        3 => "000",
        _ => new string('0', width)
    };
}
