using Ferry.Boat;
using UnityEngine;

namespace Ferry.Game
{
    /// <summary>
    /// Живое поведение пассажиров: мягкое дыхание, взгляды на берег/лодку/фонарь,
    /// реакция опоры при сильной качке и наклон к носовому фонарю во время инцидента.
    /// Не изменяет положение корня и родительскую иерархию.
    /// </summary>
    public class PassengerLife : MonoBehaviour
    {
        [SerializeField] private int passengerIndex;
        [SerializeField] private BoatMotion motion;
        [SerializeField] private BoatBalance balance;
        [SerializeField] private LevelDirector director;

        private static readonly int WalkingId = Animator.StringToHash("Walking");
        private static readonly int SeatedId = Animator.StringToHash("Seated");

        private Animator _animator;
        private BoneOffset _rootOffset;
        private BoneOffset _headOffset;
        private Quaternion _smoothTorso = Quaternion.identity;
        private Quaternion _smoothHead = Quaternion.identity;
        private float _seed;

        private void Start()
        {
            _seed = passengerIndex * 11.7f + 2.3f;
            _animator = GetComponentInChildren<Animator>();
            Transform root = transform.Find("Passenger/Passenger_Rig/Root");
            _rootOffset = new BoneOffset(root);
            _headOffset = new BoneOffset(root != null ? root.Find("Head") : null);
        }

        private void Update()
        {
            if (GameMenu.IsBlocking) return;
            _rootOffset.Revert();
            _headOffset.Revert();
        }

        private void LateUpdate()
        {
            if (GameMenu.IsBlocking || _animator == null) return;
            float dt = Mathf.Min(Time.deltaTime, 0.05f);
            if (dt <= 0f) return;

            bool walking = _animator.GetBool(WalkingId);
            bool seated = _animator.GetBool(SeatedId);
            float t = Time.time;

            float breath = walking ? 0f : Mathf.Sin(t * (1.35f + passengerIndex * 0.12f) + _seed) * 1.6f;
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
                    float swayRoll = balance != null && balance.Active ? -balance.RollBias * 0.42f : 0f;
                    torsoRoll += Mathf.Clamp(swayRoll, -9f, 9f);
                    if (balance != null && balance.Warning)
                    {
                        torsoPitch += 4f;
                        headPitch += 8f;
                        headYaw = Mathf.Sign(balance.RollBias) * 20f;
                    }
                    else
                    {
                        headYaw = Mathf.Sin(t * 0.42f + _seed) * 24f;
                        headPitch = Mathf.Sin(t * 0.65f + _seed * 1.4f) * 5f - 2f;
                    }
                }
            }
            else if (!walking)
            {
                // На причале: оглядываются и провожают глазами приближающуюся лодку.
                headYaw = Mathf.Sin(t * 0.36f + _seed) * 20f;
                if (motion != null && Vector3.Distance(transform.position, motion.transform.position) < 28f)
                {
                    Vector3 toBoat = transform.InverseTransformPoint(motion.transform.position + Vector3.up * 0.6f);
                    float boatYaw = Mathf.Clamp(Mathf.Atan2(toBoat.x, toBoat.z) * Mathf.Rad2Deg, -42f, 42f);
                    headYaw = Mathf.Lerp(headYaw, boatYaw, 0.72f);
                }
            }

            float k = 1f - Mathf.Exp(-5.5f * dt);
            _smoothTorso = Quaternion.Slerp(_smoothTorso, Quaternion.Euler(torsoPitch, 0f, torsoRoll), k);
            _smoothHead = Quaternion.Slerp(_smoothHead, Quaternion.Euler(headPitch, headYaw, 0f), k);

            _rootOffset.Apply(_smoothTorso);
            _headOffset.Apply(_smoothHead);
        }
    }

    /// <summary>
    /// Накладывает поворот поверх позы аниматора без накопления, даже если кривая кости
    /// в клипе статична и аниматор не перезаписывает её каждый кадр.
    /// </summary>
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
