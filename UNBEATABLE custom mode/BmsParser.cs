using System;
using System.Globalization;
using System.IO;
using System.Text;

namespace BmsToUnbeatable;

public static class BmsParser
{
    private static readonly UTF8Encoding StrictUtf8 =
        new(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);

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

    public static BmsChart Parse(string path)
    {
        byte[] bytes = File.ReadAllBytes(path);
        return ParseContent(DecodeBmsBytes(bytes));
    }

    public static BmsChart ParseContent(string content)
    {
        var chart = new BmsChart();
        if (string.IsNullOrEmpty(content)) return chart;

        int maxWavIdLength = 2;
        int maxBpmIdLength = 2;
        int maxStopIdLength = 2;

        using var reader = new StringReader(content);
        string rawLine;
        while ((rawLine = reader.ReadLine()) != null)
        {
            var line = rawLine.Trim();
            if (line.Length < 2 || line[0] != '#') continue;

            // Hot path: measure data line "#dddcc:data" (90%+ of a typical BMS file)
            if (line.Length >= 7 && line[6] == ':' &&
                IsAsciiDigit(line[1]) && IsAsciiDigit(line[2]) && IsAsciiDigit(line[3]) &&
                IsAsciiDigit(line[4]) && IsAsciiDigit(line[5]))
            {
                int measure = (line[1] - '0') * 100 + (line[2] - '0') * 10 + (line[3] - '0');
                string channel = NumericChannels[(line[4] - '0') * 10 + (line[5] - '0')];
                string data = line.Substring(7).Trim();
                chart.AddChannelData(measure, channel, data);
                continue;
            }

            if (TryParseKeyedDirective(line, "#WAV", out string wavId, out string wavValue))
            {
                maxWavIdLength = Math.Max(maxWavIdLength, wavId.Length);
                chart.WavDefs[wavId] = wavValue;
                continue;
            }

            if (line.StartsWith("#BPM", StringComparison.OrdinalIgnoreCase))
            {
                if (line.Length > 4 && char.IsWhiteSpace(line[4]))
                {
                    if (TryParsePositive(line.Substring(5), out var initVal))
                        chart.InitialBpm = initVal;
                }
                else if (TryParseKeyedDirective(line, "#BPM", out string bpmId, out string bpmValue))
                {
                    maxBpmIdLength = Math.Max(maxBpmIdLength, bpmId.Length);
                    if (TryParsePositive(bpmValue, out var extVal))
                        chart.BpmDefs[bpmId] = extVal;
                }
                continue;
            }

            if (TryParseKeyedDirective(line, "#STOP", out string stopId, out string stopValue))
            {
                maxStopIdLength = Math.Max(maxStopIdLength, stopId.Length);
                if (TryParsePositive(stopValue, out var stopVal))
                    chart.StopDefs[stopId] = stopVal;
                continue;
            }

            if (TryParseHeaderDirective(line, "#TITLE", out string title))
                chart.Title = title;
            else if (TryParseHeaderDirective(line, "#ARTIST", out string artist))
                chart.Artist = artist;
            else if (TryParseHeaderDirective(line, "#GENRE", out string genre))
                chart.Genre = genre;
            else if (TryParseHeaderDirective(line, "#STAGEFILE", out string stageFile))
                chart.StageFile = stageFile;
        }

        chart.CellWidth = maxWavIdLength;
        chart.BpmCellWidth = maxBpmIdLength;
        chart.StopCellWidth = maxStopIdLength;
        return chart;
    }

    /// <summary>
    /// Detects UTF-8 BOM or valid strict UTF-8 before falling back to Shift-JIS so UTF-8 BMS files
    /// (e.g. Korean or UTF-8 Japanese metadata/WAV names) are not mojibaked.
    /// </summary>
    public static string ReadBmsText(string path)
    {
        byte[] bytes = File.ReadAllBytes(path);
        return DecodeBmsBytes(bytes);
    }

    public static string DecodeBmsBytes(byte[] bytes)
    {
        if (bytes == null || bytes.Length == 0) return string.Empty;

        if (bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF)
        {
            return Encoding.UTF8.GetString(bytes, 3, bytes.Length - 3);
        }

        if (bytes.Length >= 2 && bytes[0] == 0xFF && bytes[1] == 0xFE)
        {
            return Encoding.Unicode.GetString(bytes, 2, bytes.Length - 2);
        }

        if (bytes.Length >= 2 && bytes[0] == 0xFE && bytes[1] == 0xFF)
        {
            return Encoding.BigEndianUnicode.GetString(bytes, 2, bytes.Length - 2);
        }

        try
        {
            return StrictUtf8.GetString(bytes);
        }
        catch (DecoderFallbackException)
        {
            try
            {
                return Encoding.GetEncoding("shift_jis").GetString(bytes);
            }
            catch (ArgumentException)
            {
                return Encoding.UTF8.GetString(bytes);
            }
            catch (NotSupportedException)
            {
                return Encoding.UTF8.GetString(bytes);
            }
        }
    }

    private static bool TryParseKeyedDirective(string line, string prefix, out string id, out string value)
    {
        id = null;
        value = null;

        int prefixLen = prefix.Length;
        if (line.Length <= prefixLen + 1 || !line.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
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
        value = line.Substring(valStart).Trim();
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

        value = line.Substring(len + 1).Trim();
        return true;
    }

    private static bool IsAsciiDigit(char c) => c >= '0' && c <= '9';

    private static bool IsAsciiAlphanumeric(char c) =>
        (c >= '0' && c <= '9') ||
        (c >= 'A' && c <= 'Z') ||
        (c >= 'a' && c <= 'z');

    // Tolerant: a malformed, non-finite, or non-positive #BPM/#STOP value is ignored instead of
    // aborting the whole song (BPM <= 0 or Infinity/NaN would corrupt timestamps).
    private static bool TryParsePositive(string s, out double value) =>
        double.TryParse(s.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out value) &&
        !double.IsNaN(value) &&
        !double.IsInfinity(value) &&
        value > 0;
}
