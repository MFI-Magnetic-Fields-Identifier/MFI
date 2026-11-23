using System;
using NUnit.Framework;
using UnityEngine;
using WegMotor.Domain;

namespace WegMotor.Tests
{
    public sealed class TelemetryTests
    {
        static readonly DateTimeOffset Now = new DateTimeOffset(2026, 11, 23, 12, 0, 10, TimeSpan.Zero);

        [Test]
        public void JsonKeepsProvenanceAndExplicitlyMarksMissingSignals()
        {
            const string json = "{\"motorId\":\"demo-3f\",\"timestamp\":\"2026-11-23T12:00:10Z\",\"state\":\"running\",\"signals\":[{\"key\":\"rpm\",\"unit\":\"rpm\",\"value\":\"1740\",\"origin\":\"measured\"}]}";
            Assert.That(TelemetryValidation.TryParse(JsonUtility.FromJson<SamplePayload>(json), "demo-3f", Now, out var sample), Is.True);
            Assert.That(sample.Get("rpm").Value, Is.EqualTo(1740));
            Assert.That(sample.Get("rpm").Origin, Is.EqualTo(DataOrigin.Measured));
            Assert.That(sample.Get("temperature").Origin, Is.EqualTo(DataOrigin.Unavailable));
        }

        [TestCase("Hz", "1740", "measured")]
        [TestCase("rpm", "NaN", "measured")]
        [TestCase("rpm", "200000", "measured")]
        [TestCase("rpm", "1740", "unknown")]
        [TestCase("rpm", null, "measured")]
        public void InvalidSignalIsRejected(string unit, string value, string origin)
        {
            var payload = Payload();
            payload.signals[0].unit = unit;
            payload.signals[0].value = value;
            payload.signals[0].origin = origin;
            Assert.That(TelemetryValidation.TryParse(payload, "demo-3f", Now, out _), Is.False);
        }

        [Test]
        public void RejectsFutureDuplicateOrUnzonedPayloads()
        {
            var p = Payload();
            p.timestamp = "2026-11-23T12:05:00Z";
            Assert.That(TelemetryValidation.TryParse(p, "demo-3f", Now, out _), Is.False);
            p.timestamp = "2026-11-23T12:00:08";
            Assert.That(TelemetryValidation.TryParse(p, "demo-3f", Now, out _), Is.False);
            p.timestamp = "2026-11-23T09:00:08-03:00";
            p.signals = new[] { p.signals[0], p.signals[0] };
            Assert.That(TelemetryValidation.TryParse(p, "demo-3f", Now, out _), Is.False);
        }

        [Test]
        public void HistoryRejectsOldSamplesAndMarksDelayedValues()
        {
            var p = Payload();
            p.timestamp = "2026-11-23T12:00:00Z";
            Assert.That(TelemetryValidation.TryParse(p, "demo-3f", Now, out var sample), Is.True);
            Assert.That(sample.IsStale(Now, TimeSpan.FromSeconds(8)), Is.True);
            var history = new TelemetryHistory();
            Assert.That(history.Add(sample), Is.True);
            Assert.That(history.Add(sample), Is.False);
            p.timestamp = "2026-11-23T11:59:59Z";
            Assert.That(TelemetryValidation.TryParse(p, "demo-3f", Now, out var older), Is.True);
            Assert.That(history.Add(older), Is.False);
            Assert.That(history.Samples.Count, Is.EqualTo(1));
        }

        [Test]
        public void CalculatedSlipRetainsEstimatedOrSimulatedProvenance()
        {
            var p = Payload();
            p.signals = new[] { p.signals[0], new SignalPayload { key = "frequency", unit = "Hz", origin = "estimated", value = "60" } };
            Assert.That(TelemetryValidation.TryParse(p, "demo-3f", Now, out var sample), Is.True);
            TelemetryValidation.AddCalculated(sample, new MotorProfile { poles = 4 });
            Assert.That(sample.Get("slip").Origin, Is.EqualTo(DataOrigin.Estimated));
            Assert.That(sample.Get("slip").Value, Is.EqualTo(100.0 / 30).Within(1e-6));
        }

        [Test]
        public void SecureEndpointSchemesAreEnforced()
        {
            Assert.Throws<ArgumentException>(() => new RestTelemetryProvider(new Uri("http://localhost/"), ""));
            Assert.Throws<ArgumentException>(() => new MqttTelemetryProvider(new Uri("mqtt://localhost"), "meter/1", "", ""));
            Assert.Throws<ArgumentException>(() => new MqttTelemetryProvider(new Uri("mqtts://localhost"), "meter/#", "", ""));
        }

        [Test]
        public void OnlyFreshMeasuredSignalsCanConditionTheAnalyticModel()
        {
            var sample = new TelemetrySample("demo-3f", "running", Now, null, DataOrigin.Unavailable);
            var profile = new MotorProfile { id = "demo-3f", poles = 4 };
            var lab = new SimulationSettings { Frequency = 60, CurrentA = 1 };
            sample.Set("current", 8, DataOrigin.Simulated);
            sample.Set("frequency", 38, DataOrigin.Measured);
            Assert.That(TelemetryDrive.TryConfigure(sample, profile, lab, Now, out _), Is.False);
            sample.Set("current", 8, DataOrigin.Measured);
            sample.Set("rpm", 1120, DataOrigin.Measured);
            Assert.That(TelemetryDrive.TryConfigure(sample, profile, lab, Now, out var effective), Is.True);
            Assert.That(effective.CurrentA, Is.EqualTo(8 * Math.Sqrt(2)).Within(1e-8));
            Assert.That(effective.CurrentB, Is.EqualTo(effective.CurrentA));
            Assert.That(effective.ManualRotorRpm, Is.EqualTo(1120));
            Assert.That(lab.Frequency, Is.EqualTo(60));
            Assert.That(TelemetryDrive.TryConfigure(sample, profile, lab, Now.AddSeconds(9), out _), Is.False);
        }

        static SamplePayload Payload() => new SamplePayload
        {
            motorId = "demo-3f", timestamp = "2026-11-23T12:00:08Z",
            signals = new[] { new SignalPayload { key = "rpm", unit = "rpm", value = "1740", origin = "measured" } }
        };
    }
}
