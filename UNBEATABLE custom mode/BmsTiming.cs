using System;
using System.Collections.Generic;
using System.Globalization;

namespace BmsToUnbeatable;

/// <summary>
/// Converts BMS measure/fraction positions into absolute milliseconds, honoring
/// measure-length changes (channel 02), BPM changes (channels 03/08) and stops (channel 09).
/// Base formula: a full (ratio 1.0) measure lasts 240000/BPM ms - same tick x 240/bpm relationship
/// as plain BMS, just generalized to handle changes that land mid-measure.
/// </summary>
public sealed class BmsTiming
{
    private const double FracEpsilon = 1e-9;
    private const double BpmDedupEpsilon = 1e-6;
    private const double DefaultBpm = 130.0;
    private const double MsPerMeasureAtOneBpm = 240000.0;
    private const double StopUnitsPerMeasure = 192.0;

    // ArrivalTime is the pre-STOP time when the playhead first reaches Fraction.
    // DepartureTime is the post-STOP time after any STOPs at Fraction have elapsed.
    private readonly record struct Breakpoint(double Fraction, double ArrivalTime, double DepartureTime, double BpmAfter);

    private readonly Breakpoint[][] _measureBreakpoints;
    private readonly double[] _measureLengthRatio;
    private readonly double _endTimeMs;
    private readonly double _endBpm;

    public List<(double TimeMs, double Bpm)> BpmTimeline { get; } = new();

    public BmsTiming(BmsChart chart)
    {
        if (chart == null) throw new ArgumentNullException(nameof(chart));

        double currentTime = 0.0;
        double currentBpm = IsFinitePositive(chart.InitialBpm) ? chart.InitialBpm : DefaultBpm;
        BpmTimeline.Add((0.0, currentBpm));

        int lastMeasure = Math.Max(0, chart.MaxMeasure);
        _measureBreakpoints = new Breakpoint[lastMeasure + 1][];
        _measureLengthRatio = new double[lastMeasure + 1];

        var events = new List<TimingEvent>();
        var breakpoints = new List<Breakpoint>();

        for (int measure = 0; measure <= lastMeasure; measure++)
        {
            double lengthRatio = 1.0;
            events.Clear();
            if (chart.Measures.TryGetValue(measure, out var chans))
            {
                lengthRatio = GetMeasureLengthRatio(chans);
                CollectEvents(chart, measure, events);
            }
            _measureLengthRatio[measure] = lengthRatio;

            breakpoints.Clear();
            breakpoints.Add(new Breakpoint(0.0, currentTime, currentTime, currentBpm));
            if (events.Count == 0)
                currentTime += lengthRatio * MsPerMeasureAtOneBpm / currentBpm;
            else
                AddBreakpoints(events, lengthRatio, breakpoints, ref currentTime, ref currentBpm);
            _measureBreakpoints[measure] = breakpoints.ToArray();
        }

        _endTimeMs = currentTime;
        _endBpm = currentBpm;
    }

    private readonly record struct TimingEvent(double Frac, EventKind Kind, int Order, double Value);

    /// <summary>Reads one measure's BPM changes (03/08) and stops (09), sorted by position.</summary>
    private static void CollectEvents(BmsChart chart, int measure, List<TimingEvent> events)
    {
        AddChannelEvents(chart, measure, "03", EventKind.Bpm, events,
            static (_, token) => TryParseHexPositive(token, out int bpm) ? bpm : 0.0);
        AddChannelEvents(chart, measure, "08", EventKind.Bpm, events,
            static (c, token) => c.BpmDefs.TryGetValue(token, out var bpm) ? bpm : 0.0);
        AddChannelEvents(chart, measure, "09", EventKind.Stop, events,
            static (c, token) => c.StopDefs.TryGetValue(token, out var stopUnits) ? stopUnits : 0.0);

        // Stable sort: at identical Frac, BPM changes precede STOPs so STOP duration uses the new BPM.
        if (events.Count > 1)
        {
            events.Sort(static (a, b) =>
            {
                int cmp = a.Frac.CompareTo(b.Frac);
                if (cmp != 0) return cmp;
                cmp = a.Kind.CompareTo(b.Kind);
                return cmp != 0 ? cmp : a.Order.CompareTo(b.Order);
            });
        }
    }

    /// <summary>Tokens whose value is missing, zero, negative or not finite are ignored.</summary>
    private static void AddChannelEvents(BmsChart chart, int measure, string channel, EventKind kind,
        List<TimingEvent> events, Func<BmsChart, string, double> readValue)
    {
        if (!chart.HasNonEmptyChannel(measure, channel)) return;
        var tokens = chart.GetChannel(measure, channel);
        for (int i = 0; i < tokens.Count; i++)
        {
            if (BmsChart.IsEmptyToken(tokens[i])) continue;
            double value = readValue(chart, tokens[i]);
            if (IsFinitePositive(value))
                events.Add(new TimingEvent((double)i / tokens.Count, kind, events.Count, value));
        }
    }

    /// <summary>Walks the sorted events of one measure and moves time and BPM to the end of that measure.</summary>
    private void AddBreakpoints(List<TimingEvent> events, double lengthRatio, List<Breakpoint> breakpoints,
        ref double time, ref double bpm)
    {
        double prevFrac = 0.0;
        foreach (var ev in events)
        {
            double arrivalTime = time + (ev.Frac - prevFrac) * lengthRatio * MsPerMeasureAtOneBpm / bpm;
            double departureTime = arrivalTime;
            double bpmAfter = bpm;
            if (ev.Kind == EventKind.Stop)
                departureTime += ev.Value * (MsPerMeasureAtOneBpm / bpm) / StopUnitsPerMeasure;
            else
                bpmAfter = ev.Value;

            var lastBp = breakpoints[breakpoints.Count - 1];
            if (Math.Abs(ev.Frac - lastBp.Fraction) < FracEpsilon)
            {
                // Same fraction (e.g. STOP at frac 0, or BPM + STOP at same frac):
                // preserve the pre-STOP ArrivalTime while accumulating DepartureTime and BpmAfter.
                breakpoints[breakpoints.Count - 1] = new Breakpoint(
                    lastBp.Fraction,
                    lastBp.ArrivalTime,
                    lastBp.DepartureTime + (departureTime - arrivalTime),
                    bpmAfter);
            }
            else
            {
                breakpoints.Add(new Breakpoint(ev.Frac, arrivalTime, departureTime, bpmAfter));
            }

            prevFrac = ev.Frac;
            time = departureTime;
            bpm = bpmAfter;

            if (ev.Kind == EventKind.Bpm)
                RecordBpmPoint(arrivalTime, bpmAfter);
        }
        time += (1.0 - prevFrac) * lengthRatio * MsPerMeasureAtOneBpm / bpm;
    }

    public double GetTime(int measure, double fraction)
    {
        if (measure < 0) return 0.0;
        if (!IsFinite(fraction)) return double.NaN;
        if (measure >= _measureBreakpoints.Length)
        {
            double extraMeasures = (measure - _measureBreakpoints.Length) + fraction;
            return _endTimeMs + extraMeasures * MsPerMeasureAtOneBpm / _endBpm;
        }

        var breakpoints = _measureBreakpoints[measure];
        double lengthRatio = _measureLengthRatio[measure];

        Breakpoint chosen;
        if (breakpoints.Length == 1)
        {
            chosen = breakpoints[0];
        }
        else
        {
            int lo = 0;
            int hi = breakpoints.Length - 1;
            int best = 0;
            double threshold = fraction + FracEpsilon;
            while (lo <= hi)
            {
                int mid = lo + ((hi - lo) >> 1);
                if (breakpoints[mid].Fraction <= threshold)
                {
                    best = mid;
                    lo = mid + 1;
                }
                else
                {
                    hi = mid - 1;
                }
            }
            chosen = breakpoints[best];
        }

        if (Math.Abs(chosen.Fraction - fraction) < FracEpsilon)
            return chosen.ArrivalTime;

        return chosen.DepartureTime + (fraction - chosen.Fraction) * lengthRatio * MsPerMeasureAtOneBpm / chosen.BpmAfter;
    }

    private void RecordBpmPoint(double timeMs, double bpm)
    {
        if (!IsFinite(timeMs) || !IsFinitePositive(bpm))
            return;

        if (BpmTimeline.Count > 0)
        {
            var last = BpmTimeline[BpmTimeline.Count - 1];
            if (Math.Abs(timeMs - last.TimeMs) < BpmDedupEpsilon)
            {
                BpmTimeline[BpmTimeline.Count - 1] = (last.TimeMs, bpm);
                return;
            }
            if (Math.Abs(bpm - last.Bpm) < BpmDedupEpsilon)
                return;
        }
        BpmTimeline.Add((timeMs, bpm));
    }

    private static double GetMeasureLengthRatio(Dictionary<string, string> chans)
    {
        if (chans.TryGetValue("02", out var raw) &&
            double.TryParse(raw.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out var ratio) &&
            IsFinitePositive(ratio))
        {
            return ratio;
        }
        return 1.0;
    }

    private static bool TryParseHexPositive(string token, out int value)
    {
        value = 0;
        if (string.IsNullOrEmpty(token)) return false;
        foreach (char c in token)
        {
            bool isHex = (c >= '0' && c <= '9') || (c >= 'a' && c <= 'f') || (c >= 'A' && c <= 'F');
            if (!isHex) return false;
        }
        return int.TryParse(token, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out value) && value > 0;
    }

    internal static bool IsFinite(double value) =>
        !double.IsNaN(value) && !double.IsInfinity(value);

    internal static bool IsFinitePositive(double value) =>
        IsFinite(value) && value > 0;

    // The [HitObjects] time column is written with "F0": Infinity/NaN would be emitted as text, and anything
    // past int.MaxValue ms does not fit the integer column the game parses.
    internal static bool IsExportableTime(double timeMs) =>
        !double.IsNaN(timeMs) && timeMs >= 0.0 && timeMs <= int.MaxValue;

    private enum EventKind { Bpm, Stop }
}
