using System;
using System.Collections.Generic;
using System.Globalization;

namespace WegMotor.Domain
{
    public enum DataOrigin { Unavailable, Measured, Calculated, Estimated, Simulated }

    public sealed class Metric
    {
        public readonly string Key, Label, Unit;
        internal readonly double Min, Max;
        Metric(string key, string label, string unit, double min, double max)
        { Key = key; Label = label; Unit = unit; Min = min; Max = max; }

        public static readonly Metric[] All =
        {
            new Metric("voltage", "Tensão", "V", 0, 15000),
            new Metric("current", "Corrente", "A", 0, 20000),
            new Metric("frequency", "Frequência", "Hz", 0, 400),
            new Metric("activePower", "Potência ativa", "kW", -20000, 20000),
            new Metric("apparentPower", "Potência aparente", "kVA", 0, 30000),
            new Metric("powerFactor", "Fator de potência", "1", 0, 1),
            new Metric("rpm", "Rotação", "rpm", -24000, 24000),
            new Metric("torque", "Torque", "N·m", -500000, 500000),
            new Metric("slip", "Escorregamento", "%", -100, 300),
            new Metric("load", "Carga", "%", 0, 200),
            new Metric("temperature", "Temperatura", "°C", -80, 300),
            new Metric("vibration", "Vibração RMS", "mm/s", 0, 150),
            new Metric("hours", "Horas de operação", "h", 0, 1000000)
        };
    }

    public readonly struct Reading
    {
        public readonly double Value;
        public readonly DataOrigin Origin;
        public Reading(double value, DataOrigin origin) { Value = value; Origin = origin; }
    }

    public sealed class TelemetrySample
    {
        readonly Dictionary<string, Reading> readings = new Dictionary<string, Reading>();
        public readonly string MotorId, State;
        public readonly DateTimeOffset Timestamp;
        public readonly string[] Alarms;
        public readonly DataOrigin Origin;
        public TelemetrySample(string motorId, string state, DateTimeOffset timestamp, string[] alarms, DataOrigin origin)
        { MotorId = motorId; State = state; Timestamp = timestamp; Alarms = alarms ?? Array.Empty<string>(); Origin = origin; }
        public void Set(string key, double value, DataOrigin origin) => readings[key] = new Reading(value, origin);
        public Reading Get(string key) => readings.TryGetValue(key, out var reading) ? reading : default;
        public bool IsStale(DateTimeOffset now, TimeSpan maxAge) => now - Timestamp > maxAge;
    }

    [Serializable] public sealed class SamplePayload
    {
        public string motorId, timestamp, state;
        public SignalPayload[] signals;
        public string[] alarms;
    }

    [Serializable] public sealed class SignalPayload
    {
        public string key, unit, origin, value;
    }

    public static class TelemetryValidation
    {
        public static bool TryParse(SamplePayload p, string motorId, DateTimeOffset now, out TelemetrySample sample)
        {
            sample = null;
            if (p == null || p.motorId != motorId || string.IsNullOrWhiteSpace(p.timestamp) ||
                !HasExplicitZone(p.timestamp) ||
                !DateTimeOffset.TryParseExact(p.timestamp, new[] { "yyyy-MM-dd'T'HH:mm:ssK", "yyyy-MM-dd'T'HH:mm:ss.FFFFFFFK" },
                    CultureInfo.InvariantCulture, DateTimeStyles.None, out var timestamp) ||
                timestamp > now.AddMinutes(1) || p.signals == null || p.signals.Length > Metric.All.Length ||
                (p.alarms != null && (p.alarms.Length > 20 || Array.Exists(p.alarms, a =>
                    string.IsNullOrWhiteSpace(a) || a.Length > 140 || Array.Exists(a.ToCharArray(), char.IsControl))))) return false;
            if (p.state != null && p.state != "running" && p.state != "stopped" && p.state != "alarm") return false;

            var verified = new TelemetrySample(motorId, p.state, timestamp, p.alarms, DataOrigin.Unavailable);
            foreach (var signal in p.signals)
            {
                if (signal == null) return false;
                var metric = Array.Find(Metric.All, m => m.Key == signal.key);
                if (metric == null || signal.unit != metric.Unit || verified.Get(signal.key).Origin != DataOrigin.Unavailable ||
                    !double.TryParse(signal.value, NumberStyles.Float, CultureInfo.InvariantCulture, out var value) ||
                    !MotorDataValidator.In(value, metric.Min, metric.Max)) return false;
                var origin = ParseOrigin(signal.origin);
                if (origin == DataOrigin.Unavailable) return false;
                verified.Set(signal.key, value, origin);
            }
            sample = verified;
            return true;
        }

        static bool HasExplicitZone(string value)
        {
            int time = value.IndexOf('T');
            return time >= 0 && (value.EndsWith("Z", StringComparison.Ordinal) ||
                value.IndexOf('+', time) >= 0 || value.IndexOf('-', time) >= 0);
        }

        static DataOrigin ParseOrigin(string origin)
        {
            switch (origin)
            {
                case "measured": return DataOrigin.Measured;
                case "calculated": return DataOrigin.Calculated;
                case "estimated": return DataOrigin.Estimated;
                case "simulated": return DataOrigin.Simulated;
                default: return DataOrigin.Unavailable;
            }
        }

        public static void AddCalculated(TelemetrySample sample, MotorProfile motor)
        {
            var f = sample.Get("frequency");
            var n = sample.Get("rpm");
            if (sample.Get("slip").Origin == DataOrigin.Unavailable &&
                f.Origin != DataOrigin.Unavailable && n.Origin != DataOrigin.Unavailable)
            {
                // Frequency is unsigned. The payload lacks phase sequence, so use same-direction speed magnitude.
                var slip = InductionMath.Slip(InductionMath.SynchronousRpm(f.Value, motor.poles), Math.Abs(n.Value));
                if (slip.HasValue && MotorDataValidator.In(slip.Value * 100, -100, 300))
                    sample.Set("slip", slip.Value * 100, DerivedOrigin(f, n));
            }
        }

        static DataOrigin DerivedOrigin(Reading a, Reading b)
        {
            if (a.Origin == DataOrigin.Simulated || b.Origin == DataOrigin.Simulated) return DataOrigin.Simulated;
            return a.Origin == DataOrigin.Estimated || b.Origin == DataOrigin.Estimated
                ? DataOrigin.Estimated : DataOrigin.Calculated;
        }
    }
}
