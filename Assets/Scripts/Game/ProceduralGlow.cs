using UnityEngine;

namespace Ferry.Game
{
    /// <summary>
    /// Светящиеся метки цели: вертикальный луч над причалом и кольцо на воде вокруг места швартовки.
    /// Меш строится в Awake, чтобы не хранить его в сцене.
    /// </summary>
    [RequireComponent(typeof(MeshFilter), typeof(MeshRenderer))]
    public class ProceduralGlow : MonoBehaviour
    {
        public enum Kind { Beam, Ring }

        [SerializeField] private Kind kind = Kind.Beam;
        [SerializeField, Min(0.1f)] private float size = 0.4f;
        [SerializeField, Min(0.5f)] private float height = 30f;

        private void Awake()
        {
            GetComponent<MeshFilter>().sharedMesh = kind == Kind.Beam ? BuildBeam() : BuildRing();
        }

        private Mesh BuildBeam()
        {
            const int segments = 16;
            var vertices = new Vector3[(segments + 1) * 2];
            var normals = new Vector3[vertices.Length];
            var uv = new Vector2[vertices.Length];
            var triangles = new int[segments * 6];

            for (int i = 0; i <= segments; i++)
            {
                float a = i / (float)segments * Mathf.PI * 2f;
                var dir = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
                vertices[i] = dir * size;
                vertices[i + segments + 1] = dir * size + Vector3.up * height;
                normals[i] = normals[i + segments + 1] = dir;
                uv[i] = new Vector2(i / (float)segments, 0f);
                uv[i + segments + 1] = new Vector2(i / (float)segments, 1f);
            }

            for (int i = 0, t = 0; i < segments; i++, t += 6)
            {
                int a = i, b = i + 1, c = i + segments + 1, d = i + segments + 2;
                triangles[t] = a; triangles[t + 1] = c; triangles[t + 2] = b;
                triangles[t + 3] = b; triangles[t + 4] = c; triangles[t + 5] = d;
            }

            return Make("GlowBeam", vertices, normals, uv, triangles);
        }

        private Mesh BuildRing()
        {
            const int segments = 64;
            float inner = size * 0.82f;
            var vertices = new Vector3[(segments + 1) * 2];
            var normals = new Vector3[vertices.Length];
            var uv = new Vector2[vertices.Length];
            var triangles = new int[segments * 6];

            for (int i = 0; i <= segments; i++)
            {
                float a = i / (float)segments * Mathf.PI * 2f;
                var dir = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
                vertices[i] = dir * size;
                vertices[i + segments + 1] = dir * inner;
                normals[i] = normals[i + segments + 1] = Vector3.up;
                uv[i] = new Vector2(i / (float)segments, 0f);
                uv[i + segments + 1] = new Vector2(i / (float)segments, 1f);
            }

            for (int i = 0, t = 0; i < segments; i++, t += 6)
            {
                int a = i, b = i + 1, c = i + segments + 1, d = i + segments + 2;
                triangles[t] = a; triangles[t + 1] = b; triangles[t + 2] = c;
                triangles[t + 3] = b; triangles[t + 4] = d; triangles[t + 5] = c;
            }

            return Make("GlowRing", vertices, normals, uv, triangles);
        }

        private static Mesh Make(string name, Vector3[] vertices, Vector3[] normals, Vector2[] uv, int[] triangles)
        {
            var mesh = new Mesh { name = name, vertices = vertices, normals = normals, uv = uv, triangles = triangles };
            mesh.RecalculateBounds();
            return mesh;
        }
    }
}
