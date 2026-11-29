using UnityEngine;

namespace Ferry.Boat
{
    /// <summary>
    /// Гребля: аниматор гребца играет «Покой» или «Гребля» (чем быстрее лодка, тем чаще гребки),
    /// а вёсла следуют за его руками — каждое весло поворачивается вокруг уключины так,
    /// чтобы рукоять была в кисти. Поэтому вёсла и руки всегда согласованы, в том числе при смене анимаций.
    /// </summary>
    public class OarRowing : MonoBehaviour
    {
        [SerializeField] private BoatController boat;
        [SerializeField] private Animator ferryman;
        [SerializeField] private Transform leftPivot;
        [SerializeField] private Transform rightPivot;

        [Header("Темп гребли")]
        [SerializeField] private float minRate = 0.7f;
        [SerializeField] private float maxRate = 1.6f;
        [SerializeField, Min(0.1f)] private float speedForMaxRate = 3f;
        [SerializeField] private float startThreshold = 0.25f;

        private static readonly int RowingId = Animator.StringToHash("Rowing");
        private static readonly int RowSpeedId = Animator.StringToHash("RowSpeed");

        [Header("Брызги у лопасти")]
        [SerializeField] private Material splashMaterial;
        [SerializeField, Min(0.5f)] private float bladeDistance = 1.55f;
        [SerializeField] private float splashRate = 40f;

        private Transform _handLeft;
        private Transform _handRight;
        private ParticleSystem _splashLeft;
        private ParticleSystem _splashRight;
        private bool _inWaterLeft;
        private bool _inWaterRight;

        private void Start()
        {
            if (splashMaterial != null)
            {
                _splashLeft = CreateSplash("SplashLeft");
                _splashRight = CreateSplash("SplashRight");
            }

            if (ferryman == null)
            {
                return;
            }

            foreach (var t in ferryman.GetComponentsInChildren<Transform>(true))
            {
                if (t.name == "Hand_L") _handLeft = t;
                if (t.name == "Hand_R") _handRight = t;
            }
        }

        private void Update()
        {
            if (boat == null || ferryman == null)
            {
                return;
            }

            float speed = boat.Speed;
            bool rowing = Mathf.Abs(speed) > startThreshold;
            float rate = Mathf.Lerp(minRate, maxRate, Mathf.Clamp01(Mathf.Abs(speed) / speedForMaxRate));

            ferryman.SetBool(RowingId, rowing);
            ferryman.SetFloat(RowSpeedId, speed >= 0f ? rate : -rate);
        }

        // После аниматора: вёсла берут положение из рук.
        private void LateUpdate()
        {
            Follow(rightPivot, _handRight, +1f);
            Follow(leftPivot, _handLeft, -1f);
            Splash(rightPivot, _splashRight, +1f, ref _inWaterRight);
            Splash(leftPivot, _splashLeft, -1f, ref _inWaterLeft);
        }

        private ParticleSystem CreateSplash(string name)
        {
            var go = new GameObject(name);
            go.transform.SetParent(transform, false);
            var ps = go.AddComponent<ParticleSystem>();

            var main = ps.main;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.startLifetime = 1.3f;
            main.startSpeed = 0f;
            main.startSize = new ParticleSystem.MinMaxCurve(0.18f, 0.4f);
            main.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
            main.startColor = new Color(1f, 1f, 1f, 0.55f);
            main.maxParticles = 120;
            main.playOnAwake = false;

            var emission = ps.emission;
            emission.enabled = false;
            var shape = ps.shape;
            shape.enabled = false;

            var size = ps.sizeOverLifetime;
            size.enabled = true;
            size.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(new Keyframe(0f, 0.5f), new Keyframe(1f, 3f)));

            var color = ps.colorOverLifetime;
            color.enabled = true;
            var gradient = new Gradient();
            gradient.SetKeys(
                new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.08f), new GradientAlphaKey(0f, 1f) });
            color.color = gradient;

            var renderer = go.GetComponent<ParticleSystemRenderer>();
            renderer.renderMode = ParticleSystemRenderMode.HorizontalBillboard;
            renderer.sharedMaterial = splashMaterial;
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            return ps;
        }

        /// <summary>Пока лопасть в воде — рождаем расходящиеся круги пены у её центра.</summary>
        private void Splash(Transform pivot, ParticleSystem ps, float side, ref bool inWater)
        {
            if (pivot == null || ps == null)
            {
                return;
            }

            Vector3 outboard = pivot.TransformDirection(new Vector3(side, 0f, 0f));
            Vector3 blade = pivot.position + outboard * bladeDistance;
            float water = Ferry.Water.WaveField.Height(blade.x, blade.z, Time.time);
            bool now = blade.y <= water + 0.12f;

            // Момент входа лопасти в воду — звук плеска и тактильный отклик.
            if (now && !inWater && boat != null)
            {
                float strength = Mathf.Clamp01(Mathf.Abs(boat.Speed) / 3f);
                Ferry.Audio.BoatAudio.Instance?.PlaySplash(blade, strength);
                Ferry.Platform.HapticsBridge.Instance?.PlayOarStroke(side, strength);
            }

            inWater = now;
            if (!now)
            {
                return;
            }

            var emitParams = new ParticleSystem.EmitParams
            {
                position = new Vector3(blade.x, water + 0.05f, blade.z),
                applyShapeToPosition = false,
            };
            int count = Mathf.RoundToInt(splashRate * Time.deltaTime + Random.value);
            ps.Emit(emitParams, count);
        }

        /// <summary>side = +1 для правого борта, −1 для левого: наружу от уключины по оси X лодки.</summary>
        private void Follow(Transform pivot, Transform hand, float side)
        {
            if (pivot == null || hand == null)
            {
                return;
            }

            Transform parent = pivot.parent;
            Vector3 pivotPos = parent.InverseTransformPoint(pivot.position);
            Vector3 handPos = parent.InverseTransformPoint(hand.position);

            Vector3 outboard = pivotPos - handPos;
            if (outboard.sqrMagnitude < 0.0001f)
            {
                return;
            }

            pivot.localRotation = Quaternion.FromToRotation(new Vector3(side, 0f, 0f), outboard.normalized);
        }
    }
}
