using System;
using System.Collections.Generic;
using UnityEngine;
using WegMotor.Domain;

namespace WegMotor
{
    public enum FieldQuality { Low, Medium, High }

    public sealed class FieldDisplay
    {
        public readonly bool[] Layers = { true, false, false, false, false, false };
        public readonly Color32[] Colors =
        {
            new Color32(100, 228, 255, 255), new Color32(255, 158, 86, 255),
            new Color32(252, 211, 111, 255), new Color32(96, 234, 184, 255),
            new Color32(89, 182, 255, 255), new Color32(236, 109, 201, 255)
        };
        public FieldQuality Quality = FieldQuality.Medium;
        public bool Vectors = true, Flow, Heatmap;
        public const float IntensityLimit = 2f;
        readonly List<Vector3> vertices = new List<Vector3>(16000);
        readonly List<Color32> colors = new List<Color32>(16000);
        readonly List<int> triangles = new List<int>(24000);
        readonly List<Vector2[]> contours = new List<Vector2[]>();
        readonly Transform node;
        readonly Mesh mesh;
        readonly Material material;
        int builtPairs;

        public FieldDisplay(Transform body)
        {
            node = MotorAssembly.Child(body, "Campo | seção transversal");
            mesh = new Mesh { name = "Campo transversal", indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 };
            mesh.MarkDynamic();
            node.gameObject.AddComponent<MeshFilter>().sharedMesh = mesh;
            material = new Material(Resources.Load<Shader>("Render/FieldSurface"));
            node.gameObject.AddComponent<MeshRenderer>().sharedMaterial = material;
        }

        public void Draw(IFieldFrame frame, SimulationSettings settings, MotorCut cut)
        {
            node.localPosition = Vector3.forward * (cut == MotorCut.Radial ? -0.075f : -1.13f);
            mesh.Clear();
            vertices.Clear(); colors.Clear(); triangles.Clear();
            int density = Quality == FieldQuality.Low ? 9 : Quality == FieldQuality.Medium ? 13 : 19;
            if (Heatmap) DrawHeatmap(frame, density * 2);
            if (Flow && frame is HarmonicFrame) DrawContours(frame, Mathf.Clamp(settings.Poles / 2, 1, 12));
            if (Vectors) DrawVectors(frame, density);
            mesh.SetVertices(vertices);
            mesh.SetColors(colors);
            mesh.SetTriangles(triangles, 0);
        }

        void DrawHeatmap(IFieldFrame frame, int cells)
        {
            float step = 1.86f / cells;
            for (int y = 0; y < cells; y++)
            for (int x = 0; x < cells; x++)
            {
                var p = new Vector2(-0.93f + (x + 0.5f) * step, -0.93f + (y + 0.5f) * step);
                if (p.sqrMagnitude > 0.85f) continue;
                float m = Mathf.Clamp01((float)frame.Sample(FieldLayer.Resultant, p.x, p.y).Magnitude / IntensityLimit);
                var color = (Color32)Color.Lerp(new Color(0.05f, 0.16f, 0.34f, 0.36f),
                    new Color(1, 0.70f, 0.28f, 0.72f), m);
                float half = step * 0.5f;
                Quad(p + new Vector2(-half, -half), p + new Vector2(half, -half),
                    p + new Vector2(half, half), p + new Vector2(-half, half), 0, color);
            }
        }

        void DrawVectors(IFieldFrame frame, int density)
        {
            float step = 1.8f / (density - 1);
            int layerCount = 0;
            foreach (bool enabled in Layers) if (enabled) layerCount++;
            for (int l = 0; l < Layers.Length; l++)
            {
                if (!Layers[l]) continue;
                var displacement = new Vector2(Mathf.Cos(l * 1.047f), Mathf.Sin(l * 1.047f)) *
                    (layerCount > 1 ? step * 0.23f : 0);
                for (int y = 0; y < density; y++)
                for (int x = 0; x < density; x++)
                {
                    var p = new Vector2(-0.9f + x * step, -0.9f + y * step) + displacement;
                    if (p.sqrMagnitude > 0.93f) continue;
                    var v = frame.Sample((FieldLayer)l, p.x, p.y);
                    float m = Mathf.Clamp01((float)v.Magnitude / IntensityLimit);
                    if (m < 0.001f) continue;
                    var d = new Vector2((float)v.X, (float)v.Y).normalized;
                    var color = Colors[l];
                    color.a = (byte)Mathf.Lerp(75, 255, Mathf.Sqrt(m));
                    float length = step * Mathf.Lerp(0.24f, 0.93f, m);
                    var tip = p + d * (length * 0.5f);
                    var head = tip - d * length * 0.35f;
                    var side = new Vector2(-d.y, d.x) * length * 0.24f;
                    Line(p - d * (length * 0.5f), head, 0.008f, -0.014f, color);
                    int i = vertices.Count;
                    Add(tip, -0.014f, color); Add(head + side, -0.014f, color); Add(head - side, -0.014f, color);
                    triangles.Add(i); triangles.Add(i + 1); triangles.Add(i + 2);
                }
            }
        }

        void DrawContours(IFieldFrame frame, int pairs)
        {
            if (builtPairs != pairs) BuildContours(pairs);
            const double probe = 0.13;
            double power = Math.Pow(probe, pairs - 1);
            for (int l = 0; l < Layers.Length; l++)
            {
                if (!Layers[l]) continue;
                var vector = frame.Sample((FieldLayer)l, probe, 0);
                double a = vector.X / (power * (1 - probe * probe));
                double b = vector.Y / (power * (1 - (1 + 2.0 / pairs) * probe * probe));
                if (a * a + b * b < 1e-8) continue;
                float angle = (float)Math.Atan2(b, a) / pairs;
                float cos = Mathf.Cos(angle), sin = Mathf.Sin(angle);
                var color = Colors[l];
                color.a = 180;
                foreach (var contour in contours)
                {
                    var previous = Rotate(contour[contour.Length - 1]);
                    foreach (var point in contour)
                    {
                        var current = Rotate(point);
                        Line(previous, current, 0.006f, -0.008f, color);
                        previous = current;
                    }
                }
                Vector2 Rotate(Vector2 p) => new Vector2(cos * p.x - sin * p.y, sin * p.x + cos * p.y);
            }
        }

        void BuildContours(int pairs)
        {
            builtPairs = pairs;
            contours.Clear();
            double maximumAt = Math.Sqrt((double)pairs / (pairs + 2));
            double Radial(double r) => Math.Pow(r, pairs) * (1 - r * r);
            foreach (double fraction in new[] { 0.26, 0.56, 0.80 })
            {
                const int samples = 16;
                double first = Math.Asin(fraction);
                for (int lobe = 0; lobe < pairs * 2; lobe++)
                {
                    var points = new Vector2[(samples + 1) * 2];
                    for (int j = 0; j <= samples; j++)
                    {
                        double local = first + (Math.PI - 2 * first) * j / samples;
                        double angle = (lobe * Math.PI + local) / pairs;
                        double target = fraction * Radial(maximumAt) / Math.Sin(local);
                        var direction = new Vector2((float)Math.Cos(angle), (float)Math.Sin(angle));
                        points[j] = direction * Root(0, maximumAt, true);
                        points[points.Length - 1 - j] = direction * Root(maximumAt, 1, false);

                        float Root(double low, double high, bool rising)
                        {
                            for (int i = 0; i < 18; i++)
                            {
                                double mid = (low + high) * 0.5;
                                if ((Radial(mid) < target) == rising) low = mid;
                                else high = mid;
                            }
                            return (float)((low + high) * 0.5);
                        }
                    }
                    contours.Add(points);
                }
            }
        }

        void Line(Vector2 a, Vector2 b, float width, float z, Color32 color)
        {
            var delta = b - a;
            var side = new Vector2(-delta.y, delta.x).normalized * width * 0.5f;
            Quad(a - side, a + side, b + side, b - side, z, color);
        }

        void Quad(Vector2 a, Vector2 b, Vector2 c, Vector2 d, float z, Color32 color)
        {
            int i = vertices.Count;
            Add(a, z, color); Add(b, z, color); Add(c, z, color); Add(d, z, color);
            triangles.Add(i); triangles.Add(i + 1); triangles.Add(i + 2);
            triangles.Add(i); triangles.Add(i + 2); triangles.Add(i + 3);
        }

        void Add(Vector2 p, float z, Color32 color)
        {
            vertices.Add(new Vector3(p.x, p.y, z));
            colors.Add(color);
        }

        public void Dispose()
        {
            UnityEngine.Object.Destroy(mesh);
            UnityEngine.Object.Destroy(material);
        }
    }
}
