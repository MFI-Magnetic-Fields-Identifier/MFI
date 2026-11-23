using UnityEngine;

namespace WegMotor
{
    public sealed class LabCamera
    {
        readonly GameObject stage;
        readonly Mesh grid;
        readonly Material gridMaterial;
        Vector3 focus;
        float yaw, pitch, distance, nominalDistance;
        public Camera Camera { get; }

        public LabCamera(Transform parent)
        {
            var back = MotorAssembly.Child(parent, "Fundo").gameObject.AddComponent<Camera>();
            back.clearFlags = CameraClearFlags.SolidColor;
            back.backgroundColor = new Color32(8, 15, 26, 255);
            back.cullingMask = 0;
            back.depth = -3;
            stage = new GameObject("Estúdio virtual");
            stage.transform.SetParent(parent, false);
            Camera = MotorAssembly.Child(stage.transform, "Câmera de inspeção").gameObject.AddComponent<Camera>();
            Camera.clearFlags = CameraClearFlags.SolidColor;
            Camera.backgroundColor = new Color32(12, 23, 38, 255);
            Camera.fieldOfView = 38;
            Camera.nearClipPlane = 0.015f;
            Camera.farClipPlane = 30;
            Camera.depth = -2;
            var light = MotorAssembly.Child(parent, "Luz de inspeção");
            light.rotation = Quaternion.Euler(43, -30, 15);
            var key = light.gameObject.AddComponent<Light>();
            key.type = LightType.Directional;
            key.intensity = 1.18f;
            key.color = new Color(0.87f, 0.93f, 1);
            RenderSettings.sun = key;

            var floor = MotorAssembly.Child(stage.transform, "Grade métrica");
            grid = new Mesh { name = "Grade métrica" };
            const int lines = 35;
            var points = new Vector3[(lines * 2 + 1) * 4];
            var colors = new Color32[points.Length];
            var indices = new int[points.Length];
            for (int i = -lines; i <= lines; i++)
            {
                int j = (i + lines) * 4;
                const float edge = lines * 0.05f;
                float crossing = i * 0.05f;
                points[j] = new Vector3(crossing, -0.004f, -edge);
                points[j + 1] = new Vector3(crossing, -0.004f, edge);
                points[j + 2] = new Vector3(-edge, -0.004f, crossing);
                points[j + 3] = new Vector3(edge, -0.004f, crossing);
                for (int k = j; k < j + 4; k++)
                {
                    colors[k] = new Color32(76, 111, 154, (byte)(i % 5 == 0 ? 85 : 39));
                    indices[k] = k;
                }
            }
            grid.vertices = points;
            grid.colors32 = colors;
            grid.SetIndices(indices, MeshTopology.Lines, 0);
            floor.gameObject.AddComponent<MeshFilter>().sharedMesh = grid;
            gridMaterial = new Material(Resources.Load<Shader>("Render/FieldSurface"));
            floor.gameObject.AddComponent<MeshRenderer>().sharedMaterial = gridMaterial;
        }

        public void FrameMotor(MotorAssembly motor, Domain.MotorProfile p)
        {
            nominalDistance = Mathf.Max((float)p.bodyLengthM * 1.9f, (float)p.radiusM * 5.2f);
            distance = nominalDistance;
            focus = motor.Body.position;
            focus.x = focus.z = 0;
            focus.y = (float)p.radiusM * 1.23f;
            Align(motor.Cut);
        }

        public void Align(MotorCut cut)
        {
            yaw = cut == MotorCut.Radial ? 0 : -38;
            pitch = cut == MotorCut.Radial ? 0 : 21;
            Place();
        }

        public void Orbit(Vector2 delta)
        {
            yaw += delta.x * 0.33f;
            pitch = Mathf.Clamp(pitch + delta.y * 0.3f, -75, 80);
            Place();
        }

        public void Zoom(float factor)
        {
            distance = Mathf.Clamp(distance * factor, nominalDistance * 0.44f, nominalDistance * 3.5f);
            Place();
        }

        public void SetVisible(bool visible) => stage.SetActive(visible);
        public void SetViewport(Rect viewport)
        {
            Camera.rect = viewport;
            Place();
        }

        void Place()
        {
            Quaternion rotation = Quaternion.Euler(pitch, yaw, 0);
            float aspectFit = Mathf.Max(1, 1.04f / Mathf.Max(0.1f, Camera.aspect));
            Camera.transform.SetPositionAndRotation(focus + rotation * Vector3.back * distance * aspectFit, rotation);
        }

        public void Dispose() { Object.Destroy(grid); Object.Destroy(gridMaterial); }
    }
}
