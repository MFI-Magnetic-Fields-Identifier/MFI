using System;
using System.Collections;
using System.Collections.Generic;
using Unity.XR.CoreUtils;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.XR;
using UnityEngine.XR.ARFoundation;
using UnityEngine.XR.ARSubsystems;
using UnityEngine.XR.Management;

namespace WegMotor
{
    public sealed class ArExperience : MonoBehaviour
    {
        readonly List<ARRaycastHit> hits = new List<ARRaycastHit>();
        GameObject rig;
        XRManagerSettings manager;
        Coroutine starting;
        ARRaycastManager raycasts;
        ARAnchorManager anchors;
        ARTrackedImageManager images;
        AROcclusionManager occlusion;
        ARAnchor anchor;
        GameObject motor;
        bool ownsLoader, settingAnchor, sourceIsMarker, sessionReady;
        int generation;
        string failure;
        string profileId;
        public Camera Camera { get; private set; }
        public bool Locked { get; set; }
        public bool UseMarkers { get; set; } = true;
        public bool Reposition { get; set; }
        public bool Occlusion { get; set; }
        public bool Active { get; private set; }
        public bool Located => anchor && anchor.trackingState == TrackingState.Tracking;
        public Calibration Adjustment { get; private set; } = new Calibration();
        public event Func<string, bool> MarkerFound;
        public event Action<string> Fallback;

        public string Status
        {
            get
            {
                if (failure != null) return failure;
                if (!sessionReady) return "Inicializando a realidade aumentada…";
                if (ARSession.state != ARSessionState.SessionTracking)
                    return anchor ? "Rastreamento limitado · aguarde a recuperação" : "Movimente a câmera lentamente para mapear o ambiente";
                if (settingAnchor) return "Criando âncora local…";
                if (anchor && !Located) return "Âncora com rastreamento limitado";
                if (!anchor) return "Toque numa superfície ou aponte para um marcador cadastrado";
                return sourceIsMarker ? "Âncora local a partir da imagem" : "Âncora local na superfície";
            }
        }

        public void Enter()
        {
            if (Active) return;
            Active = true;
            failure = null;
            Reposition = true;
            starting = StartCoroutine(StartSession());
        }

        IEnumerator StartSession()
        {
            yield return null;
#if UNITY_ANDROID && !UNITY_EDITOR
            if (!UnityEngine.Android.Permission.HasUserAuthorizedPermission(UnityEngine.Android.Permission.Camera))
            {
                bool answered = false;
                var callbacks = new UnityEngine.Android.PermissionCallbacks();
                callbacks.PermissionGranted += _ => answered = true;
                callbacks.PermissionDenied += _ => answered = true;
                UnityEngine.Android.Permission.RequestUserPermission(UnityEngine.Android.Permission.Camera, callbacks);
                float deadline = Time.realtimeSinceStartup + 45;
                while (!answered && Time.realtimeSinceStartup < deadline) yield return null;
                if (!UnityEngine.Android.Permission.HasUserAuthorizedPermission(UnityEngine.Android.Permission.Camera))
                { Unavailable("Permissão de câmera indisponível."); yield break; }
            }
#endif
            manager = XRGeneralSettings.Instance?.Manager;
            if (!manager)
            { Unavailable("Dispositivo sem provedor XR configurado."); yield break; }
            if (!manager.activeLoader)
            {
                ownsLoader = true;
                yield return manager.InitializeLoader();
                if (!manager.activeLoader)
                { Unavailable("Provedor XR indisponível neste dispositivo."); yield break; }
                manager.StartSubsystems();
            }

            if (ARSession.state == ARSessionState.None || ARSession.state == ARSessionState.Unsupported)
                yield return ARSession.CheckAvailability();
            if (ARSession.state == ARSessionState.NeedsInstall)
                yield return ARSession.Install();
            if (ARSession.state == ARSessionState.Unsupported || ARSession.state == ARSessionState.NeedsInstall)
            { Unavailable("ARCore indisponível. Laboratório Virtual ativado."); yield break; }
            CreateRig();
            sessionReady = true;
            starting = null;
        }

        void Unavailable(string message)
        {
            starting = null;
            failure = message;
            Fallback?.Invoke(message);
        }

        void CreateRig()
        {
            rig = new GameObject("Sessão e origem AR");
            rig.SetActive(false);
            var session = MotorAssembly.Child(rig.transform, "Sessão");
            session.gameObject.AddComponent<ARSession>().attemptUpdate = false;
            session.gameObject.AddComponent<ARInputManager>();
            var originObject = MotorAssembly.Child(rig.transform, "Origem XR").gameObject;
            var offset = MotorAssembly.Child(originObject.transform, "Deslocamento da câmera");
            var cameraObject = MotorAssembly.Child(offset, "Câmera AR").gameObject;
            cameraObject.tag = "MainCamera";
            Camera = cameraObject.AddComponent<Camera>();
            Camera.clearFlags = CameraClearFlags.SolidColor;
            Camera.backgroundColor = new Color(0.025f, 0.04f, 0.06f);
            Camera.nearClipPlane = 0.03f;
            Camera.farClipPlane = 30;
            cameraObject.AddComponent<ARCameraManager>();
            cameraObject.AddComponent<ARCameraBackground>();
            occlusion = cameraObject.AddComponent<AROcclusionManager>();
            var input = cameraObject.AddComponent<TrackedPoseDriver>();
            var position = new InputAction("Position", binding: "<XRHMD>/centerEyePosition", expectedControlType: "Vector3");
            position.AddBinding("<HandheldARInputDevice>/devicePosition");
            input.positionInput = new InputActionProperty(position);
            var rotation = new InputAction("Rotation", binding: "<XRHMD>/centerEyeRotation", expectedControlType: "Quaternion");
            rotation.AddBinding("<HandheldARInputDevice>/deviceRotation");
            input.rotationInput = new InputActionProperty(rotation);

            var origin = originObject.AddComponent<XROrigin>();
            origin.Camera = Camera;
            origin.CameraFloorOffsetObject = offset.gameObject;
            origin.CameraYOffset = 0;
            originObject.AddComponent<ARPlaneManager>().requestedDetectionMode = PlaneDetectionMode.Horizontal;
            raycasts = originObject.AddComponent<ARRaycastManager>();
            anchors = originObject.AddComponent<ARAnchorManager>();
            var library = Resources.Load<XRReferenceImageLibrary>("AR/ImagensMotor");
            if (library)
            {
                images = originObject.AddComponent<ARTrackedImageManager>();
                images.referenceLibrary = library;
            }
            rig.SetActive(true);
        }

        public void SetMotor(GameObject target, string id)
        {
            motor = target;
            profileId = id;
            Adjustment = Calibration.Load(id);
            if (Active) AttachMotor();
        }

        public void ApplyCalibration()
        {
            if (!motor || !anchor) return;
            motor.transform.localPosition = Adjustment.Offset;
            motor.transform.localRotation = Quaternion.Euler(0, Adjustment.Yaw, 0);
            motor.transform.localScale = Vector3.one * Adjustment.Scale;
        }

        public void SaveCalibration()
        {
            PlayerPrefs.SetString(Calibration.Key(profileId), JsonUtility.ToJson(Adjustment));
            PlayerPrefs.Save();
        }

        public void ClearCalibration()
        {
            Adjustment = new Calibration();
            ApplyCalibration();
            SaveCalibration();
        }

        public void Touch(Vector2 screen)
        {
            if (!sessionReady || Locked || !Reposition || settingAnchor || !raycasts ||
                ARSession.state != ARSessionState.SessionTracking) return;
            if (!raycasts.Raycast(screen, hits, TrackableType.PlaneWithinPolygon))
            { failure = "Superfície não encontrada neste ponto"; return; }
            var target = hits[0].pose;
            var axis = Vector3.ProjectOnPlane(Camera.transform.forward, Vector3.up);
            target.rotation = axis.sqrMagnitude > 0.0001f ? Quaternion.LookRotation(axis) : Quaternion.identity;
            Place(target, false, generation);
        }

        async void Place(Pose pose, bool marker, int attempt)
        {
            settingAnchor = true;
            failure = null;
            var service = anchors;
            try
            {
                var result = await service.TryAddAnchorAsync(pose);
                if (!result.status.IsSuccess())
                {
                    if (attempt == generation) failure = "Âncora indisponível. Tente outra posição.";
                    return;
                }
                if (attempt != generation || !service)
                {
                    if (service) service.TryRemoveAnchor(result.value);
                    return;
                }
                if (anchor)
                {
                    if (motor) motor.transform.SetParent(null, true);
                    service.TryRemoveAnchor(anchor);
                }
                anchor = result.value;
                sourceIsMarker = marker;
                Reposition = false;
                AttachMotor();
            }
            catch (Exception e) when (e is InvalidOperationException || e is MissingReferenceException)
            {
                if (attempt == generation) failure = "A sessão mudou durante a criação da âncora.";
            }
            finally { if (attempt == generation) settingAnchor = false; }
        }

        void Update()
        {
            if (!sessionReady) return;
            if (occlusion && occlusion.subsystem != null)
            {
                var depth = Occlusion && occlusion.descriptor?.environmentDepthImageSupported == Supported.Supported
                    ? EnvironmentDepthMode.Fastest : EnvironmentDepthMode.Disabled;
                if (occlusion.requestedEnvironmentDepthMode != depth) occlusion.requestedEnvironmentDepthMode = depth;
            }
            if (motor) motor.SetActive(Located && ARSession.state == ARSessionState.SessionTracking);
            if (anchor || Locked || !UseMarkers || settingAnchor || !images || !images.enabled ||
                ARSession.state != ARSessionState.SessionTracking) return;
            foreach (var image in images.trackables)
            {
                if (image.trackingState != TrackingState.Tracking ||
                    MarkerFound?.Invoke(image.referenceImage.name) != true) continue;
                var forward = Vector3.ProjectOnPlane(image.transform.forward, Vector3.up);
                if (forward.sqrMagnitude < 0.01f)
                    forward = Vector3.ProjectOnPlane(Camera.transform.forward, Vector3.up);
                var rotation = forward.sqrMagnitude > 0.0001f ? Quaternion.LookRotation(forward) : Quaternion.identity;
                Place(new Pose(image.transform.position, rotation), true, generation);
                break;
            }
        }

        void AttachMotor()
        {
            if (!motor) return;
            if (anchor)
            {
                motor.transform.SetParent(anchor.transform, false);
                ApplyCalibration();
            }
            motor.SetActive(Located);
        }

        public void Leave()
        {
            if (!Active) return;
            generation++;
            Active = sessionReady = settingAnchor = false;
            Locked = false;
            if (starting != null) StopCoroutine(starting);
            starting = null;
            if (motor) motor.transform.SetParent(null, false);
            if (anchor && anchors) anchors.TryRemoveAnchor(anchor);
            anchor = null;
            if (rig)
            {
                rig.SetActive(false);
                Destroy(rig);
            }
            rig = null; Camera = null; anchors = null; images = null; occlusion = null;
            if (ownsLoader && manager)
            {
                if (manager.activeLoader) manager.StopSubsystems();
                manager.DeinitializeLoader();
            }
            ownsLoader = false;
        }

        void OnDestroy() => Leave();

        [Serializable]
        public sealed class Calibration
        {
            public Vector3 Offset;
            public float Yaw;
            public float Scale = 1;
            public static string Key(string id) => "motor-ar-calibration-v1-" + id;
            public static Calibration Load(string id)
            {
                if (!PlayerPrefs.HasKey(Key(id))) return new Calibration();
                try
                {
                    var saved = JsonUtility.FromJson<Calibration>(PlayerPrefs.GetString(Key(id)));
                    if (saved != null && saved.Scale >= 0.25f && saved.Scale <= 3 && saved.Offset.sqrMagnitude <= 3
                        && saved.Yaw >= -180 && saved.Yaw <= 180) return saved;
                }
                catch (ArgumentException) { }
                return new Calibration();
            }
        }
    }
}
