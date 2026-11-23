using System;
using System.Collections.Generic;
using System.Linq;

namespace BmsToUnbeatable;

public sealed class BmsChart
{
    public string Title = "";
    public string Artist = "";
    public string Genre = "";
    public double InitialBpm = 130.0;

    public Dictionary<string, double> BpmDefs = new();   // #BPMxx -> value
    public Dictionary<string, double> StopDefs = new();  // #STOPxx -> value (in 1/192 of a whole measure)
    public Dictionary<string, string> WavDefs = new(StringComparer.OrdinalIgnoreCase); // #WAVxxx -> filename

    // measure -> channel -> raw object string (e.g. "0011000000000000")
    public Dictionary<int, Dictionary<string, string>> Measures = new();

    // Cell width in characters for measure-data slot codes. Standard BMS is fixed at 2 (base36),
    // but the custom hwa editor supports variable width:
    // width = the longest #WAVxxx declaration id in the whole chart (minimum 2).
    // (The old docs/BMS_PARSING.md reference no longer exists in this repo.)
    public int CellWidth = 2;

    public int MaxMeasure => Measures.Count == 0 ? 0 : Measures.Keys.Max();

    public IReadOnlyList<string> GetChannel(int measure, string channel)
    {
        if (Measures.TryGetValue(measure, out var chans) && chans.TryGetValue(channel, out var raw))
            return Tokenize(raw, CellWidth);
        return Array.Empty<string>();
    }

    // Materialized (not an iterator) so callers can index/Count it without re-tokenizing.
    public static string[] Tokenize(string raw, int width)
    {
        int count = raw.Length / width;
        var result = new string[count];
        for (int i = 0; i < count; i++)
            result[i] = raw.Substring(i * width, width);
        return result;
    }

    public static bool IsEmptyToken(string token)
    {
        foreach (char c in token)
            if (c != '0') return false;
        return true;
    }
}

public readonly record struct BmsNote(int Measure, double Fraction, int Channel, string WavId);
