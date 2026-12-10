using System.Collections.Generic;
using Ferry.Boat;
using UnityEngine;

namespace Ferry.Game
{
    // Живое поведение пассажиров: естественные паузы взгляда на ориентиры и паромщика,
    // реакция на качку и удары, приветственный поклон на причале и наклон к фонарю.
    public class PassengerLife : MonoBehaviour
    {
        [SerializeField] private int passengerIndex;
        public int PassengerIndex => passengerIndex;
        [SerializeField] private BoatMotion motion;
        [SerializeField] private BoatBalance balance;
        [SerializeField] private LevelDirector director;

        private static readonly int WalkingId = Animator.StringToHash("Walking");
        private static readonly int SeatedId = Animator.StringToHash("Seated");
        private static readonly string[] LandmarkPrefixes = { "Windmill", "OldBridge", "Boathouse", "Campfire", "Waterfall", "Lighthouse", "SunkenHut", "DriftLog" };

        private Animator _animator;
        private BoatCollision _collision;
        private readonly List<Transform> _landmarks = new List<Transform>();
        private BoneOffset _rootOffset;
        private BoneOffset _headOffset;
        private Quaternion _smoothTorso = Quaternion.identity;
        private Quaternion _smoothHead = Quaternion.identity;
        private float _seed;
        private int _knownHits;
        private float _flinchUntil = -10f;
        private float _nextGazeChange;
        private Transform _gazeTarget;
        private float _gazeFixedYaw;
        private float _gazeFixedPitch;

        private void Start()
        {
            _seed = passengerIndex * 11.7f + 2.3f;
            _animator = GetComponentInChildren<Animator>();
            _collision = motion != null ? motion.GetComponent<BoatCollision>() : FindAnyObjectByType<BoatCollision>();
            if (_collision != null) _knownHits = _collision.Hits;

            Transform root = transform.Find("Passenger/Passenger_Rig/Root");
            _rootOffset = new BoneOffset(root);
            _headOffset = new BoneOffset(root != null ? root.Find("Head") : null);

            CacheLandmarks();
            _nextGazeChange = Time.time + 1.2f + passengerIndex * 0.9f;
        }

        private void CacheLandmarks()
        {
            _landmarks.Clear();
            var all = FindObjectsByType<Transform>();
            for (int i = 0; i < all.Length; i++)
            {
                Transform tr = all[i];
                if (tr == null) continue;
                for (int p = 0; p < LandmarkPrefixes.Length; p++)
                {
                    if (tr.name.StartsWith(LandmarkPrefixes[p]))
                    {
                        _landmarks.Add(tr);
                        break;
                    }
                }
            }
        }

        private void Update()
        {
            if (GameMenu.IsBlocking) return;
            _rootOffset.Revert();
            _headOffset.Revert();

            if (_collision != null && _collision.Hits != _knownHits)
            {
                _knownHits = _collision.Hits;
                _flinchUntil = Time.time + 0.7f;
            }
        }

        private void LateUpdate()
        {
            if (GameMenu.IsBlocking || _animator == null) return;
            float dt = Mathf.Min(Time.deltaTime, 0.05f);
            if (dt <= 0f) return;

            bool walking = _animator.GetBool(WalkingId);
            bool seated = _animator.GetBool(SeatedId);
            float t = Time.time;

            float breath = walking ? 0f : Mathf.Sin(t * (1.35f + passengerIndex * 0.12f) + _seed) * 1.5f;
            float torsoPitch = breath;
            float torsoRoll = 0f;
            float headYaw = 0f;
            float headPitch = 0f;

            if (seated)
            {
                bool relightPose = passengerIndex == 0 && director != null && director.IsIncidentActive;
                if (relightPose)
                {
                    torsoPitch += 14f;
                    torsoRoll += -5f;
                    headPitch += 16f;
                    headYaw += -8f;
                }
                else
                {
                    if (motion != null)
                    {
                        torsoRoll += Mathf.Clamp(-motion.RollDeg * 0.38f, -8f, 8f);
                        torsoPitch += Mathf.Clamp(-motion.PitchDeg * 0.28f, -5f, 5f);
                    }
                    if (balance != null && balance.Active)
                    {
                        torsoRoll += Mathf.Clamp(-balance.RollBias * 0.42f, -9f, 9f);
                    }

                    if (t < _flinchUntil)
                    {
                        float kFlinch = Mathf.Sin(Mathf.Clamp01((_flinchUntil - t) / 0.7f) * Mathf.PI);
                        torsoPitch += 8f * kFlinch;
                        headPitch += 7f * kFlinch;
                    }

                    if (director != null && director.LastSpeakerIndex == passengerIndex && t - director.LastRemarkTime < 3.0f)
                    {
                        Transform cam = Camera.main != null ? Camera.main.transform : null;
                        if (cam != null)
                        {
                            AimHeadAt(cam.position, ref headYaw, ref headPitch, -55f, 55f);
                            headPitch += Mathf.Sin((t - director.LastRemarkTime) * 5.2f) * 3.5f;
                        }
                    }
                    else
                    {
                        UpdateDwellGaze(t, ref headYaw, ref headPitch);
                    }
                }
            }
            else if (!walking)
            {
                // На причале: периодический взгляд на берег, при подходе лодки - приветственный кивок и лёгкий наклон вперёд.
                float dist = motion != null ? Vector3.Distance(transform.position, motion.transform.position) : 99f;
                if (dist < 22f && motion != null)
                {
                    AimHeadAt(motion.transform.position + Vector3.up * 0.9f, ref headYaw, ref headPitch, -45f, 45f);
                    float phase = Mathf.Repeat(t + passengerIndex * 2.4f, 4.5f);
                    if (phase < 1.2f)
                    {
                        float nod = Mathf.Sin(phase / 1.2f * Mathf.PI);
                        torsoPitch += 6.5f * nod;
                        headPitch += 11f * nod;
                    }
                    else
                    {
                        torsoPitch += 3.2f;
                    }
                }
                else
                {
                    UpdateDwellGaze(t, ref headYaw, ref headPitch);
                }
            }

            float k = 1f - Mathf.Exp(-5.2f * dt);
            _smoothTorso = Quaternion.Slerp(_smoothTorso, Quaternion.Euler(torsoPitch, 0f, torsoRoll), k);
            _smoothHead = Quaternion.Slerp(_smoothHead, Quaternion.Euler(headPitch, headYaw, 0f), k);

            _rootOffset.Apply(_smoothTorso);
            _headOffset.Apply(_smoothHead);
        }

        private void UpdateDwellGaze(float t, ref float headYaw, ref float headPitch)
        {
            if (t >= _nextGazeChange)
            {
                _nextGazeChange = t + Random.Range(2.4f, 5.0f);
                _gazeTarget = PickNearbyTarget();
                if (_gazeTarget == null)
                {
                    float dir = Random.value < 0.5f ? -1f : 1f;
                    _gazeFixedYaw = dir * Random.Range(18f, 46f);
                    _gazeFixedPitch = Random.Range(-5f, 4f);
                }
            }

            if (_gazeTarget != null)
            {
                AimHeadAt(_gazeTarget.position + Vector3.up * 1.4f, ref headYaw, ref headPitch, -48f, 48f);
            }
            else
            {
                headYaw = _gazeFixedYaw;
                headPitch = _gazeFixedPitch;
            }

            headYaw += Mathf.Sin(t * 0.7f + _seed) * 1.8f;
            headPitch += Mathf.Cos(t * 0.55f + _seed) * 1.2f;
        }

        private Transform PickNearbyTarget()
        {
            if (Random.value < 0.25f && Camera.main != null)
            {
                return Camera.main.transform;
            }

            Transform best = null;
            float bestDist = 45f * 45f;
            Vector3 me = transform.position;
            for (int i = 0; i < _landmarks.Count; i++)
            {
                Transform lm = _landmarks[i];
                if (lm == null) continue;
                float sq = (lm.position - me).sqrMagnitude;
                if (sq < bestDist && Random.value < 0.55f)
                {
                    bestDist = sq;
                    best = lm;
                }
            }
            return best;
        }

        private void AimHeadAt(Vector3 worldPos, ref float headYaw, ref float headPitch, float minYaw, float maxYaw)
        {
            Vector3 local = transform.InverseTransformPoint(worldPos);
            headYaw = Mathf.Clamp(Mathf.Atan2(local.x, Mathf.Max(0.2f, local.z)) * Mathf.Rad2Deg, minYaw, maxYaw);
            float flat = Mathf.Sqrt(local.x * local.x + local.z * local.z);
            headPitch = Mathf.Clamp(-Mathf.Atan2(local.y - 1.45f, Mathf.Max(0.4f, flat)) * Mathf.Rad2Deg, -14f, 16f);
        }
    }

    // Накладывает поворот поверх позы аниматора без накопления, даже если кривая кости
    // в клипе статична и аниматор не перезаписывает её каждый кадр.
    public sealed class BoneOffset
    {
        private readonly Transform _bone;
        private Quaternion _before;
        private Quaternion _after;
        private bool _applied;

        public BoneOffset(Transform bone) => _bone = bone;

        public void Revert()
        {
            if (_bone == null || !_applied) return;
            if (Quaternion.Angle(_bone.localRotation, _after) < 0.05f)
            {
                _bone.localRotation = _before;
            }
            _applied = false;
        }

        public void Apply(Quaternion offset)
        {
            if (_bone == null) return;
            Revert();
            _before = _bone.localRotation;
            _after = _before * offset;
            _bone.localRotation = _after;
            _applied = true;
        }
    }
}
