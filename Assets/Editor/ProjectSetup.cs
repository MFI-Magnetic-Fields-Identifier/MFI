using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEditor.XR.ARCore;
using UnityEditor.XR.ARSubsystems;
using UnityEditor.XR.Management;
using UnityEditor.XR.Management.Metadata;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.XR.ARFoundation;
using UnityEngine.XR.ARSubsystems;
using UnityEngine.XR.Management;

namespace WegMotor.Editor
{
    public static class ProjectSetup
    {
        const string SettingsPath = "Assets/Settings/XRProviders.asset";
        const string ArCorePath = "Assets/Settings/ARCore.asset";
        const string LibraryPath = "Assets/Resources/AR/ImagensMotor.asset";

        [MenuItem("WEG Motor AR/Configurar XR e marcadores")]
        public static void Configure()
        {
            var settings = AssetDatabase.LoadAssetAtPath<XRGeneralSettingsPerBuildTarget>(SettingsPath);
            if (!settings)
            {
                settings = ScriptableObject.CreateInstance<XRGeneralSettingsPerBuildTarget>();
                AssetDatabase.CreateAsset(settings, SettingsPath);
            }
            EditorBuildSettings.AddConfigObject(XRGeneralSettings.settingsKey, settings, true);
            Loader(settings, BuildTargetGroup.Android, "UnityEngine.XR.ARCore.ARCoreLoader");
            Loader(settings, BuildTargetGroup.Standalone, "UnityEngine.XR.Simulation.SimulationLoader");

            var ar = AssetDatabase.LoadAssetAtPath<ARCoreSettings>(ArCorePath);
            if (!ar)
            {
                ar = ScriptableObject.CreateInstance<ARCoreSettings>();
                AssetDatabase.CreateAsset(ar, ArCorePath);
            }
            ar.requirement = ARCoreSettings.Requirement.Optional;
            ar.depth = ARCoreSettings.Requirement.Optional;
            ARCoreSettings.currentSettings = ar;
            PlayerSettings.SetScriptingBackend(NamedBuildTarget.Android, ScriptingImplementation.IL2CPP);
            PlayerSettings.Android.targetArchitectures = AndroidArchitecture.ARM64;
            PlayerSettings.Android.minSdkVersion = AndroidSdkVersions.AndroidApiLevel26;
            PlayerSettings.SetUseDefaultGraphicsAPIs(BuildTarget.Android, false);
            PlayerSettings.SetGraphicsAPIs(BuildTarget.Android, new[] { GraphicsDeviceType.OpenGLES3 });
            PlayerSettings.Android.forceInternetPermission = true;

            AddCameraBackground("Assets/Settings/Mobile_Renderer.asset");
            AddCameraBackground("Assets/Settings/PC_Renderer.asset");
            ConfigureImageLibrary();
            SimulationEnvironmentSetup.Configure();
            AssetDatabase.SaveAssets();
            Debug.Log("WEG Motor AR · XR Android opcional, simulação XR e imagens configurados.");
        }

        static void Loader(XRGeneralSettingsPerBuildTarget settings, BuildTargetGroup target, string name)
        {
            if (!settings.HasManagerSettingsForBuildTarget(target))
                settings.CreateDefaultManagerSettingsForBuildTarget(target);
            var platform = settings.SettingsForBuildTarget(target);
            platform.InitManagerOnStart = false;
            if (!platform.Manager.activeLoaders.Any(loader => loader.GetType().FullName == name) &&
                !XRPackageMetadataStore.AssignLoader(platform.Manager, name, target))
                throw new BuildFailedException("Falha ao registrar o provedor " + name);
            EditorUtility.SetDirty(platform);
            EditorUtility.SetDirty(settings);
        }

        static void AddCameraBackground(string path)
        {
            var renderer = AssetDatabase.LoadAssetAtPath<UniversalRendererData>(path);
            if (renderer.rendererFeatures.Any(f => f is ARBackgroundRendererFeature)) return;
            var feature = ScriptableObject.CreateInstance<ARBackgroundRendererFeature>();
            feature.name = "AR Background";
            AssetDatabase.AddObjectToAsset(feature, renderer);
            AssetDatabase.TryGetGUIDAndLocalFileIdentifier(feature, out string _, out long id);
            var asset = new SerializedObject(renderer);
            var features = asset.FindProperty("m_RendererFeatures");
            int index = features.arraySize;
            features.InsertArrayElementAtIndex(index);
            features.GetArrayElementAtIndex(index).objectReferenceValue = feature;
            var map = asset.FindProperty("m_RendererFeatureMap");
            map.InsertArrayElementAtIndex(index);
            map.GetArrayElementAtIndex(index).longValue = id;
            asset.ApplyModifiedPropertiesWithoutUndo();
            renderer.SetDirty();
            EditorUtility.SetDirty(renderer);
        }

        static void ConfigureImageLibrary()
        {
            if (AssetDatabase.LoadAssetAtPath<XRReferenceImageLibrary>(LibraryPath)) return;
            if (!AssetDatabase.IsValidFolder("Assets/Resources/AR"))
                AssetDatabase.CreateFolder("Assets/Resources", "AR");
            var library = ScriptableObject.CreateInstance<XRReferenceImageLibrary>();
            foreach (string id in new[] { "demo-3f", "demo-1f", "w22-132ml" })
            {
                var texture = AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/Markers/" + id + ".png");
                if (!texture) throw new BuildFailedException("Marcador ausente: " + id);
                library.Add();
                int index = library.count - 1;
                library.SetTexture(index, texture, false);
                library.SetName(index, id);
                library.SetSpecifySize(index, true);
                library.SetSize(index, new Vector2(0.14f, 0.14f));
            }
            AssetDatabase.CreateAsset(library, LibraryPath);
        }

        [MenuItem("WEG Motor AR/Gerar APK Android")]
        public static void BuildAndroid()
        {
            if (!BuildPipeline.IsBuildTargetSupported(BuildTargetGroup.Android, BuildTarget.Android))
                throw new BuildFailedException("Instale Android Build Support com SDK, NDK e OpenJDK no Unity Hub.");
            Configure();
            EditorUserBuildSettings.buildAppBundle = false;
            Build(BuildTarget.Android, "Builds/Android/WEG-Motor-AR.apk");
        }

        public static void BuildWindows() => Build(BuildTarget.StandaloneWindows64, "Builds/Windows/WEG-Motor-AR.exe");

        static void Build(BuildTarget target, string path)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            var report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
            {
                scenes = EditorBuildSettings.scenes.Where(x => x.enabled).Select(x => x.path).ToArray(),
                locationPathName = path,
                target = target
            });
            if (report.summary.result != BuildResult.Succeeded)
                throw new BuildFailedException("Build " + target + ": " + report.summary.result);
            Debug.Log("WEG Motor AR · Build concluído em " + path);
        }
    }
}
