using System.Collections.Generic;
using Ferry.Audio;
using Ferry.Water;
using UnityEngine;

namespace Ferry.Game
{
    // Ночная фауна реки: редкие всплески рыбы на открытой воде, стаи птиц/летучих мышей
    // над мостом и мельницей, далёкое уханье совы и мотыльки у зажжённого носового фонаря.
    public class RiverWildlife : MonoBehaviour
    {
        [SerializeField] private Transform boat;
        [SerializeField] private Transform bowLantern;
        [SerializeField] private Material splashMaterial;
        [SerializeField] private Material glowMaterial;

        private struct BatUnit
        {
            public Transform Root;
            public Transform LeftWing;
            public Transform RightWing;
            public Vector3 Center;
            public float Radius;
            public float Speed;
            public float Phase;
            public float BaseY;
        }

        private readonly List<BatUnit> _bats = new List<BatUnit>();
        private Mesh _fishMesh;
        private Mesh _wingMesh;
        private Material _fishMat;
        private Material _batMat;
        private Texture2D _fishTex;
        private Texture2D _batTex;

        private Transform _fish;
        private ParticleSystem _fishRings;
        private float _nextFishTime;
        private bool _fishJumping;
        private float _fishStart;
        private float _fishDur;
        private float _fishHeight;
        private Vector3 _fishP0;
        private Vector3 _fishP1;

        private float _nextOwlTime;
        private ParticleSystem _moths;
        private ParticleSystem.EmissionModule _mothEmission;

        private void Start()
        {
            BuildMeshesAndMaterials();
            BuildBats();

            if (splashMaterial != null)
            {
                _fishRings = CreateRingSystem();
            }

            var fishGo = new GameObject("RiverFish");
            fishGo.transform.SetParent(transform, false);
            var mf = fishGo.AddComponent<MeshFilter>();
            mf.sharedMesh = _fishMesh;
            var mr = fishGo.AddComponent<MeshRenderer>();
            mr.sharedMaterial = _fishMat;
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            fishGo.SetActive(false);
            _fish = fishGo.transform;

            if (bowLantern != null && glowMaterial != null)
            {
                _moths = CreateLanternMoths(bowLantern);
                _mothEmission = _moths.emission;
            }

            _nextFishTime = Time.time + Random.Range(8f, 15f);
            _nextOwlTime = Time.time + Random.Range(14f, 28f);
        }

        private void OnDestroy()
        {
            if (_fishMesh != null) Destroy(_fishMesh);
            if (_wingMesh != null) Destroy(_wingMesh);
            if (_fishMat != null) Destroy(_fishMat);
            if (_batMat != null) Destroy(_batMat);
            if (_fishTex != null) Destroy(_fishTex);
            if (_batTex != null) Destroy(_batTex);
        }

        private void Update()
        {
            if (GameMenu.IsBlocking) return;
            float t = Time.time;

            UpdateBats(t);
            UpdateFish(t);
            UpdateOwl(t);
            UpdateLanternMoths();
        }

        private void UpdateBats(float t)
        {
            for (int i = 0; i < _bats.Count; i++)
            {
                BatUnit b = _bats[i];
                if (b.Root == null) continue;
                float ang = t * b.Speed + b.Phase;
                float r = b.Radius + Mathf.Sin(ang * 2f) * 1.6f;
                Vector3 pos = b.Center + new Vector3(Mathf.Cos(ang) * r, b.BaseY + Mathf.Sin(ang * 3f + b.Phase) * 0.7f, Mathf.Sin(ang) * r);
                Vector3 vel = new Vector3(-Mathf.Sin(ang), 0f, Mathf.Cos(ang));
                b.Root.SetPositionAndRotation(pos, Quaternion.LookRotation(vel, Vector3.up) * Quaternion.Euler(0f, 0f, -14f));

                float flap = Mathf.Sin(t * 11.5f + b.Phase * 4f) * 34f;
                b.LeftWing.localRotation = Quaternion.Euler(0f, 0f, flap);
                b.RightWing.localRotation = Quaternion.Euler(0f, 0f, -flap);
            }
        }

        private void UpdateFish(float t)
        {
            if (boat == null || _fish == null) return;

            if (!_fishJumping && t >= _nextFishTime)
            {
                _nextFishTime = t + Random.Range(10f, 19f);
                TryLaunchFish(t);
            }
            if (!_fishJumping) return;

            float u = (t - _fishStart) / _fishDur;
            if (u >= 1f)
            {
                _fishJumping = false;
                _fish.gameObject.SetActive(false);
                EmitRing(_fishP1, 4);
                BoatAudio.Instance?.PlayFishSplash(_fishP1);
                return;
            }

            Vector3 pos = Vector3.Lerp(_fishP0, _fishP1, u);
            float waterY = WaveField.Height(pos.x, pos.z, t);
            float arcY = 4f * _fishHeight * u * (1f - u);
            pos.y = waterY + arcY - 0.04f;

            Vector3 horiz = (_fishP1 - _fishP0) / _fishDur;
            float vy = 4f * _fishHeight * (1f - 2f * u) / _fishDur;
            Vector3 vel = new Vector3(horiz.x, vy, horiz.z);
            _fish.position = pos;
            if (vel.sqrMagnitude > 0.01f) _fish.rotation = Quaternion.LookRotation(vel);
        }

        private void TryLaunchFish(float t)
        {
            Vector3 fwd = new Vector3(boat.forward.x, 0f, boat.forward.z).normalized;
            if (fwd.sqrMagnitude < 0.01f) fwd = Vector3.forward;

            for (int attempt = 0; attempt < 6; attempt++)
            {
                float side = Random.value < 0.5f ? -1f : 1f;
                float ang = side * Random.Range(22f, 75f);
                Vector3 dir = Quaternion.Euler(0f, ang, 0f) * fwd;
                float dist = Random.Range(7.5f, 17f);
                Vector3 p0 = boat.position + dir * dist;
                p0.y = WaveField.Height(p0.x, p0.z, t);
                Vector3 p1 = p0 + Quaternion.Euler(0f, Random.Range(-35f, 35f), 0f) * dir * Random.Range(0.75f, 1.25f);
                p1.y = WaveField.Height(p1.x, p1.z, t + 0.55f);

                if (IsOpenWater(p0, 2.2f) && IsOpenWater(p1, 2.2f))
                {
                    _fishP0 = p0;
                    _fishP1 = p1;
                    _fishStart = t;
                    _fishDur = Random.Range(0.48f, 0.62f);
                    _fishHeight = Random.Range(0.35f, 0.55f);
                    _fishJumping = true;
                    _fish.gameObject.SetActive(true);
                    EmitRing(p0, 3);
                    BoatAudio.Instance?.PlayFishSplash(p0);
                    return;
                }
            }
        }

        private static bool IsOpenWater(Vector3 worldPos, float clearance)
        {
            var obs = Obstacle2D.All;
            for (int i = 0; i < obs.Count; i++)
            {
                if (obs[i] != null && obs[i].IntersectsSegmentXZ(worldPos, worldPos, clearance))
                {
                    return false;
                }
            }
            return true;
        }

        private void UpdateOwl(float t)
        {
            if (boat == null || t < _nextOwlTime) return;
            _nextOwlTime = t + Random.Range(24f, 44f);
            if (boat.position.z < 165f && !GameSettings.Windy)
            {
                float side = Random.value < 0.5f ? -24f : 24f;
                Vector3 pos = boat.position + new Vector3(side, 7f, Random.Range(-8f, 14f));
                BoatAudio.Instance?.PlayDistantOwl(pos);
            }
        }

        private void UpdateLanternMoths()
        {
            if (_moths == null || bowLantern == null) return;
            _mothEmission.rateOverTime = bowLantern.gameObject.activeInHierarchy ? 2.2f : 0f;
        }

        private void EmitRing(Vector3 pos, int count)
        {
            if (_fishRings == null) return;
            float wy = WaveField.Height(pos.x, pos.z, Time.time);
            var ep = new ParticleSystem.EmitParams
            {
                position = new Vector3(pos.x, wy + 0.05f, pos.z),
                applyShapeToPosition = false
            };
            _fishRings.Emit(ep, count);
        }

        private void BuildMeshesAndMaterials()
        {
            Shader lit = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
            _fishTex = MakePixelTex(new Color(0.50f, 0.60f, 0.72f), new Color(0.74f, 0.84f, 0.92f), 19);
            _batTex = MakePixelTex(new Color(0.05f, 0.06f, 0.08f), new Color(0.11f, 0.13f, 0.17f), 37);

            _fishMat = new Material(lit);
            _fishMat.color = Color.white;
            if (_fishMat.HasProperty("_BaseMap")) _fishMat.SetTexture("_BaseMap", _fishTex);
            if (_fishMat.HasProperty("_MainTex")) _fishMat.SetTexture("_MainTex", _fishTex);
            if (_fishMat.HasProperty("_Smoothness")) _fishMat.SetFloat("_Smoothness", 0.28f);

            _batMat = new Material(lit);
            _batMat.color = Color.white;
            if (_batMat.HasProperty("_BaseMap")) _batMat.SetTexture("_BaseMap", _batTex);
            if (_batMat.HasProperty("_MainTex")) _batMat.SetTexture("_MainTex", _batTex);
            if (_batMat.HasProperty("_Smoothness")) _batMat.SetFloat("_Smoothness", 0.1f);

            // Простой низкополигональный ромб-рыба.
            _fishMesh = new Mesh { name = "ProcFishMesh" };
            _fishMesh.vertices = new[]
            {
                new Vector3(0f, 0f, 0.16f),
                new Vector3(0f, 0.055f, 0.02f),
                new Vector3(0f, -0.045f, 0.02f),
                new Vector3(0.036f, 0f, 0.02f),
                new Vector3(-0.036f, 0f, 0.02f),
                new Vector3(0f, 0f, -0.14f),
                new Vector3(0f, 0.045f, -0.19f),
                new Vector3(0f, -0.045f, -0.19f)
            };
            _fishMesh.triangles = new[]
            {
                0,1,3, 0,4,1, 0,3,2, 0,2,4,
                1,5,3, 4,5,1, 3,5,2, 2,5,4,
                5,6,7, 5,7,6
            };
            _fishMesh.RecalculateNormals();

            // Плоское угловатое крыло для летучей мыши (вытянуто вдоль +X от шарнира).
            _wingMesh = new Mesh { name = "ProcWingMesh" };
            _wingMesh.vertices = new[]
            {
                new Vector3(0f, 0f, 0.06f),
                new Vector3(0.24f, 0f, 0.03f),
                new Vector3(0.14f, 0f, -0.07f),
                new Vector3(0f, 0f, -0.04f)
            };
            _wingMesh.triangles = new[] { 0, 1, 2, 0, 2, 3, 0, 2, 1, 0, 3, 2 };
            _wingMesh.RecalculateNormals();
        }

        private static Texture2D MakePixelTex(Color dark, Color light, int seed)
        {
            const int n = 16;
            var tex = new Texture2D(n, n, TextureFormat.RGBA32, false)
            {
                filterMode = FilterMode.Point,
                wrapMode = TextureWrapMode.Repeat
            };
            for (int y = 0; y < n; y++)
            {
                for (int x = 0; x < n; x++)
                {
                    int h = ((x * 73856093) ^ (y * 19349663) ^ (seed * 83492791)) & 255;
                    tex.SetPixel(x, y, Color.Lerp(dark, light, h > 130 ? 0.85f : h > 60 ? 0.45f : 0.10f));
                }
            }
            tex.Apply();
            return tex;
        }

        private void BuildBats()
        {
            Vector3[] centers =
            {
                new Vector3(-2f, 0f, 84f),
                new Vector3(-16f, 0f, 225f),
                new Vector3(-26f, 0f, 345f),
                new Vector3(-10f, 0f, 435f)
            };
            for (int f = 0; f < centers.Length; f++)
            {
                for (int i = 0; i < 3; i++)
                {
                    var root = new GameObject($"NightBird_{f}_{i}").transform;
                    root.SetParent(transform, false);

                    Transform lw = CreateWing(root, "WingL", -1f);
                    Transform rw = CreateWing(root, "WingR", 1f);
                    _bats.Add(new BatUnit
                    {
                        Root = root,
                        LeftWing = lw,
                        RightWing = rw,
                        Center = centers[f] + new Vector3((i - 1) * 2.5f, 0f, i * 1.8f),
                        Radius = 5.5f + i * 1.4f,
                        Speed = (f % 2 == 0 ? 0.52f : -0.48f) + i * 0.06f,
                        Phase = i * 2.1f + f * 1.3f,
                        BaseY = 4.8f + i * 1.1f
                    });
                }
            }
        }

        private Transform CreateWing(Transform parent, string name, float xSign)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localScale = new Vector3(xSign, 1f, 1f);
            var mf = go.AddComponent<MeshFilter>();
            mf.sharedMesh = _wingMesh;
            var mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = _batMat;
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            return go.transform;
        }

        private ParticleSystem CreateRingSystem()
        {
            var go = new GameObject("FishSplashRings");
            go.transform.SetParent(transform, false);
            var ps = go.AddComponent<ParticleSystem>();
            var main = ps.main;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.startLifetime = 1.4f;
            main.startSpeed = 0f;
            main.startSize = new ParticleSystem.MinMaxCurve(0.24f, 0.45f);
            main.startColor = new Color(1f, 1f, 1f, 0.55f);
            main.maxParticles = 40;
            main.playOnAwake = false;

            var emission = ps.emission;
            emission.enabled = false;
            var shape = ps.shape;
            shape.enabled = false;

            var size = ps.sizeOverLifetime;
            size.enabled = true;
            size.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 0.5f, 1f, 3.2f));

            var color = ps.colorOverLifetime;
            color.enabled = true;
            var grad = new Gradient();
            grad.SetKeys(
                new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(0.9f, 0.1f), new GradientAlphaKey(0f, 1f) });
            color.color = grad;

            var r = go.GetComponent<ParticleSystemRenderer>();
            r.renderMode = ParticleSystemRenderMode.HorizontalBillboard;
            r.sharedMaterial = splashMaterial;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            r.receiveShadows = false;
            return ps;
        }

        private ParticleSystem CreateLanternMoths(Transform lanternTransform)
        {
            var go = new GameObject("LanternMoths");
            go.transform.SetParent(lanternTransform, false);
            go.transform.localPosition = Vector3.zero;
            var ps = go.AddComponent<ParticleSystem>();

            var main = ps.main;
            main.simulationSpace = ParticleSystemSimulationSpace.Local;
            main.startLifetime = new ParticleSystem.MinMaxCurve(1.6f, 2.8f);
            main.startSpeed = 0.08f;
            main.startSize = new ParticleSystem.MinMaxCurve(0.025f, 0.045f);
            main.startColor = new Color(1f, 0.88f, 0.58f, 0.9f);
            main.maxParticles = 5;
            main.playOnAwake = true;

            var emission = ps.emission;
            emission.rateOverTime = 2.2f;

            var shape = ps.shape;
            shape.shapeType = ParticleSystemShapeType.Sphere;
            shape.radius = 0.34f;

            var noise = ps.noise;
            noise.enabled = true;
            noise.strength = 0.25f;
            noise.frequency = 1.6f;

            var color = ps.colorOverLifetime;
            color.enabled = true;
            var grad = new Gradient();
            grad.SetKeys(
                new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.25f), new GradientAlphaKey(0f, 1f) });
            color.color = grad;

            var r = go.GetComponent<ParticleSystemRenderer>();
            r.renderMode = ParticleSystemRenderMode.Billboard;
            r.sharedMaterial = glowMaterial;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            r.receiveShadows = false;
            return ps;
        }
    }
}
