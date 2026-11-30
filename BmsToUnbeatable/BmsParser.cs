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

    static BmsParser()
    {
        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
    }

    public static BmsChart Parse(string path)
    {
        string text = DecodeBmsBytes(File.ReadAllBytes(path));
        return ParseContent(text);
    }

    public static BmsChart ParseContent(string content)
    {
        var chart = new BmsChart();
        int maxBpmIdLength = 2;
        int maxStopIdLength = 2;

        using var reader = new StringReader(content);
        string? rawLine;
        while ((rawLine = reader.ReadLine()) != null)
        {
            var line = rawLine.Trim();
            if (line.Length == 0 || line[0] != '#') continue;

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

        chart.BpmCellWidth = maxBpmIdLength;
        chart.StopCellWidth = maxStopIdLength;
        return chart;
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

    private static bool TryParsePositive(string s, out double value) =>
        double.TryParse(s.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out value) &&
        double.IsFinite(value) &&
        value > 0;
}
