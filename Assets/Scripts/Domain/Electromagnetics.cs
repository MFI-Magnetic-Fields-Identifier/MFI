using System;

namespace WegMotor.Domain
{
    public enum FieldLayer { Resultant, A, B, C, Forward, Reverse }

    public readonly struct FieldVector
    {
        public readonly double X, Y;
        public FieldVector(double x, double y) { X = x; Y = y; }
        public double Magnitude => Math.Sqrt(X * X + Y * Y);
    }

    public static class InductionMath
    {
        public const double Tau = 2 * Math.PI;
        public const double PhaseStep = Tau / 3;
        public static double SynchronousRpm(double hz, int poles) =>
            hz >= 0 && hz <= 400 && poles >= 2 && poles <= 24 && poles % 2 == 0 ? 120 * hz / poles : 0;
        public static double? Slip(double synchronousRpm, double rotorRpm) =>
            synchronousRpm > 0 && !double.IsInfinity(synchronousRpm) &&
            !double.IsNaN(rotorRpm) && !double.IsInfinity(rotorRpm)
                ? (synchronousRpm - rotorRpm) / synchronousRpm : (double?)null;
        public static double Wrap(double angle) => Math.IEEERemainder(angle, Tau);
    }

    public sealed class SimulationSettings
    {
        public MotorKind Kind;
        public AuxiliaryCircuit Auxiliary = AuxiliaryCircuit.Permanent;
        public int Poles = 4;
        public double Frequency = 60, CurrentA = 1, CurrentB = 1, CurrentC = 1;
        public double FieldGain = 1, AuxiliaryLag = 90, SlipFraction = 0.035, Load = 0.5;
        public double ManualRotorRpm = 1725;
        public bool Reverse, ManualRotor, Capacitor = true, Energized = true;
    }

    public sealed class SimulationClock
    {
        public double Seconds { get; private set; }
        public double ElectricalAngle { get; private set; }
        public double RotorAngle { get; private set; }
        public double RotorRpm { get; private set; }
        public bool Running { get; set; } = true;
        public double Playback { get; set; } = 0.02;

        public void Reset(SimulationSettings settings)
        {
            Seconds = ElectricalAngle = RotorAngle = 0;
            RotorRpm = settings.Energized && settings.Auxiliary != AuxiliaryCircuit.StartOnly
                ? TargetRpm(settings) : 0;
        }

        public void Tick(double wallSeconds, SimulationSettings settings)
        {
            if (Running) Advance(wallSeconds * Playback, settings);
        }

        public void Advance(double seconds, SimulationSettings settings)
        {
            if (!(seconds > 0) || double.IsInfinity(seconds)) return;
            seconds = Math.Min(seconds, 1);
            double hz = MotorDataValidator.In(settings.Frequency, 0, 400) ? settings.Frequency : 0;
            Seconds += seconds;
            ElectricalAngle = InductionMath.Wrap(ElectricalAngle + InductionMath.Tau * hz * seconds);
            double target = settings.Energized ? TargetRpm(settings) : 0;
            double timeConstant = settings.Energized ? 0.12 : 0.75;
            double decay = Math.Exp(-seconds / timeConstant);
            double revolutions = (target * seconds + (RotorRpm - target) * timeConstant * (1 - decay)) / 60;
            RotorRpm = target + (RotorRpm - target) * decay;
            RotorAngle = InductionMath.Wrap(RotorAngle + InductionMath.Tau * revolutions);
        }

        public static double TargetRpm(SimulationSettings s)
        {
            if (s.ManualRotor)
                return MotorDataValidator.In(s.ManualRotorRpm, -24000, 24000) ? s.ManualRotorRpm : 0;
            double slip = MotorDataValidator.In(s.SlipFraction, -1, 1) ? s.SlipFraction : 0;
            double load = MotorDataValidator.In(s.Load, 0, 1) ? s.Load : 0.5;
            return (s.Kind == MotorKind.ThreePhase && s.Reverse ? -1 : 1)
                   * InductionMath.SynchronousRpm(s.Frequency, s.Poles)
                   * (1 - slip * (0.5 + load));
        }
    }

    // Implementations may populate samples from an external solver instead of an analytic expression.
    public interface IElectromagneticSimulation
    {
        IFieldFrame Evaluate(SimulationSettings settings, SimulationClock clock);
    }

    public interface IFieldFrame
    {
        FieldVector Sample(FieldLayer layer, double x, double y);
        double CurrentA { get; }
        double CurrentB { get; }
        double CurrentC { get; }
        bool AuxiliaryActive { get; }
    }

    public sealed class AnalyticField : IElectromagneticSimulation
    {
        public IFieldFrame Evaluate(SimulationSettings s, SimulationClock clock) =>
            EvaluateAt(s, clock.ElectricalAngle, clock.RotorRpm);

        public static HarmonicFrame EvaluateAt(SimulationSettings s, double phase, double rotorRpm)
        {
            int pairs = InductionMath.SynchronousRpm(1, s.Poles) > 0 ? s.Poles / 2 : 1;
            if (!s.Energized || !MotorDataValidator.In(s.Frequency, 0.000001, 400))
                return new HarmonicFrame(pairs, 0, 0, 0, s.Kind, 0, false, default, default);

            double a = Current(s.CurrentA) * Math.Sin(phase);
            double gain = MotorDataValidator.In(s.FieldGain, 0, 10) ? s.FieldGain : 0;
            if (s.Kind == MotorKind.ThreePhase)
            {
                double step = s.Reverse ? -InductionMath.PhaseStep : InductionMath.PhaseStep;
                return new HarmonicFrame(pairs, a, Current(s.CurrentB) * Math.Sin(phase - step),
                    Current(s.CurrentC) * Math.Sin(phase + step), s.Kind, gain, false, default, default);
            }

            bool auxiliary = s.Auxiliary == AuxiliaryCircuit.Permanent ||
                (s.Auxiliary == AuxiliaryCircuit.StartOnly &&
                 Math.Abs(rotorRpm) < 0.75 * InductionMath.SynchronousRpm(s.Frequency, s.Poles));
            double lag = s.Capacitor && MotorDataValidator.In(s.AuxiliaryLag, -180, 180)
                ? s.AuxiliaryLag * Math.PI / 180 : 0;
            double mainAmplitude = Current(s.CurrentA);
            double auxAmplitude = auxiliary ? Current(s.CurrentB) : 0;
            double b = auxAmplitude * Math.Sin(phase - lag);
            double real = auxAmplitude * Math.Cos(lag) * 0.5;
            double plus = -(mainAmplitude + auxAmplitude * Math.Sin(lag)) * 0.5;
            double minus = (mainAmplitude - auxAmplitude * Math.Sin(lag)) * 0.5;
            double sin = Math.Sin(phase), cos = Math.Cos(phase);
            var forward = new FieldVector(real * cos - plus * sin, real * sin + plus * cos);
            var reverse = new FieldVector(-real * cos + minus * sin, real * sin + minus * cos);
            return new HarmonicFrame(pairs, a, b, 0, s.Kind, gain, auxiliary, forward, reverse);
        }

        static double Current(double value) => MotorDataValidator.In(value, 0, 20000) ? value : 0;
    }

    public readonly struct HarmonicFrame : IFieldFrame
    {
        readonly int pairs;
        readonly double gain;
        readonly MotorKind kind;
        readonly FieldVector forward, reverse;
        public double CurrentA { get; }
        public double CurrentB { get; }
        public double CurrentC { get; }
        public bool AuxiliaryActive { get; }

        public HarmonicFrame(int pairs, double a, double b, double c, MotorKind kind, double gain,
            bool auxiliary, FieldVector forward, FieldVector reverse)
        {
            this.pairs = pairs;
            this.kind = kind;
            this.gain = gain;
            this.forward = forward;
            this.reverse = reverse;
            CurrentA = a; CurrentB = b; CurrentC = c; AuxiliaryActive = auxiliary;
        }

        public FieldVector Sample(FieldLayer layer, double x, double y)
        {
            double r = Math.Sqrt(x * x + y * y);
            if (!(r <= 1) || gain == 0) return default;
            var coeff = Coefficients(layer);
            if (r < 1e-10)
                return pairs == 1 ? new FieldVector(gain * coeff.X, gain * coeff.Y) : default;

            double angle = Math.Atan2(y, x);
            double sin = Math.Sin(pairs * angle), cos = Math.Cos(pairs * angle);
            double radialPower = Math.Pow(r, pairs - 1);
            double radial = radialPower * (1 - r * r) * (coeff.X * cos + coeff.Y * sin);
            double tangential = -radialPower * (1 - (1 + 2.0 / pairs) * r * r) *
                (coeff.X * sin - coeff.Y * cos);
            return new FieldVector(gain * (radial * x - tangential * y) / r,
                                   gain * (radial * y + tangential * x) / r);
        }

        FieldVector Coefficients(FieldLayer layer)
        {
            var a = new FieldVector(CurrentA, 0);
            var b = kind == MotorKind.SinglePhase ? new FieldVector(0, CurrentB) :
                new FieldVector(-0.5 * CurrentB, 0.866025403784439 * CurrentB);
            var c = new FieldVector(-0.5 * CurrentC, -0.866025403784439 * CurrentC);
            switch (layer)
            {
                case FieldLayer.A: return a;
                case FieldLayer.B: return b;
                case FieldLayer.C: return c;
                case FieldLayer.Forward: return forward;
                case FieldLayer.Reverse: return reverse;
                default: return new FieldVector(a.X + b.X + c.X, a.Y + b.Y + c.Y);
            }
        }
    }
}
