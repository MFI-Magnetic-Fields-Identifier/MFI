using System.Collections;
using System.Collections.Generic;
using System.Net;
using System.Net.Sockets;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UIElements;
using UnityEngine.XR.ARFoundation;
using UnityEngine.XR.ARSubsystems;
#if UNITY_EDITOR
using UnityEngine.XR.Simulation;
#endif
using WegMotor.Domain;

namespace WegMotor.Tests
{
    public sealed class LabWorkflowTests
    {
        [UnityTest]
        public IEnumerator MainSceneLoadsCatalogueGeometryControlsAndSimulatedTelemetry()
        {
            yield return SceneManager.LoadSceneAsync("Laboratorio");
            yield return null;
            var app = Object.FindAnyObjectByType<MotorArApp>();
            Assert.That(app, Is.Not.Null);
            Assert.That(app.Profile.id, Is.EqualTo("demo-3f"));
            Assert.That(app.Motor.Parts.Count, Is.GreaterThan(8));
            Assert.That(app.History.Latest.Get("rpm").Origin, Is.EqualTo(DataOrigin.Simulated));
            Assert.That(app.History.Latest.Get("hours").Origin, Is.EqualTo(DataOrigin.Unavailable));
            var doc = Object.FindAnyObjectByType<UIDocument>().rootVisualElement;
            Assert.That(doc.Q(className: "stage"), Is.Not.Null);
            Assert.That(doc.Query<Button>().ToList().Exists(b => b.text == "Pausar"), Is.True);

            Assert.That(app.SelectMotor("demo-1f"), Is.True);
            yield return null;
            Assert.That(app.Settings.Kind, Is.EqualTo(MotorKind.SinglePhase));
            Assert.That(app.Frame.AuxiliaryActive, Is.True);
            Assert.That(doc.Query<Toggle>().ToList().Exists(t => t.text == "Capacitor no modelo"), Is.True);
            Assert.That(app.Motor.Parts.Count, Is.GreaterThan(10));
            app.Clock.Running = false;
            double t0 = app.Clock.Seconds;
            yield return null;
            Assert.That(app.Clock.Seconds, Is.EqualTo(t0));
            app.Clock.Advance(0.001, app.Settings);
            app.Clock.Running = true;
            yield return null;
            Assert.That(app.Clock.Seconds, Is.GreaterThanOrEqualTo(t0 + 0.001));
            app.Motor.Cut = MotorCut.Radial;
            app.ViewCut();
            app.SetTransparency(true);
            app.Settings.Poles = 8;
            app.Settings.Frequency = 50;
            Assert.That(app.Synchronous, Is.EqualTo(750));
            app.SetMode(AppMode.Monitoring);
            Assert.That(doc.Query<Label>().ToList().Exists(l => l.text == "Painel de telemetria"), Is.True);
        }

        [UnityTest]
        public IEnumerator ArModeCanBeEnteredAndClosedFromScene()
        {
            yield return SceneManager.LoadSceneAsync("RealidadeAumentada");
            var app = Object.FindAnyObjectByType<MotorArApp>();
            Assert.That(app, Is.Not.Null);
            Assert.That(app.Mode, Is.EqualTo(AppMode.AugmentedReality));
            Assert.That(app.Ar.Active, Is.True);
            Assert.That(app.Motor.Root.activeSelf, Is.False);
            app.Ar.Adjustment.Scale = 1.2f;
            app.Ar.ApplyCalibration();
            app.SetMode(AppMode.Laboratory);
            yield return null;
            Assert.That(app.Ar.Active, Is.False);
            Assert.That(app.Motor.Root.activeSelf, Is.True);
            Assert.That(app.Motor.Root.transform.localScale, Is.EqualTo(Vector3.one));
        }

#if UNITY_EDITOR
        [UnityTest]
        public IEnumerator XrSimulationCanAnchorOnAPlaneAndApplyCalibration()
        {
            yield return SceneManager.LoadSceneAsync("RealidadeAumentada");
            var app = Object.FindAnyObjectByType<MotorArApp>();
            app.Ar.UseMarkers = false;
            float deadline = Time.realtimeSinceStartup + 12;
            while ((!app.Ar.Camera || ARSession.state != ARSessionState.SessionTracking) &&
                   Time.realtimeSinceStartup < deadline) yield return null;

            Assert.That(app.Ar.Camera, Is.Not.Null, app.Ar.Status);
            Assert.That(ARSession.state, Is.EqualTo(ARSessionState.SessionTracking));
            var raycasts = Object.FindAnyObjectByType<ARRaycastManager>();
            var hits = new List<ARRaycastHit>();
            var pose = Object.FindAnyObjectByType<SimulationCameraPoseProvider>();
            Assert.That(pose, Is.Not.Null);
            Vector3 initial = pose.transform.position;
            deadline = Time.realtimeSinceStartup + 8;
            float elapsed = Time.realtimeSinceStartup;

            while (!app.Ar.Located && Time.realtimeSinceStartup < deadline)
            {
                float motion = Time.realtimeSinceStartup - elapsed;
                pose.transform.position = initial + new Vector3(0.38f * Mathf.Sin(motion * 3), 0, 0.27f * Mathf.Sin(motion * 4));
                for (int y = 1; y <= 5 && !app.Ar.Located; y++)
                for (int x = 1; x <= 5 && !app.Ar.Located; x++)
                {
                    var point = new Vector2(Screen.width * x / 6f, Screen.height * y / 6f);
                    if (raycasts.Raycast(point, hits, TrackableType.PlaneWithinPolygon))
                        app.Ar.Touch(point);
                }
                yield return null;
            }
            var planes = Object.FindAnyObjectByType<ARPlaneManager>();
            Assert.That(app.Ar.Located, Is.True, app.Ar.Status + " | planes: " + planes.trackables.count);
            app.Ar.Adjustment.Scale = 1.35f;
            app.Ar.Adjustment.Offset = new Vector3(0.03f, 0.02f, -0.04f);
            app.Ar.ApplyCalibration();
            Assert.That(app.Motor.Root.transform.localScale.x, Is.EqualTo(1.35f).Within(1e-5));
            Assert.That(app.Motor.Root.transform.localPosition, Is.EqualTo(app.Ar.Adjustment.Offset));
            app.Ar.Locked = true;
            Assert.That(app.Motor.Root.activeSelf, Is.True);
            app.SetMode(AppMode.Laboratory);
        }

        [UnityTest]
        public IEnumerator XrSimulationRecognizesAnImageAndSelectsItsMotor()
        {
            yield return SceneManager.LoadSceneAsync("RealidadeAumentada");
            var app = Object.FindAnyObjectByType<MotorArApp>();
            float deadline = Time.realtimeSinceStartup + 10;
            while (!app.Ar.Located && Time.realtimeSinceStartup < deadline) yield return null;
            Assert.That(app.Ar.Located, Is.True, app.Ar.Status);
            Assert.That(app.Profile.id, Is.EqualTo("demo-1f"));
            app.SetMode(AppMode.Laboratory);
        }
#endif

        [UnityTest]
        public IEnumerator MqttReconnectsAfterHandshakeDisconnect()
        {
            var listener = new TcpListener(IPAddress.Loopback, 0);
            listener.Start();
            int port = ((IPEndPoint)listener.LocalEndpoint).Port;
            using var provider = new MqttTelemetryProvider(new System.Uri($"mqtts://localhost:{port}"), "motor/demo", "", "");
            try
            {
                int accepted = 0;
                provider.Poll(new MotorProfile { id = "demo-3f" });
                float deadline = Time.realtimeSinceStartup + 10;
                while (accepted < 2 && Time.realtimeSinceStartup < deadline)
                {
                    if (listener.Pending())
                    {
                        using var connection = listener.AcceptTcpClient();
                        accepted++;
                    }
                    yield return null;
                }
                Assert.That(accepted, Is.EqualTo(2));
                Assert.That(provider.TryRead(out _), Is.False);
            }
            finally { listener.Stop(); }
        }
    }
}
