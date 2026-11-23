using System;
using UnityEngine;
using WegMotor.Domain;

namespace WegMotor
{
    public enum AppMode { Laboratory, AugmentedReality, Monitoring }

    public sealed class MotorArApp : MonoBehaviour
    {
        [SerializeField] bool startInAr;
        readonly IElectromagneticSimulation simulation = new AnalyticField();
        readonly SimulationClock clock = new SimulationClock();
        readonly TelemetryHistory history = new TelemetryHistory();
        IMotorTelemetryProvider provider;
        LabInterface ui;
        LabCamera view;
        float nextField, nextUi, nextPoll;
        bool dirty = true;
        SimulationSettings effectiveSettings;
        TelemetrySample lastDriveSample;
        public bool EnableTelemetryDrive { get; set; }
        public bool DrivenByTelemetry => effectiveSettings != null && effectiveSettings != Settings;
        int scenario = -1;
        public MotorCatalog Catalog { get; private set; }
        public MotorProfile Profile { get; private set; }
        public MotorAssembly Motor { get; private set; }
        public FieldDisplay Field { get; private set; }
        public SimulationSettings Settings { get; private set; }
        public SimulationClock Clock => clock;
        public TelemetryHistory History => history;
        public ArExperience Ar { get; private set; }
        public AppMode Mode { get; private set; }
        public string Status { get; private set; }
        public string TelemetryStatus => provider?.Status ?? "";
        public int Scenario => scenario;
        public IFieldFrame Frame { get; private set; }
        public bool Transparent { get; private set; }
        public bool UsingDemo => provider is MockTelemetryProvider;

        void Awake()
        {
            Application.targetFrameRate = 30;
            Ar = gameObject.AddComponent<ArExperience>();
            Ar.Fallback += message => { SetMode(AppMode.Laboratory); Status = message; };
            Ar.MarkerFound += name =>
            {
                var profile = Catalog.Resolve(name);
                if (profile == null) return false;
                if (profile != Profile) SelectMotor(profile.id);
                return true;
            };
            Catalog = ScriptableObject.CreateInstance<MotorCatalog>();
            Catalog.Load();
            Catalog.RestoreImportedProfiles();
            view = new LabCamera(transform);
            SelectMotor("demo-3f");
            ui = new LabInterface(this);
            if (startInAr) SetMode(AppMode.AugmentedReality);
        }

        public void SetMode(AppMode mode)
        {
            if (mode == Mode) return;
            Status = null;
            if (Mode == AppMode.AugmentedReality) Ar.Leave();
            Mode = mode;
            view.SetVisible(mode != AppMode.AugmentedReality);
            if (mode == AppMode.AugmentedReality)
            {
                Motor.Root.SetActive(false);
                Ar.Enter();
            }
            else
            {
                var root = Motor.Root.transform;
                root.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
                root.localScale = Vector3.one;
                Motor.Root.SetActive(true);
            }
            ui?.ShowMode();
        }

        public bool SelectMotor(string id)
        {
            var profile = Catalog.Find(id);
            if (profile == null) return false;
            scenario = -1;
            bool demo = UsingDemo || provider == null;
            Profile = profile;
            var previousField = Field;
            var previousMotor = Motor;
            Motor = new MotorAssembly(profile);
            Field = new FieldDisplay(Motor.Body);
            if (previousField != null)
            {
                Field.Quality = previousField.Quality;
                Array.Copy(previousField.Colors, Field.Colors, Field.Colors.Length);
                previousField.Dispose();
                previousMotor.Root.SetActive(false);
                previousMotor.Dispose();
            }
            Transparent = false;
            Ar.SetMotor(Motor.Root, id);
            view.FrameMotor(Motor, profile);
            Settings = CreateSettings(profile);
            clock.Reset(Settings);
            effectiveSettings = Settings;
            if (demo) UseProvider(new MockTelemetryProvider(Settings, clock));
            else { history.Clear(); nextPoll = 0; }
            dirty = true;
            ui?.RefreshControls();
            return true;
        }

        public static SimulationSettings CreateSettings(MotorProfile p)
        {
            double peak = Math.Sqrt(2) * p.amps[0];
            return new SimulationSettings
            {
                Kind = p.kind, Auxiliary = p.auxiliary, Poles = p.poles,
                Frequency = p.frequencyHz, CurrentA = peak, CurrentB = p.kind == MotorKind.ThreePhase ? peak : peak * p.auxiliaryRatio,
                CurrentC = p.kind == MotorKind.ThreePhase ? peak : 0,
                FieldGain = Math.Min(10, 1 / peak),
                SlipFraction = InductionMath.Slip(p.SynchronousRpm, p.ratedRpm) ?? 0.035,
                ManualRotorRpm = p.ratedRpm, AuxiliaryLag = p.auxiliaryLagDeg
            };
        }

        public void UseProvider(IMotorTelemetryProvider next)
        {
            provider?.Dispose();
            provider = next;
            history.Clear();
            nextPoll = 0;
        }

        public void UseDemo() => UseProvider(new MockTelemetryProvider(Settings, clock));

        public void ApplyScenario(int index)
        {
            if (index < 0 || index >= LabScenario.All.Length) return;
            var chosen = LabScenario.All[index];
            SelectMotor(chosen.Kind == MotorKind.ThreePhase ? "demo-3f" : "demo-1f");
            scenario = index;
            chosen.Configure(Settings);
            if (index == 0 || index == 8) Field.Layers[1] = Field.Layers[2] = Field.Layers[3] = true;
            if (index == 6 || index == 7) Field.Layers[4] = Field.Layers[5] = true;
            clock.Running = true;
            clock.Reset(Settings);
            if (chosen.CutPower) Settings.Energized = false;
            SetMode(AppMode.Laboratory);
            Dirty();
            ui?.ShowMode();
        }

        public void Reset()
        {
            if (scenario >= 0) ApplyScenario(scenario);
            else
            {
                clock.Reset(Settings);
                Dirty();
            }
        }

        public void Dirty() => dirty = true;
        public void SetTransparency(bool enabled)
        {
            Transparent = enabled;
            Motor.SetTransparency(enabled);
        }

        public double Synchronous => InductionMath.SynchronousRpm(
            effectiveSettings.Energized ? effectiveSettings.Frequency : 0, effectiveSettings.Poles);
        public double? Slip => InductionMath.Slip(Synchronous,
            effectiveSettings.Reverse && effectiveSettings.Kind == MotorKind.ThreePhase ? -clock.RotorRpm : clock.RotorRpm);

        public void Orbit(Vector2 delta) { if (Mode != AppMode.AugmentedReality) view.Orbit(delta); }
        public void Zoom(float factor) { if (Mode != AppMode.AugmentedReality) view.Zoom(factor); }
        public void ViewCut()
        {
            if (Mode != AppMode.AugmentedReality) view.Align(Motor.Cut);
            Dirty();
        }

        public void StageViewport(Rect stage, float width, float height)
        {
            if (width <= 0 || height <= 0) return;
            view.SetViewport(new Rect(stage.x / width, 1 - stage.yMax / height,
                stage.width / width, stage.height / height));
        }

        public void Touch(Vector2 gameScreenPoint)
        {
            if (Mode == AppMode.AugmentedReality && Ar.Reposition) { Ar.Touch(gameScreenPoint); return; }
            var camera = Mode == AppMode.AugmentedReality ? Ar.Camera : view.Camera;
            if (camera && Motor.Root.activeInHierarchy)
            {
                Physics.SyncTransforms();
                Motor.Pick(camera.ScreenPointToRay(gameScreenPoint));
                ui.RefreshSelection();
            }
        }

        public Vector2? AnnotationPoint()
        {
            if (Mode != AppMode.AugmentedReality || !Ar.Camera || !Motor.Root.activeSelf) return null;
            var screen = Ar.Camera.WorldToScreenPoint(Motor.Body.position + Vector3.up * (float)Profile.radiusM);
            if (screen.z <= 0 || screen.x < 0 || screen.y < 0 || screen.x > Screen.width || screen.y > Screen.height) return null;
            return new Vector2(screen.x / Screen.width, 1 - screen.y / Screen.height);
        }

        void Update()
        {
            if (Settings == null) return;
            float now = Time.unscaledTime;
            UpdateEffectiveSettings();
            clock.Tick(Time.unscaledDeltaTime, effectiveSettings);
            Motor.Rotate(clock.RotorAngle);
            if (dirty || (clock.Running && now >= nextField))
            {
                Frame = simulation.Evaluate(effectiveSettings, clock);
                Field.Draw(Frame, effectiveSettings, Motor.Cut);
                dirty = false;
                nextField = now + (Field.Quality == FieldQuality.Low ? 0.083f : 0.05f);
            }

            if (now >= nextPoll)
            {
                provider.Poll(Profile);
                nextPoll = now + 1;
            }
            if (provider.TryRead(out var sample) && sample.MotorId == Profile.id)
            {
                TelemetryValidation.AddCalculated(sample, Profile);
                history.Add(sample);
            }
            if (now >= nextUi)
            {
                ui.RefreshLive();
                nextUi = now + 0.16f;
            }
        }

        void UpdateEffectiveSettings()
        {
            bool wasDriven = DrivenByTelemetry;
            var latest = history.Latest;
            if (!EnableTelemetryDrive || UsingDemo || Mode == AppMode.Laboratory ||
                latest == null || latest.IsStale(DateTimeOffset.UtcNow, TimeSpan.FromSeconds(8)))
            {
                effectiveSettings = Settings;
                lastDriveSample = null;
            }
            else if (dirty || latest != lastDriveSample)
            {
                lastDriveSample = latest;
                effectiveSettings = TelemetryDrive.TryConfigure(latest, Profile, Settings, DateTimeOffset.UtcNow, out var driven)
                    ? driven : Settings;
            }

            if (wasDriven != DrivenByTelemetry)
            {
                dirty = true;
                ui.RefreshControls();
            }
        }

        void OnDestroy()
        {
            if (Ar) Ar.Leave();
            provider?.Dispose();
            Field?.Dispose();
            Motor?.Dispose();
            view?.Dispose();
            if (Catalog) Destroy(Catalog);
            ui?.Dispose();
        }
    }
}
