using UnityEditor;
using UnityEngine;
using UnityEngine.XR.Simulation;

namespace WegMotor.Editor
{
    internal static class SimulationEnvironmentSetup
    {
        const string Folder = "Assets/Simulation";
        const string Prefab = Folder + "/BancadaXR.prefab";
        const string Preferences = "Assets/XR/UserSimulationSettings/Resources/XRSimulationPreferences.asset";

        public static void Configure()
        {
            if (!AssetDatabase.IsValidFolder(Folder)) AssetDatabase.CreateFolder("Assets", "Simulation");
            var environment = AssetDatabase.LoadAssetAtPath<GameObject>(Prefab);
            if (!environment) environment = CreateEnvironment();
            var preferences = AssetDatabase.LoadMainAssetAtPath(Preferences);
            if (!preferences) return;
            var settings = new SerializedObject(preferences);
            settings.FindProperty("m_EnvironmentPrefab").objectReferenceValue = environment;
            settings.ApplyModifiedPropertiesWithoutUndo();
        }

        static GameObject CreateEnvironment()
        {
            const string componentPath = "Packages/com.unity.xr.arfoundation/Runtime/Simulation/Environment/SimulationEnvironment.cs";
            var script = AssetDatabase.LoadAssetAtPath<MonoScript>(componentPath);
            var root = new GameObject("Bancada XR");
            try
            {
                var component = root.AddComponent(script.GetClass());
                var metadata = new SerializedObject(component);
                var pose = metadata.FindProperty("m_CameraStartingPose");
                pose.FindPropertyRelative("position").vector3Value = new Vector3(0, 1.45f, -0.75f);
                pose.FindPropertyRelative("rotation").quaternionValue = Quaternion.Euler(20, 0, 0);
                metadata.FindProperty("m_CameraMovementBounds").boundsValue =
                    new Bounds(new Vector3(0, 1.4f, 0), new Vector3(5, 2.5f, 5));
                metadata.ApplyModifiedPropertiesWithoutUndo();

                var floor = CreateMaterial("Piso", new Color(0.23f, 0.29f, 0.35f));
                var wall = CreateMaterial("Parede", new Color(0.45f, 0.51f, 0.55f));
                var bench = CreateMaterial("Bancada", new Color(0.25f, 0.45f, 0.57f));
                Cube("Piso ventilado", new Vector3(0, -0.09f, 0), new Vector3(6, 0.18f, 6), floor);
                Cube("Parede de fundo", new Vector3(0, 1.5f, 2.8f), new Vector3(6, 3, 0.15f), wall);
                Cube("Superfície de inspeção", new Vector3(0, 0.68f, 0.85f), new Vector3(2.7f, 0.14f, 1.45f), bench);
                Cube("Base esquerda", new Vector3(-0.98f, 0.32f, 0.85f), new Vector3(0.2f, 0.7f, 1.2f), floor);
                Cube("Base direita", new Vector3(0.98f, 0.32f, 0.85f), new Vector3(0.2f, 0.7f, 1.2f), floor);

                var target = new GameObject("Imagem de referência · monofásico");
                target.transform.SetParent(root.transform, false);
                target.transform.localPosition = new Vector3(0.31f, 0.759f, 0.63f);
                var marker = target.AddComponent<SimulatedTrackedImage>();
                var fields = new SerializedObject(marker);
                fields.FindProperty("m_Image").objectReferenceValue =
                    AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/Markers/demo-1f.png");
                fields.FindProperty("m_ImagePhysicalSizeMeters").vector2Value = new Vector2(0.14f, 0.14f);
                fields.ApplyModifiedPropertiesWithoutUndo();

                return PrefabUtility.SaveAsPrefabAsset(root, Prefab);
            }
            finally { Object.DestroyImmediate(root); }

            void Cube(string name, Vector3 position, Vector3 scale, Material material)
            {
                var node = GameObject.CreatePrimitive(PrimitiveType.Cube);
                node.name = name;
                node.transform.SetParent(root.transform, false);
                node.transform.localPosition = position;
                node.transform.localScale = scale;
                node.GetComponent<Renderer>().sharedMaterial = material;
            }
        }

        static Material CreateMaterial(string name, Color color)
        {
            string path = Folder + "/" + name + ".mat";
            var material = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (material) return material;
            material = new Material(Shader.Find("Universal Render Pipeline/Lit")) { color = color };
            AssetDatabase.CreateAsset(material, path);
            return material;
        }
    }
}
