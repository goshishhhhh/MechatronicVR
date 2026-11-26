using Ferry.Game;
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
        [SerializeField] private Obstacle2D[] banks;
        [SerializeField, Min(8)] private int cells = 96;
        [SerializeField, Min(0.25f)] private float cellSize = 1.0f;

        private Mesh _mesh;
        private Vector3[] _vertices;
        private Vector3 _lastCenter;
        private float _lastTime = float.NaN;
        private static readonly int Banks = Shader.PropertyToID("_FerryBanks");

        private void Awake()
        {
            Build();
            var shore = new Vector4[3];
            if (banks != null)
            {
                for (int i = 0; i < Mathf.Min(shore.Length, banks.Length); i++)
                {
                    if (banks[i] == null) continue;
                    Vector2 position = banks[i].Position;
                    shore[i] = new Vector4(position.x, position.y, banks[i].Radius, 0f);
                }
            }
            var waterProperties = new MaterialPropertyBlock();
            waterProperties.SetVectorArray(Banks, shore);
            GetComponent<MeshRenderer>().SetPropertyBlock(waterProperties);
        }

        private void LateUpdate()
        {
            Vector3 center = target != null ? target.position : Vector3.zero;
            float snapX = Mathf.Round(center.x / cellSize) * cellSize;
            float snapZ = Mathf.Round(center.z / cellSize) * cellSize;
            var snappedCenter = new Vector3(snapX, 0f, snapZ);
            float t = Time.time;
            if (t == _lastTime && snappedCenter == _lastCenter)
                return;
            _lastCenter = snappedCenter;
            _lastTime = t;
            transform.position = snappedCenter;

            int side = cells + 1;
            float half = cells * cellSize * 0.5f;
            for (int z = 0; z < side; z++)
            {
                float lz = z * cellSize - half;
                float worldZ = snapZ + lz;
                float waveScale = RiverReach.WaveScale(worldZ);
                for (int x = 0; x < side; x++)
                {
                    float lx = x * cellSize - half;
                    float edge = Mathf.Max(Mathf.Abs(lx), Mathf.Abs(lz));
                    float blend = 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(half - 9f, half, edge));
                    float h = WaveField.Height(snapX + lx, worldZ, t, waveScale) * blend;
                    _vertices[z * side + x] = new Vector3(lx, h, lz);
                }
            }

            _mesh.vertices = _vertices;
            _mesh.RecalculateNormals();
        }

        public void SetTarget(Transform newTarget) => target = newTarget;

        private void OnDestroy()
        {
            if (_mesh != null)
                Destroy(_mesh);
        }

        private void Build()
        {
            int side = cells + 1;
            int nearVertices = side * side;
            int edgeVertices = cells * 4;
            _vertices = new Vector3[nearVertices + edgeVertices];
            var triangles = new int[(cells * cells + edgeVertices) * 6];

            float half = cells * cellSize * .5f;
            for (int z = 0, i = 0; z < side; z++)
            {
                for (int x = 0; x < side; x++, i++)
                {
                    _vertices[i] = new Vector3(x * cellSize - half, 0f, z * cellSize - half);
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

            // The outer band reaches beyond the far plane. It shares the shoreward vertices
            // of the wave grid, so there is no seam between near waves and the distant river.
            var boundary = new int[edgeVertices];
            for (int i = 0; i < cells; i++)
            {
                boundary[i] = i;
                boundary[cells + i] = i * side + cells;
                boundary[2 * cells + i] = cells * side + cells - i;
                boundary[3 * cells + i] = (cells - i) * side;
            }
            float expansion = Mathf.Max(1f, 1100f / half);
            for (int i = 0; i < edgeVertices; i++)
            {
                int next = (i + 1) % edgeVertices;
                int outer = nearVertices + i;
                int outerNext = nearVertices + next;
                _vertices[outer] = _vertices[boundary[i]] * expansion;
                int index = (cells * cells + i) * 6;
                triangles[index] = boundary[i]; triangles[index + 1] = boundary[next]; triangles[index + 2] = outer;
                triangles[index + 3] = boundary[next]; triangles[index + 4] = outerNext; triangles[index + 5] = outer;
            }

            _mesh = new Mesh { name = "WaterSurface", indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 };
            _mesh.MarkDynamic();
            _mesh.vertices = _vertices;
            _mesh.triangles = triangles;
            _mesh.RecalculateNormals();
            float width = cells * cellSize * expansion;
            _mesh.bounds = new Bounds(Vector3.zero, new Vector3(width, 2f, width));
            GetComponent<MeshFilter>().sharedMesh = _mesh;
        }
    }
}
