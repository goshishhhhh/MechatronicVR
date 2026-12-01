using System.Collections.Generic;
using UnityEngine;

namespace Ferry.Game
{
    // Круглое препятствие на воде (скала). Лодка отталкивается и теряет скорость.
    public class Obstacle2D : MonoBehaviour
    {
        public static readonly List<Obstacle2D> All = new List<Obstacle2D>();

        [SerializeField, Min(0.1f)] private float radius = 1.5f;

        private bool _boundsChecked;
        private bool _hasMeshBounds;
        private Vector3 _localCenter;
        private Vector3 _localHalfExtents;
        private float _broadRadius;

        public float Radius => radius;

        public Vector2 Position => new Vector2(transform.position.x, transform.position.z);

        public bool IntersectsSegmentXZ(Vector3 worldA, Vector3 worldB, float margin)
        {
            EnsureBounds();
            Vector2 a2 = new Vector2(worldA.x, worldA.z);
            Vector2 b2 = new Vector2(worldB.x, worldB.z);
            Vector2 ab = b2 - a2;
            float abSq = ab.sqrMagnitude;
            float segLen = Mathf.Sqrt(abSq);
            float maxR = Mathf.Max(radius, _broadRadius) + margin + segLen;
            Vector2 center2 = Position;
            if ((center2 - a2).sqrMagnitude > maxR * maxR)
            {
                return false;
            }

            if (_hasMeshBounds)
            {
                Vector3 lossy = transform.lossyScale;
                float sx = Mathf.Max(0.01f, Mathf.Abs(lossy.x));
                float sz = Mathf.Max(0.01f, Mathf.Abs(lossy.z));
                float rx = Mathf.Max(0.15f, _localHalfExtents.x * 0.88f) + margin / sx;
                float rz = Mathf.Max(0.15f, _localHalfExtents.z * 0.88f) + margin / sz;
                float invRxSq = 1f / (rx * rx);
                float invRzSq = 1f / (rz * rz);

                Vector3 la = transform.InverseTransformPoint(worldA);
                Vector3 lb = transform.InverseTransformPoint(worldB);
                for (int i = 0; i <= 6; i++)
                {
                    float t = i / 6f;
                    float dx = Mathf.Lerp(la.x, lb.x, t) - _localCenter.x;
                    float dz = Mathf.Lerp(la.z, lb.z, t) - _localCenter.z;
                    if (dx * dx * invRxSq + dz * dz * invRzSq <= 1f)
                    {
                        return true;
                    }
                }
                return false;
            }

            float proj = abSq > 0.0001f ? Mathf.Clamp01(Vector2.Dot(center2 - a2, ab) / abSq) : 0f;
            Vector2 closest = a2 + ab * proj;
            float limit = radius + margin;
            return (center2 - closest).sqrMagnitude < limit * limit;
        }

        private void EnsureBounds()
        {
            if (_boundsChecked) return;
            _boundsChecked = true;
            _broadRadius = radius;

            var filters = GetComponentsInChildren<MeshFilter>(false);
            float bestArea = 0f;
            for (int i = 0; i < filters.Length; i++)
            {
                MeshFilter mf = filters[i];
                if (mf == null || mf.sharedMesh == null) continue;
                Bounds mb = mf.sharedMesh.bounds;
                Bounds local = TransformMeshBounds(mf.transform, mb);
                float area = local.extents.x * local.extents.z;
                if (area > bestArea)
                {
                    bestArea = area;
                    _hasMeshBounds = true;
                    _localCenter = local.center;
                    _localHalfExtents = local.extents;
                }
            }

            if (_hasMeshBounds)
            {
                Vector3 s = transform.lossyScale;
                _broadRadius = Mathf.Sqrt(
                    Mathf.Pow(_localHalfExtents.x * Mathf.Abs(s.x), 2f) +
                    Mathf.Pow(_localHalfExtents.z * Mathf.Abs(s.z), 2f)) + _localCenter.magnitude;
            }
        }

        private Bounds TransformMeshBounds(Transform meshTransform, Bounds meshBounds)
        {
            if (meshTransform == transform) return meshBounds;
            Vector3 c = meshBounds.center;
            Vector3 e = meshBounds.extents;
            Bounds result = new Bounds(transform.InverseTransformPoint(meshTransform.TransformPoint(c)), Vector3.zero);
            for (int x = -1; x <= 1; x += 2)
            for (int y = -1; y <= 1; y += 2)
            for (int z = -1; z <= 1; z += 2)
            {
                Vector3 corner = new Vector3(c.x + e.x * x, c.y + e.y * y, c.z + e.z * z);
                result.Encapsulate(transform.InverseTransformPoint(meshTransform.TransformPoint(corner)));
            }
            return result;
        }

        private void OnEnable() => All.Add(this);

        private void OnDisable() => All.Remove(this);

        private void OnDrawGizmosSelected()
        {
            Gizmos.color = Color.red;
            Gizmos.DrawWireSphere(transform.position, radius);
        }
    }
}
