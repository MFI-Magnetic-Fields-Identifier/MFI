using System;

namespace WegMotor.Domain
{
    public static class TelemetryDrive
    {
        public static bool TryConfigure(TelemetrySample sample, MotorProfile profile, SimulationSettings laboratory,
            DateTimeOffset now, out SimulationSettings settings)
        {
            settings = null;
            if (sample == null || sample.MotorId != profile.id || sample.IsStale(now, TimeSpan.FromSeconds(8))) return false;
            var frequency = sample.Get("frequency");
            var current = sample.Get("current");
            if (frequency.Origin != DataOrigin.Measured || current.Origin != DataOrigin.Measured) return false;
            var rpm = sample.Get("rpm");
            double peak = Math.Min(20000, current.Value * Math.Sqrt(2));
            settings = new SimulationSettings
            {
                Kind = profile.kind, Auxiliary = profile.auxiliary, Capacitor = laboratory.Capacitor,
                AuxiliaryLag = laboratory.AuxiliaryLag, Poles = profile.poles, Frequency = frequency.Value,
                CurrentA = peak, CurrentB = profile.kind == MotorKind.ThreePhase ? peak : peak * profile.auxiliaryRatio,
                CurrentC = profile.kind == MotorKind.ThreePhase ? peak : 0,
                FieldGain = laboratory.FieldGain, Energized = frequency.Value > 0 && current.Value > 0,
                SlipFraction = laboratory.SlipFraction, Load = laboratory.Load, Reverse = laboratory.Reverse,
                ManualRotor = rpm.Origin == DataOrigin.Measured,
                ManualRotorRpm = rpm.Value
            };
            return true;
        }
    }
}
