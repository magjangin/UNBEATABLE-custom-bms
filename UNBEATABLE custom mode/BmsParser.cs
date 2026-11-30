using System;
using System.Globalization;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;

namespace BmsToUnbeatable;

public static class BmsParser
{
    private static readonly Regex ExtBpmRegex = new(@"^#BPM([0-9A-Za-z]+)\s+(.+)$", RegexOptions.Compiled | RegexOptions.IgnoreCase);
    private static readonly Regex InitialBpmRegex = new(@"^#BPM\s+(.+)$", RegexOptions.Compiled | RegexOptions.IgnoreCase);
    private static readonly Regex StopRegex = new(@"^#STOP([0-9A-Za-z]+)\s+(.+)$", RegexOptions.Compiled | RegexOptions.IgnoreCase);
    private static readonly Regex MeasureRegex = new(@"^#(\d{3})(\d{2}):(.*)$", RegexOptions.Compiled);
    private static readonly Regex WavRegex = new(@"^#WAV([0-9A-Za-z]+)\s+(.+)$", RegexOptions.Compiled | RegexOptions.IgnoreCase);

    public static BmsChart Parse(string path)
    {
        string text = ReadBmsText(path);
        return ParseContent(text);
    }

    public static BmsChart ParseContent(string content)
    {
        var chart = new BmsChart();
        int maxWavIdLength = 2;
        int maxBpmIdLength = 2;
        int maxStopIdLength = 2;

        using var reader = new StringReader(content);
        string rawLine;
        while ((rawLine = reader.ReadLine()) != null)
        {
            var line = rawLine.Trim();
            if (line.Length == 0 || line[0] != '#') continue;

            var wav = WavRegex.Match(line);
            if (wav.Success)
            {
                string wavId = wav.Groups[1].Value;
                maxWavIdLength = Math.Max(maxWavIdLength, wavId.Length);
                chart.WavDefs[wavId.ToUpperInvariant()] = wav.Groups[2].Value.Trim();
                continue;
            }

            var m = MeasureRegex.Match(line);
            if (m.Success)
            {
                int measure = int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture);
                string channel = m.Groups[2].Value;
                string data = m.Groups[3].Value.Trim();
                chart.AddChannelData(measure, channel, data);
                continue;
            }

            var extBpm = ExtBpmRegex.Match(line);
            if (extBpm.Success)
            {
                string bpmId = extBpm.Groups[1].Value;
                maxBpmIdLength = Math.Max(maxBpmIdLength, bpmId.Length);
                if (TryParsePositive(extBpm.Groups[2].Value, out var extVal))
                    chart.BpmDefs[bpmId.ToUpperInvariant()] = extVal;
                continue;
            }

            var stop = StopRegex.Match(line);
            if (stop.Success)
            {
                string stopId = stop.Groups[1].Value;
                maxStopIdLength = Math.Max(maxStopIdLength, stopId.Length);
                if (TryParsePositive(stop.Groups[2].Value, out var stopVal))
                    chart.StopDefs[stopId.ToUpperInvariant()] = stopVal;
                continue;
            }

            var initBpm = InitialBpmRegex.Match(line);
            if (initBpm.Success)
            {
                if (TryParsePositive(initBpm.Groups[1].Value, out var initVal))
                    chart.InitialBpm = initVal;
                continue;
            }

            if (line.StartsWith("#TITLE", StringComparison.OrdinalIgnoreCase))
                chart.Title = line.Substring(6).Trim();
            else if (line.StartsWith("#ARTIST", StringComparison.OrdinalIgnoreCase))
                chart.Artist = line.Substring(7).Trim();
            else if (line.StartsWith("#GENRE", StringComparison.OrdinalIgnoreCase))
                chart.Genre = line.Substring(6).Trim();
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
        if (bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF)
        {
            return Encoding.UTF8.GetString(bytes, 3, bytes.Length - 3);
        }

        var strictUtf8 = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);
        try
        {
            return strictUtf8.GetString(bytes);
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

    // Tolerant: a malformed, non-finite, or non-positive #BPM/#STOP value is ignored instead of
    // aborting the whole song (BPM <= 0 or Infinity/NaN would corrupt timestamps).
    private static bool TryParsePositive(string s, out double value) =>
        double.TryParse(s.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out value) &&
        !double.IsNaN(value) &&
        !double.IsInfinity(value) &&
        value > 0;
}
