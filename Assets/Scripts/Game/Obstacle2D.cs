using System.Collections.Generic;
using UnityEngine;

namespace Ferry.Game
{
    // Круглое препятствие на воде (скала). Лодка отталкивается и теряет скорость.
    public class Obstacle2D : MonoBehaviour
    {
        public static readonly List<Obstacle2D> All = new List<Obstacle2D>();

        [SerializeField, Min(0.1f)] private float radius = 1.5f;
        [SerializeField] private bool useBox;
        [SerializeField] private Vector2 boxCenter;
        [SerializeField] private Vector2 boxHalfExtents;

        private bool _boundsChecked;
        private bool _hasMeshBounds;
        private Vector3 _localCenter;
        private Vector3 _localHalfExtents;
        private float _broadRadius;

        public float Radius => radius;

        public Vector2 Position => new Vector2(transform.position.x, transform.position.z);

        public void ConfigureBox(Vector2 center, Vector2 halfExtents)
        {
            useBox = true;
            boxCenter = center;
            boxHalfExtents = halfExtents;
            _boundsChecked = false;
        }

        public void SetRadius(float r)
        {
            radius = Mathf.Max(0.1f, r);
            _boundsChecked = false;
        }

        public bool ResolveCirclePush(Vector2 worldCenter, float circleRadius, out Vector2 push)
        {
            if (useBox)
            {
                return ResolveBoxPush(worldCenter, circleRadius, out push);
            }

            Vector2 d = worldCenter - Position;
            float dist = d.magnitude;
            float min = radius + circleRadius;
            if (dist < min)
            {
                Vector2 n = dist > 0.001f ? d / dist : Vector2.right;
                push = n * (min - dist);
                return true;
            }

            push = Vector2.zero;
            return false;
        }

        private bool ResolveBoxPush(Vector2 worldCenter, float circleRadius, out Vector2 push)
        {
            Vector3 lossy = transform.lossyScale;
            float sx = Mathf.Max(0.01f, Mathf.Abs(lossy.x));
            float sz = Mathf.Max(0.01f, Mathf.Abs(lossy.z));
            float rx = circleRadius / sx;
            float rz = circleRadius / sz;

            Vector3 local = transform.InverseTransformPoint(new Vector3(worldCenter.x, 0f, worldCenter.y));
            float dx = local.x - boxCenter.x;
            float dz = local.z - boxCenter.y;
            float hx = boxHalfExtents.x;
            float hz = boxHalfExtents.y;

            if (Mathf.Abs(dx) > hx || Mathf.Abs(dz) > hz)
            {
                float cx = Mathf.Clamp(dx, -hx, hx);
                float cz = Mathf.Clamp(dz, -hz, hz);
                float ox = dx - cx;
                float oz = dz - cz;
                float nx = ox / rx;
                float nz = oz / rz;
                float nSq = nx * nx + nz * nz;
                if (nSq >= 1f)
                {
                    push = Vector2.zero;
                    return false;
                }

                float nLen = nSq > 1e-6f ? Mathf.Sqrt(nSq) : 1f;
                Vector3 localPush = new Vector3((nx / nLen) * rx - ox, 0f, (nz / nLen) * rz - oz);
                Vector3 worldPush = transform.TransformVector(localPush);
                push = new Vector2(worldPush.x, worldPush.z);
                return push.sqrMagnitude > 1e-8f;
            }

            float penLeft = (hx + dx) * sx;
            float penRight = (hx - dx) * sx;
            float penBack = (hz + dz) * sz;
            float penFront = (hz - dz) * sz;
            float minPen = Mathf.Min(Mathf.Min(penLeft, penRight), Mathf.Min(penBack, penFront));

            Vector3 escapeLocal;
            if (Mathf.Approximately(minPen, penLeft))
                escapeLocal = new Vector3(-hx - rx - dx, 0f, 0f);
            else if (Mathf.Approximately(minPen, penRight))
                escapeLocal = new Vector3(hx + rx - dx, 0f, 0f);
            else if (Mathf.Approximately(minPen, penBack))
                escapeLocal = new Vector3(0f, 0f, -hz - rz - dz);
            else
                escapeLocal = new Vector3(0f, 0f, hz + rz - dz);

            Vector3 wp = transform.TransformVector(escapeLocal);
            push = new Vector2(wp.x, wp.z);
            return true;
        }

        public bool IntersectsSegmentXZ(Vector3 worldA, Vector3 worldB, float margin)
        {
            if (useBox)
            {
                Vector3 lossy = transform.lossyScale;
                float sx = Mathf.Max(0.01f, Mathf.Abs(lossy.x));
                float sz = Mathf.Max(0.01f, Mathf.Abs(lossy.z));
                float hx = boxHalfExtents.x + margin / sx;
                float hz = boxHalfExtents.y + margin / sz;
                Vector3 la = transform.InverseTransformPoint(worldA);
                Vector3 lb = transform.InverseTransformPoint(worldB);
                for (int i = 0; i <= 6; i++)
                {
                    float t = i / 6f;
                    float dx = Mathf.Lerp(la.x, lb.x, t) - boxCenter.x;
                    float dz = Mathf.Lerp(la.z, lb.z, t) - boxCenter.y;
                    if (Mathf.Abs(dx) <= hx && Mathf.Abs(dz) <= hz)
                    {
                        return true;
                    }
                }
                return false;
            }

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

            if (_hasMeshBounds && _localHalfExtents.x <= 18f && _localHalfExtents.z <= 18f)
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

        public bool TryGetPushAwayFromSegment(Vector3 worldA, Vector3 worldB, float margin, out Vector3 pushAwayWorld, out Vector3 contactWorld)
        {
            pushAwayWorld = Vector3.zero;
            contactWorld = Vector3.zero;
            if (!IntersectsSegmentXZ(worldA, worldB, margin))
            {
                return false;
            }

            Vector2 bestSample = new Vector2((worldA.x + worldB.x) * 0.5f, (worldA.z + worldB.z) * 0.5f);
            float bestDistSq = float.MaxValue;
            Vector2 obsCenter = useBox
                ? new Vector2(transform.TransformPoint(new Vector3(boxCenter.x, 0f, boxCenter.y)).x, transform.TransformPoint(new Vector3(boxCenter.x, 0f, boxCenter.y)).z)
                : Position;

            for (int i = 0; i <= 4; i++)
            {
                float t = i / 4f;
                Vector2 sample = new Vector2(Mathf.Lerp(worldA.x, worldB.x, t), Mathf.Lerp(worldA.z, worldB.z, t));
                float dSq = (sample - obsCenter).sqrMagnitude;
                if (dSq < bestDistSq)
                {
                    bestDistSq = dSq;
                    bestSample = sample;
                }
            }

            contactWorld = new Vector3(bestSample.x, worldA.y, bestSample.y);
            if (ResolveCirclePush(bestSample, Mathf.Max(0.45f, margin + 0.35f), out Vector2 resolvedPush) && resolvedPush.sqrMagnitude > 1e-6f)
            {
                pushAwayWorld = new Vector3(resolvedPush.x, 0f, resolvedPush.y).normalized;
                return true;
            }

            Vector2 away2 = new Vector2(worldA.x, worldA.z) - obsCenter;
            if (away2.sqrMagnitude < 1e-5f) away2 = new Vector2(worldA.x - worldB.x, worldA.z - worldB.z);
            if (away2.sqrMagnitude < 1e-5f) away2 = Vector2.right;
            away2.Normalize();
            pushAwayWorld = new Vector3(away2.x, 0f, away2.y);
            return true;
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
            if (useBox)
            {
                Gizmos.matrix = transform.localToWorldMatrix;
                Gizmos.DrawWireCube(new Vector3(boxCenter.x, 0.3f, boxCenter.y), new Vector3(boxHalfExtents.x * 2f, 1.2f, boxHalfExtents.y * 2f));
                Gizmos.matrix = Matrix4x4.identity;
            }
            else
            {
                Gizmos.DrawWireSphere(transform.position, radius);
            }
        }
    }
}
