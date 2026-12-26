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
        double currentTime = 0.0;
        double currentBpm = IsFinitePositive(chart.InitialBpm) ? chart.InitialBpm : 130.0;
        BpmTimeline.Add((0.0, currentBpm));

        int lastMeasure = Math.Max(0, chart.MaxMeasure);
        _measureBreakpoints = new Breakpoint[lastMeasure + 1][];
        _measureLengthRatio = new double[lastMeasure + 1];

        var events = new List<(double Frac, EventKind Kind, int Order, double Value)>();
        var breakpoints = new List<Breakpoint>();

        for (int measure = 0; measure <= lastMeasure; measure++)
        {
            if (!chart.Measures.TryGetValue(measure, out var chans))
            {
                _measureLengthRatio[measure] = 1.0;
                _measureBreakpoints[measure] = new[] { new Breakpoint(0.0, currentTime, currentTime, currentBpm) };
                currentTime += 240000.0 / currentBpm;
                continue;
            }

            double lengthRatio = GetMeasureLengthRatio(chans);
            _measureLengthRatio[measure] = lengthRatio;

            events.Clear();
            int order = 0;

            if (chart.HasNonEmptyChannel(measure, "03"))
            {
                var bpmHex = chart.GetChannel(measure, "03");
                for (int i = 0; i < bpmHex.Count; i++)
                {
                    if (BmsChart.IsEmptyToken(bpmHex[i])) continue;
                    if (TryParseHexPositive(bpmHex[i], out int bpm))
                        events.Add(((double)i / bpmHex.Count, EventKind.Bpm, order++, bpm));
                }
            }

            if (chart.HasNonEmptyChannel(measure, "08"))
            {
                var bpmRef = chart.GetChannel(measure, "08");
                for (int i = 0; i < bpmRef.Count; i++)
                {
                    string id = bpmRef[i];
                    if (BmsChart.IsEmptyToken(id)) continue;
                    if (chart.BpmDefs.TryGetValue(id, out var bpm) && IsFinitePositive(bpm))
                        events.Add(((double)i / bpmRef.Count, EventKind.Bpm, order++, bpm));
                }
            }

            if (chart.HasNonEmptyChannel(measure, "09"))
            {
                var stopRef = chart.GetChannel(measure, "09");
                for (int i = 0; i < stopRef.Count; i++)
                {
                    string id = stopRef[i];
                    if (BmsChart.IsEmptyToken(id)) continue;
                    if (chart.StopDefs.TryGetValue(id, out var stopUnits) && IsFinitePositive(stopUnits))
                        events.Add(((double)i / stopRef.Count, EventKind.Stop, order++, stopUnits));
                }
            }

            if (events.Count == 0)
            {
                _measureBreakpoints[measure] = new[] { new Breakpoint(0.0, currentTime, currentTime, currentBpm) };
                currentTime += lengthRatio * 240000.0 / currentBpm;
                continue;
            }

            // Stable sort: at identical Frac, BPM changes precede STOPs so STOP duration uses the new BPM.
            events.Sort((a, b) =>
            {
                int cmp = a.Frac.CompareTo(b.Frac);
                if (cmp != 0) return cmp;
                cmp = a.Kind.CompareTo(b.Kind);
                if (cmp != 0) return cmp;
                return a.Order.CompareTo(b.Order);
            });

            breakpoints.Clear();
            breakpoints.Add(new Breakpoint(0.0, currentTime, currentTime, currentBpm));
            double prevFrac = 0.0, prevTime = currentTime, prevBpm = currentBpm;

            foreach (var ev in events)
            {
                double segDur = (ev.Frac - prevFrac) * lengthRatio * 240000.0 / prevBpm;
                double arrivalTime = prevTime + segDur;
                double departureTime = arrivalTime;
                double bpmAfter = prevBpm;

                if (ev.Kind == EventKind.Stop)
                {
                    double stopMs = ev.Value * (240000.0 / prevBpm) / 192.0;
                    departureTime += stopMs;
                }
                else
                {
                    bpmAfter = ev.Value;
                }

                var lastBp = breakpoints[breakpoints.Count - 1];
                if (Math.Abs(ev.Frac - lastBp.Fraction) < FracEpsilon)
                {
                    // Same fraction (e.g. STOP at frac 0, or BPM + STOP at same frac):
                    // preserve the pre-STOP ArrivalTime while accumulating DepartureTime and BpmAfter.
                    breakpoints[breakpoints.Count - 1] = new Breakpoint(
                        lastBp.Fraction,
                        lastBp.ArrivalTime,
                        ev.Kind == EventKind.Stop ? lastBp.DepartureTime + (departureTime - arrivalTime) : lastBp.DepartureTime,
                        bpmAfter);
                }
                else
                {
                    breakpoints.Add(new Breakpoint(ev.Frac, arrivalTime, departureTime, bpmAfter));
                }

                prevFrac = ev.Frac;
                prevTime = departureTime;
                prevBpm = bpmAfter;

                if (ev.Kind == EventKind.Bpm)
                    RecordBpmPoint(arrivalTime, bpmAfter);
            }

            double endDur = (1.0 - prevFrac) * lengthRatio * 240000.0 / prevBpm;
            currentTime = prevTime + endDur;
            currentBpm = prevBpm;

            _measureBreakpoints[measure] = breakpoints.ToArray();
        }

        _endTimeMs = currentTime;
        _endBpm = currentBpm;
    }

    public double GetTime(int measure, double fraction)
    {
        if (measure < 0) return 0.0;
        if (double.IsNaN(fraction) || double.IsInfinity(fraction)) return double.NaN;
        if (measure >= _measureBreakpoints.Length)
        {
            double extraMeasures = (measure - _measureBreakpoints.Length) + fraction;
            return _endTimeMs + extraMeasures * 240000.0 / _endBpm;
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

        return chosen.DepartureTime + (fraction - chosen.Fraction) * lengthRatio * 240000.0 / chosen.BpmAfter;
    }

    private void RecordBpmPoint(double timeMs, double bpm)
    {
        if (double.IsNaN(timeMs) || double.IsInfinity(timeMs) || !IsFinitePositive(bpm))
            return;

        if (BpmTimeline.Count > 0)
        {
            var last = BpmTimeline[BpmTimeline.Count - 1];
            if (Math.Abs(timeMs - last.TimeMs) < 1e-6)
            {
                BpmTimeline[BpmTimeline.Count - 1] = (last.TimeMs, bpm);
                return;
            }
            if (Math.Abs(bpm - last.Bpm) < 1e-6)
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

    private static bool IsFinitePositive(double value) =>
        !double.IsNaN(value) && !double.IsInfinity(value) && value > 0;

    private enum EventKind { Bpm, Stop }
}
