using UnityEngine;

namespace Ferry.Water
{
    /// <summary>
    /// Сетка воды вокруг цели. Высоты считаются на CPU из <see cref="WaveField"/>,
    /// сетка сдвигается шагами в одну клетку, чтобы волны не «плыли» по поверхности.
    /// </summary>
    [RequireComponent(typeof(MeshFilter), typeof(MeshRenderer))]
    public class WaterSurface : MonoBehaviour
    {
        [SerializeField] private Transform target;
        [SerializeField, Min(8)] private int cells = 96;
        [SerializeField, Min(0.25f)] private float cellSize = 1.0f;

        private Mesh _mesh;
        private Vector3[] _vertices;

        private void Awake()
        {
            Build();
        }

        private void LateUpdate()
        {
            Vector3 center = target != null ? target.position : Vector3.zero;
            float snapX = Mathf.Round(center.x / cellSize) * cellSize;
            float snapZ = Mathf.Round(center.z / cellSize) * cellSize;
            transform.position = new Vector3(snapX, 0f, snapZ);

            int side = cells + 1;
            float half = cells * cellSize * 0.5f;
            float t = Time.time;
            for (int z = 0; z < side; z++)
            {
                float lz = z * cellSize - half;
                float worldZ = snapZ + lz;
                float waveScale = RiverReach.WaveScale(worldZ);
                for (int x = 0; x < side; x++)
                {
                    float lx = x * cellSize - half;
                    float h = WaveField.Height(snapX + lx, worldZ, t, waveScale);
                    _vertices[z * side + x] = new Vector3(lx, h, lz);
                }
            }

            _mesh.vertices = _vertices;
            _mesh.RecalculateNormals();
            _mesh.RecalculateBounds();
        }

        public void SetTarget(Transform newTarget) => target = newTarget;

        private void Build()
        {
            int side = cells + 1;
            _vertices = new Vector3[side * side];
            var uv = new Vector2[side * side];
            var triangles = new int[cells * cells * 6];

            for (int z = 0, i = 0; z < side; z++)
            {
                for (int x = 0; x < side; x++, i++)
                {
                    uv[i] = new Vector2(x / (float)cells, z / (float)cells);
                }
            }

            for (int z = 0, t = 0; z < cells; z++)
            {
                for (int x = 0; x < cells; x++, t += 6)
                {
                    int a = z * side + x;
                    int b = a + 1;
                    int c = a + side;
                    int d = c + 1;
                    triangles[t] = a; triangles[t + 1] = c; triangles[t + 2] = b;
                    triangles[t + 3] = b; triangles[t + 4] = c; triangles[t + 5] = d;
                }
            }

            _mesh = new Mesh { name = "WaterSurface", indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 };
            _mesh.MarkDynamic();
            _mesh.vertices = _vertices;
            _mesh.uv = uv;
            _mesh.triangles = triangles;
            GetComponent<MeshFilter>().sharedMesh = _mesh;
        }
    }
}
