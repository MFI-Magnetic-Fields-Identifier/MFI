using System;
using NUnit.Framework;
using WegMotor.Domain;

namespace WegMotor.Tests
{
    public sealed class ElectromagneticTests
    {
        readonly AnalyticField simulation = new AnalyticField();

        [TestCase(60, 2, 3600)]
        [TestCase(60, 4, 1800)]
        [TestCase(50, 4, 1500)]
        [TestCase(400, 24, 2000)]
        [TestCase(60, 3, 0)]
        [TestCase(0, 4, 0)]
        public void SynchronousSpeed(double hz, int poles, double expected) =>
            Assert.That(InductionMath.SynchronousRpm(hz, poles), Is.EqualTo(expected).Within(1e-9));

        [Test]
        public void SlipDistinguishesStandstillMotorAndGenerator()
        {
            Assert.That(InductionMath.Slip(1800, 1740), Is.EqualTo(1.0 / 30).Within(1e-9));
            Assert.That(InductionMath.Slip(1800, 0), Is.EqualTo(1));
            Assert.That(InductionMath.Slip(1800, 1860), Is.EqualTo(-1.0 / 30).Within(1e-9));
            Assert.That(InductionMath.Slip(0, 0), Is.Null);
            Assert.That(InductionMath.Slip(1800, double.NaN), Is.Null);
        }

        [TestCase(false)]
        [TestCase(true)]
        public void ThreePhaseCurrentsAndReversal(bool reverse)
        {
            var s = new SimulationSettings { Reverse = reverse, Frequency = 60, CurrentA = 4, CurrentB = 4, CurrentC = 4, Poles = 2 };
            var c = new SimulationClock();
            c.Advance(1.0 / 720, s);
            double theta = Math.PI / 6, shift = Math.PI * 2 / 3 * (reverse ? -1 : 1);
            var f = simulation.Evaluate(s, c);
            Equal(f.CurrentA, 4 * Math.Sin(theta));
            Equal(f.CurrentB, 4 * Math.Sin(theta - shift));
            Equal(f.CurrentC, 4 * Math.Sin(theta + shift));
            Equal(f.CurrentA + f.CurrentB + f.CurrentC, 0);
            var vector = f.Sample(FieldLayer.Resultant, 0, 0);
            Equal(vector.Magnitude, 6);
            Equal(vector.Y, (reverse ? 1 : -1) * 6 * Math.Cos(theta));
            var next = FrameAt(s, 1.0 / 360).Sample(FieldLayer.Resultant, 0, 0);
            double determinant = vector.X * next.Y - vector.Y * next.X;
            Assert.That(determinant, reverse ? Is.Negative : Is.Positive);
        }

        [TestCase(2)]
        [TestCase(4)]
        [TestCase(8)]
        [TestCase(24)]
        public void LocalFieldConservesFluxAndSuperposes(int poles)
        {
            var f = FrameAt(new SimulationSettings { Poles = poles, CurrentB = 0.45 }, 0.004);
            const double x = 0.41, y = -0.37, d = 0.00001;
            FieldVector Read(double a, double b) => f.Sample(FieldLayer.Resultant, a, b);
            var v = Read(x, y);
            var aField = f.Sample(FieldLayer.A, x, y);
            var bField = f.Sample(FieldLayer.B, x, y);
            var cField = f.Sample(FieldLayer.C, x, y);
            Equal(v.X, aField.X + bField.X + cField.X);
            Equal(v.Y, aField.Y + bField.Y + cField.Y);
            double divergence = (Read(x + d, y).X - Read(x - d, y).X + Read(x, y + d).Y - Read(x, y - d).Y) / (2 * d);
            Assert.That(divergence, Is.EqualTo(0).Within(1e-5));
            var edge = Read(0.6, 0.8);
            Equal(edge.X * 0.6 + edge.Y * 0.8, 0);
        }

        [TestCase(0, false)]
        [TestCase(35, true)]
        [TestCase(90, true)]
        [TestCase(-90, true)]
        public void SinglePhaseWavesReconstructTheResult(double lag, bool connected)
        {
            var s = new SimulationSettings { Poles = 2, Kind = MotorKind.SinglePhase,
                Auxiliary = connected ? AuxiliaryCircuit.Permanent : AuxiliaryCircuit.Off, AuxiliaryLag = lag };
            var f = FrameAt(s, 0.003);
            var plus = f.Sample(FieldLayer.Forward, 0, 0);
            var minus = f.Sample(FieldLayer.Reverse, 0, 0);
            var total = f.Sample(FieldLayer.Resultant, 0, 0);
            Equal(total.X, plus.X + minus.X);
            Equal(total.Y, plus.Y + minus.Y);
            if (!connected) { Equal(plus.Magnitude, 0.5); Equal(minus.Magnitude, 0.5); Equal(total.Y, 0); }
            if (lag == 90) Equal(minus.Magnitude, 0);
            if (lag == -90) Equal(plus.Magnitude, 0);
        }

        [Test]
        public void StartCircuitAndCoastFollowSeparateClockState()
        {
            var s = new SimulationSettings { Kind = MotorKind.SinglePhase, Auxiliary = AuxiliaryCircuit.StartOnly };
            var c = new SimulationClock();
            c.Reset(s);
            Assert.That(c.RotorRpm, Is.Zero);
            Assert.That(simulation.Evaluate(s, c).AuxiliaryActive, Is.True);
            c.Advance(0.4, s);
            Assert.That(simulation.Evaluate(s, c).AuxiliaryActive, Is.False);
            double before = c.RotorRpm;
            s.Energized = false;
            c.Advance(0.1, s);
            Assert.That(c.RotorRpm, Is.GreaterThan(0).And.LessThan(before));
            Equal(simulation.Evaluate(s, c).Sample(FieldLayer.Resultant, 0.3, 0.2).Magnitude, 0);
        }

        [Test]
        public void TimeIsReproducibleAndFrequencyChangesPreservePhase()
        {
            var s = new SimulationSettings();
            var c = new SimulationClock();
            c.Reset(s);
            c.Advance(0.001, s);
            double before = c.ElectricalAngle;
            s.Frequency = 30;
            Assert.That(c.ElectricalAngle, Is.EqualTo(before));
            c.Advance(0.001, s);
            Equal(c.ElectricalAngle - before, 2 * Math.PI * 30 * 0.001);
            c.Running = false;
            c.Tick(0.1, s);
            Equal(c.Seconds, 0.002);
            c.Reset(s);
            c.Advance(0.002, s);
            var expected = FrameAt(s, 0.002);
            Equal(simulation.Evaluate(s, c).CurrentA, expected.CurrentA);
        }

        [Test]
        public void ExtremeAndNonFiniteInputsAreBounded()
        {
            var s = new SimulationSettings { Frequency = 400, Poles = 24, CurrentA = 20000, CurrentB = double.NaN,
                CurrentC = double.PositiveInfinity, FieldGain = 10 };
            var c = new SimulationClock();
            c.Advance(double.MaxValue, s);
            var field = simulation.Evaluate(s, c);
            Assert.That(double.IsFinite(field.Sample(FieldLayer.Resultant, 0.9999, 0).Magnitude), Is.True);
            Equal(field.CurrentB, 0);
            Equal(field.CurrentC, 0);
            Equal(InductionMath.SynchronousRpm(double.PositiveInfinity, 4), 0);
        }

        IFieldFrame FrameAt(SimulationSettings settings, double time)
        {
            var c = new SimulationClock();
            c.Reset(settings);
            c.Advance(time, settings);
            return simulation.Evaluate(settings, c);
        }

        static void Equal(double value, double expected) => Assert.That(value, Is.EqualTo(expected).Within(1e-8));
    }
}
