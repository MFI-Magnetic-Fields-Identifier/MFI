using System.Collections.Generic;
using UnityEngine;

namespace WegMotor
{
    public static class ProceduralMeshes
    {
        public static Mesh Ring(float inner, float outer, float halfLength, float arc = 360, int segments = 48)
        {
            var vertices = new List<Vector3>();
            var triangles = new List<int>();
            for (int i = 0; i < segments; i++)
            {
                float a = Mathf.Deg2Rad * arc * i / segments, b = Mathf.Deg2Rad * arc * (i + 1) / segments;
                Vector3 d = new Vector3(Mathf.Cos(a), Mathf.Sin(a)), e = new Vector3(Mathf.Cos(b), Mathf.Sin(b));
                Vector3 z = Vector3.forward * halfLength;
                Quad(d * outer - z, e * outer - z, e * outer + z, d * outer + z);
                if (inner > 0) Quad(e * inner - z, d * inner - z, d * inner + z, e * inner + z);
                Quad(e * outer - z, d * outer - z, d * inner - z, e * inner - z);
                Quad(d * outer + z, e * outer + z, e * inner + z, d * inner + z);
                if (arc < 360 && i == 0) Quad(d * outer - z, d * outer + z, d * inner + z, d * inner - z);
                if (arc < 360 && i == segments - 1) Quad(e * outer + z, e * outer - z, e * inner - z, e * inner + z);
            }

            var mesh = new Mesh { name = "Anel procedural" };
            mesh.SetVertices(vertices);
            mesh.SetTriangles(triangles, 0);
            mesh.RecalculateNormals();
            return mesh;

            void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d)
            {
                int i = vertices.Count;
                vertices.Add(a); vertices.Add(b); vertices.Add(c); vertices.Add(d);
                triangles.Add(i); triangles.Add(i + 1); triangles.Add(i + 2);
                triangles.Add(i); triangles.Add(i + 2); triangles.Add(i + 3);
            }
        }
    }
}
