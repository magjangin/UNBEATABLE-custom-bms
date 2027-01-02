using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;

namespace BmsToUnbeatable;

public static class BmsParser
{
    // Pre-allocated command exclusions for IsObjectId so #WAV/#BPM/#STOP lines do not allocate params arrays.
    private static readonly string[] WavCommandNames = { "CMD", "VOL", "PAN" };
    private static readonly string[] BpmCommandNames = { "MAX", "MIN" };

    // Interned "00".."99" channel keys: measure lines are 90%+ of a BMS file, so this removes one
    // string allocation per line and lets the per-measure channel dictionaries share key instances.
    private static readonly string[] NumericChannels = CreateNumericChannels();

    private static string[] CreateNumericChannels()
    {
        var channels = new string[100];
        for (int i = 0; i < channels.Length; i++)
            channels[i] = i.ToString("D2", CultureInfo.InvariantCulture);
        return channels;
    }

    private const int MaxInitialReadBufferBytes = 1024 * 1024;

    /// <summary>
    /// Reads a file while allowing concurrent writers/deleters. File.ReadAllBytes denies write sharing,
    /// so a chart or cache kept open in an editor would fail with a sharing violation.
    /// </summary>
    internal static byte[] ReadAllBytesShared(string path)
    {
        using (var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
        {
            if (stream.Length > int.MaxValue)
                throw new IOException($"File is too large ({stream.Length} bytes): {path}");
            using (var buffer = new MemoryStream((int)Math.Min(Math.Max(0L, stream.Length), MaxInitialReadBufferBytes)))
            {
                stream.CopyTo(buffer);
                return buffer.Length == buffer.Capacity ? buffer.GetBuffer() : buffer.ToArray();
            }
        }
    }

    internal static string[] ReadAllLinesShared(string path)
    {
        using (var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
        using (var reader = new StreamReader(stream, Encoding.UTF8, detectEncodingFromByteOrderMarks: true))
        {
            var lines = new List<string>();
            string line;
            while ((line = reader.ReadLine()) != null)
                lines.Add(line);
            return lines.ToArray();
        }
    }

    public static BmsChart Parse(string path)
    {
        byte[] bytes = ReadAllBytesShared(path);
        return ParseContent(DecodeBmsBytes(bytes));
    }

    public static BmsChart ParseContent(string content)
    {
        var chart = new BmsChart();
        if (string.IsNullOrEmpty(content)) return chart;

        // Without this every #RANDOM/#IF branch is read at once and their notes overlap (v0.5.6).
        content = BmsControlFlow.Apply(content, out var branches);
        chart.BranchNote = branches.Describe();

        int maxWavIdLength = 2;
        int maxBpmIdLength = 2;
        int maxStopIdLength = 2;

        using var reader = new StringReader(content);
        string rawLine;
        while ((rawLine = reader.ReadLine()) != null)
        {
            int first = 0;
            while (first < rawLine.Length && char.IsWhiteSpace(rawLine[first]))
                first++;
            if (rawLine.Length - first < 2 || rawLine[first] != '#')
                continue;

            string line = first == 0 && !char.IsWhiteSpace(rawLine[rawLine.Length - 1])
                ? rawLine
                : TrimSlice(rawLine, first);
            if (TryParseMeasureLine(line, chart))
                continue;

            ParseDirectiveLine(line, chart, ref maxWavIdLength, ref maxBpmIdLength, ref maxStopIdLength);
        }

        chart.CellWidth = maxWavIdLength;
        chart.BpmCellWidth = maxBpmIdLength;
        chart.StopCellWidth = maxStopIdLength;
        return chart;
    }

    // Hot path: measure data line "#dddcc:data" (90%+ of a typical BMS file)
    private static bool TryParseMeasureLine(string line, BmsChart chart)
    {
        if (line.Length < 7 || line[6] != ':' ||
            !IsAsciiDigit(line[1]) || !IsAsciiDigit(line[2]) || !IsAsciiDigit(line[3]) ||
            !IsAsciiDigit(line[4]) || !IsAsciiDigit(line[5]))
        {
            return false;
        }

        int measure = (line[1] - '0') * 100 + (line[2] - '0') * 10 + (line[3] - '0');
        string channel = NumericChannels[(line[4] - '0') * 10 + (line[5] - '0')];
        string data = TrimSlice(line, 7);
        chart.AddChannelData(measure, channel, data);
        return true;
    }

    private static void ParseDirectiveLine(
        string line,
        BmsChart chart,
        ref int maxWavIdLength,
        ref int maxBpmIdLength,
        ref int maxStopIdLength)
    {
        char key = line[1];
        if (key >= 'A' && key <= 'Z')
            key = (char)(key + ('a' - 'A'));

        switch (key)
        {
            case 'w':
                if (TryParseKeyedDirective(line, "#WAV", out string wavId, out string wavValue) &&
                    IsObjectId(wavId, WavCommandNames))
                {
                    maxWavIdLength = Math.Max(maxWavIdLength, wavId.Length);
                    chart.WavDefs[wavId] = wavValue;
                }
                break;

            case 'b':
                if (line.StartsWith("#BPM", StringComparison.OrdinalIgnoreCase))
                    ParseBpmDirective(line, chart, ref maxBpmIdLength);
                break;

            case 's':
                if (TryParseKeyedDirective(line, "#STOP", out string stopId, out string stopValue))
                {
                    if (IsObjectId(stopId, null) && TryParsePositive(stopValue, out var stopVal))
                    {
                        maxStopIdLength = Math.Max(maxStopIdLength, stopId.Length);
                        chart.StopDefs[stopId] = stopVal;
                    }
                }
                else if (TryParseHeaderDirective(line, "#STAGEFILE", out string stageFile))
                {
                    chart.StageFile = stageFile;
                }
                break;

            case 't':
                if (TryParseHeaderDirective(line, "#TITLE", out string title))
                    chart.Title = title;
                break;

            case 'a':
                if (TryParseHeaderDirective(line, "#ARTIST", out string artist))
                    chart.Artist = artist;
                break;

            case 'g':
                if (TryParseHeaderDirective(line, "#GENRE", out string genre))
                    chart.Genre = genre;
                break;
        }
    }

    private static void ParseBpmDirective(string line, BmsChart chart, ref int maxBpmIdLength)
    {
        const int prefixLen = 4; // "#BPM"
        if (line.Length > prefixLen && char.IsWhiteSpace(line[prefixLen]))
        {
            if (TryParsePositive(TrimSlice(line, prefixLen + 1), out var initVal))
                chart.InitialBpm = initVal;
            return;
        }

        if (TryParseKeyedValue(line, prefixLen, out string bpmId, out string bpmValue) &&
            IsObjectId(bpmId, BpmCommandNames) && TryParsePositive(bpmValue, out var extVal))
        {
            maxBpmIdLength = Math.Max(maxBpmIdLength, bpmId.Length);
            chart.BpmDefs[bpmId] = extVal;
        }
    }

    /// <summary>
    /// Detects UTF-8 BOM or valid strict UTF-8 before falling back to Shift-JIS / CP949 so UTF-8 BMS files
    /// (e.g. Korean or UTF-8 Japanese metadata/WAV names) are not mojibaked.
    /// </summary>
    public static string ReadBmsText(string path)
    {
        byte[] bytes = ReadAllBytesShared(path);
        return DecodeBmsBytes(bytes);
    }

    private static readonly Encoding Utf32BigEndian = new UTF32Encoding(bigEndian: true, byteOrderMark: false);

    public static string DecodeBmsBytes(byte[] bytes) => Compose(DecodeRaw(bytes));

    /// <summary>
    /// Joins decomposed text (macOS writes Hangul as separate jamo and accents as combining marks), which the game font
    /// draws as loose letters. Mono's Normalize works in game; do not port this to an IL2CPP mod, where it is a no-op.
    /// </summary>
    public static string Compose(string text)
    {
        if (string.IsNullOrEmpty(text)) return text;
        try
        {
            return text.Normalize(NormalizationForm.FormC);
        }
        catch (ArgumentException)
        {
            return text; // lone surrogate
        }
    }

    private static string DecodeRaw(byte[] bytes)
    {
        if (bytes == null || bytes.Length == 0) return string.Empty;

        foreach (var (bom, encoding) in ByteOrderMarks)
        {
            if (StartsWith(bytes, bom))
                return encoding.GetString(bytes, bom.Length, bytes.Length - bom.Length);
        }

        // Validate first instead of letting a throwing UTF8Encoding reject the bytes: every Shift-JIS
        // chart used to cost a DecoderFallbackException (expensive on Mono) before the real decode.
        if (IsValidUtf8(bytes))
            return Encoding.UTF8.GetString(bytes);

        return LegacyTextDecoder.Decode(bytes, preferJapanese: true) ?? Encoding.UTF8.GetString(bytes);
    }

    // Order matters: the 4-byte UTF-32 marks come before the 2-byte UTF-16 ones because UTF-32 LE starts with FF FE 00 00.
    private static readonly (byte[] Bom, Encoding Encoding)[] ByteOrderMarks =
    {
        (new byte[] { 0xEF, 0xBB, 0xBF }, Encoding.UTF8),
        (new byte[] { 0xFF, 0xFE, 0x00, 0x00 }, Encoding.UTF32),
        (new byte[] { 0x00, 0x00, 0xFE, 0xFF }, Utf32BigEndian),
        (new byte[] { 0xFF, 0xFE }, Encoding.Unicode),
        (new byte[] { 0xFE, 0xFF }, Encoding.BigEndianUnicode),
    };

    private static bool StartsWith(byte[] bytes, byte[] prefix)
    {
        if (bytes.Length < prefix.Length) return false;
        for (int i = 0; i < prefix.Length; i++)
            if (bytes[i] != prefix[i]) return false;
        return true;
    }

    /// <summary>
    /// True when <paramref name="bytes"/> is well-formed UTF-8 per Unicode Table 3-7 (no overlong forms,
    /// no UTF-16 surrogates, nothing above U+10FFFF) - exactly what a throwing UTF8Encoding accepts.
    /// </summary>
    public static bool IsValidUtf8(byte[] bytes)
    {
        if (bytes == null) return true;

        int n = bytes.Length;
        int i = 0;
        while (i < n)
        {
            byte b = bytes[i];
            if (b < 0x80)
            {
                i++;
                continue;
            }

            int trail = Utf8TrailLength(b, out byte firstMin, out byte firstMax);
            if (trail == 0) return false;
            if (i + trail >= n) return false;

            byte first = bytes[i + 1];
            if (first < firstMin || first > firstMax) return false;
            for (int k = 2; k <= trail; k++)
            {
                byte c = bytes[i + k];
                if (c < 0x80 || c > 0xBF) return false;
            }

            i += trail + 1;
        }

        return true;
    }

    /// <summary>
    /// Continuation bytes that follow <paramref name="lead"/> and the allowed range of the first one; 0 for a byte
    /// that cannot start a sequence (0x80-0xC1: stray continuation / overlong lead, 0xF5-0xFF: above U+10FFFF).
    /// </summary>
    private static int Utf8TrailLength(byte lead, out byte firstMin, out byte firstMax)
    {
        firstMin = lead == 0xE0 ? (byte)0xA0 : lead == 0xF0 ? (byte)0x90 : (byte)0x80;
        firstMax = lead == 0xED ? (byte)0x9F : lead == 0xF4 ? (byte)0x8F : (byte)0xBF;
        if (lead < 0xC2 || lead > 0xF4) return 0;
        return lead < 0xE0 ? 1 : lead < 0xF0 ? 2 : 3;
    }

    /// <summary>
    /// True when a key is an object id (up to 3 characters) and not a command that merely looks like one
    /// (<c>#WAVCMD</c>, <c>#WAVVOL</c>, <c>#WAVPAN</c>, <c>#BPMMAX</c>, <c>#BPMMIN</c>). Counting those as 3-char ids
    /// switched a normal 2-char chart to 3-char cells and lost most of its notes.
    /// </summary>
    private static bool IsObjectId(string id, string[] commands)
    {
        if (id.Length > 3)
            return false;

        if (commands != null)
        {
            foreach (string command in commands)
            {
                if (string.Equals(id, command, StringComparison.OrdinalIgnoreCase))
                    return false;
            }
        }

        return true;
    }

    private static bool TryParseKeyedDirective(string line, string prefix, out string id, out string value)
    {
        int prefixLen = prefix.Length;
        if (line.Length <= prefixLen + 1 || !line.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
        {
            id = null;
            value = null;
            return false;
        }

        return TryParseKeyedValue(line, prefixLen, out id, out value);
    }

    private static bool TryParseKeyedValue(string line, int prefixLen, out string id, out string value)
    {
        id = null;
        value = null;

        if (line.Length <= prefixLen + 1)
            return false;

        int i = prefixLen;
        while (i < line.Length && IsAsciiAlphanumeric(line[i]))
            i++;

        if (i == prefixLen || i >= line.Length || !char.IsWhiteSpace(line[i]))
            return false;

        int valStart = i;
        while (valStart < line.Length && char.IsWhiteSpace(line[valStart]))
            valStart++;

        if (valStart >= line.Length)
            return false;

        id = line.Substring(prefixLen, i - prefixLen);
        value = TrimSlice(line, valStart);
        return value.Length > 0;
    }

    private static bool TryParseHeaderDirective(string line, string directive, out string value)
    {
        value = null;
        int len = directive.Length;
        if (line.Length < len || !line.StartsWith(directive, StringComparison.OrdinalIgnoreCase))
            return false;

        if (line.Length == len)
        {
            value = string.Empty;
            return true;
        }

        if (!char.IsWhiteSpace(line[len]))
            return false;

        value = TrimSlice(line, len + 1);
        return true;
    }

    private static string TrimSlice(string s, int start)
    {
        int end = s.Length;
        while (start < end && char.IsWhiteSpace(s[start])) start++;
        while (end > start && char.IsWhiteSpace(s[end - 1])) end--;
        return start == end ? string.Empty : (start == 0 && end == s.Length ? s : s.Substring(start, end - start));
    }

    private static bool IsAsciiDigit(char c) => c >= '0' && c <= '9';

    private static bool IsAsciiAlphanumeric(char c) =>
        IsAsciiDigit(c) ||
        (c >= 'A' && c <= 'Z') ||
        (c >= 'a' && c <= 'z');

    // Tolerant: a malformed, non-finite, or non-positive #BPM/#STOP value is ignored instead of
    // aborting the whole song (BPM <= 0 or Infinity/NaN would corrupt timestamps).
    private static bool TryParsePositive(string s, out double value) =>
        double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out value) &&
        BmsTiming.IsFinitePositive(value);
}
