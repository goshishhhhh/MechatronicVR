using Ferry.Game;
using UnityEngine;

namespace Ferry.Boat
{
    // Гребля: аниматор гребца играет «Покой» или «Гребля» (чем быстрее лодка, тем чаще гребки),
    // а вёсла следуют за его руками с проворотом лопасти (feathering) и акцентом при развороте.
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
        [SerializeField, Min(0.5f)] private float bladeDistance = 1.50f;
        [SerializeField] private float splashRate = 40f;

        [Header("Хват вёсел в VR")]
        [SerializeField, Min(0.15f)] private float vrGrabRadius = 0.48f;

        private Transform _handLeft;
        private Transform _handRight;
        private Ferry.XR.VRHandRig _vrHands;
        private BoneOffset _spineOffset;
        private BoneOffset _headOffset;
        private ParticleSystem _splashLeft;
        private ParticleSystem _splashRight;
        private Renderer[] _leftRenderers;
        private Renderer[] _rightRenderers;
        private bool _inWaterLeft;
        private bool _inWaterRight;
        private float _featherLeft;
        private float _featherRight;
        private Quaternion _smoothSpine = Quaternion.identity;
        private Quaternion _smoothHead = Quaternion.identity;

        public bool LeftOarHeld { get; private set; }
        public bool RightOarHeld { get; private set; }
        public bool LeftOarBlocked { get; private set; }
        public bool RightOarBlocked { get; private set; }

        private void Start()
        {
            if (splashMaterial != null)
            {
                _splashLeft = CreateSplash("SplashLeft");
                _splashRight = CreateSplash("SplashRight");
            }

            if (leftPivot != null) _leftRenderers = leftPivot.GetComponentsInChildren<Renderer>(true);
            if (rightPivot != null) _rightRenderers = rightPivot.GetComponentsInChildren<Renderer>(true);

            _vrHands = GetComponentInChildren<Ferry.XR.VRHandRig>() ?? FindAnyObjectByType<Ferry.XR.VRHandRig>();

            if (ferryman == null)
            {
                return;
            }

            foreach (var t in ferryman.GetComponentsInChildren<Transform>(true))
            {
                if (t.name == "Hand_L") _handLeft = t;
                else if (t.name == "Hand_R") _handRight = t;
                else if (t.name == "Spine") _spineOffset = new BoneOffset(t);
                else if (t.name == "Head") _headOffset = new BoneOffset(t);
            }
        }

        private void Update()
        {
            if (GameMenu.IsBlocking)
            {
                return;
            }

            _spineOffset?.Revert();
            _headOffset?.Revert();

            if (boat == null || ferryman == null)
            {
                return;
            }

            float speed = boat.Speed;
            float turn = Mathf.Abs(boat.TurnInput);
            bool rowing = Mathf.Abs(speed) > startThreshold || turn > 0.2f;
            float drive = Mathf.Max(Mathf.Abs(speed) / speedForMaxRate, turn * 0.55f);
            float rate = Mathf.Lerp(minRate, maxRate, Mathf.Clamp01(drive));

            ferryman.SetBool(RowingId, rowing);
            ferryman.SetFloat(RowSpeedId, speed >= -0.05f ? rate : -rate);
        }

        // После аниматора: дыхание гребца, поворот корпуса и следование вёсел за руками.
        private void LateUpdate()
        {
            if (GameMenu.IsBlocking)
            {
                LeftOarHeld = false;
                RightOarHeld = false;
                return;
            }

            float dt = Mathf.Min(Time.deltaTime, 0.05f);
            if (dt > 0f) ApplyUpperBodyMotion(dt);

            bool useVr = !Ferry.XR.DesktopLook.Active && _vrHands != null;
            RightOarBlocked = CheckOarBlocked(rightPivot, +1f, RightOarBlocked, useVr ? _vrHands.RightHandTransform : _handRight, useVr, _rightRenderers);
            LeftOarBlocked = CheckOarBlocked(leftPivot, -1f, LeftOarBlocked, useVr ? _vrHands.LeftHandTransform : _handLeft, useVr, _leftRenderers);

            if (useVr)
            {
                RightOarHeld = !RightOarBlocked && UpdateVrOar(rightPivot, _vrHands.RightHandTransform, _vrHands.RightTracked, _vrHands.RightGrabbed, +1f, RightOarHeld, _inWaterRight, ref _featherRight, dt);
                LeftOarHeld = !LeftOarBlocked && UpdateVrOar(leftPivot, _vrHands.LeftHandTransform, _vrHands.LeftTracked, _vrHands.LeftGrabbed, -1f, LeftOarHeld, _inWaterLeft, ref _featherLeft, dt);
            }
            else
            {
                RightOarHeld = false;
                LeftOarHeld = false;
                if (!RightOarBlocked) Follow(rightPivot, _handRight, +1f, false, _inWaterRight, ref _featherRight, dt);
                if (!LeftOarBlocked) Follow(leftPivot, _handLeft, -1f, false, _inWaterLeft, ref _featherLeft, dt);
            }

            Splash(rightPivot, _splashRight, +1f, RightOarBlocked, ref _inWaterRight);
            Splash(leftPivot, _splashLeft, -1f, LeftOarBlocked, ref _inWaterLeft);
        }

        private bool CheckOarBlocked(Transform pivot, float side, bool wasBlocked, Transform hand, bool isVrHand, Renderer[] renderers)
        {
            if (pivot == null || pivot.parent == null) return false;
            Vector3 nominal = new Vector3(side * 0.92f, -0.10f, -0.38f).normalized;
            if (TryGetNominalOutboard(pivot, hand, side, isVrHand, out Vector3 computed))
            {
                nominal = computed;
            }
            bool blocked = IsOarBlocked(pivot, pivot.parent.TransformDirection(nominal), wasBlocked);
            if (blocked && !wasBlocked)
            {
                Ferry.Audio.BoatAudio.Instance?.PlayHit(0.22f);
                _vrHands?.SendHaptic(side > 0f, 0.32f, 0.08f);
            }
            SetOarVisible(renderers, !blocked);
            return blocked;
        }

        private static void SetOarVisible(Renderer[] renderers, bool visible)
        {
            if (renderers == null) return;
            for (int i = 0; i < renderers.Length; i++)
            {
                if (renderers[i] != null && renderers[i].enabled != visible)
                {
                    renderers[i].enabled = visible;
                }
            }
        }

        private bool UpdateVrOar(
            Transform pivot,
            Transform hand,
            bool tracked,
            bool pressing,
            float side,
            bool wasHeld,
            bool inWater,
            ref float feather,
            float dt)
        {
            if (pivot == null)
            {
                return false;
            }

            if (tracked && hand != null && pressing)
            {
                if (!wasHeld)
                {
                    Vector3 handlePos = pivot.TransformPoint(new Vector3(-side * 0.46f, 0f, 0f));
                    if (Vector3.Distance(hand.position, handlePos) > vrGrabRadius)
                    {
                        Vector3 waitingDir = new Vector3(side * 0.92f, -0.10f, -0.38f).normalized;
                        ApplyOarPose(pivot, waitingDir, side, inWater, ref feather, dt, 6f);
                        return false;
                    }

                    _vrHands.SendHaptic(side > 0f, 0.35f, 0.08f);
                }

                Follow(pivot, hand, side, true, inWater, ref feather, dt);
                return true;
            }

            Vector3 restDir = new Vector3(side * 0.92f, -0.10f, -0.38f).normalized;
            ApplyOarPose(pivot, restDir, side, inWater, ref feather, dt, 6f);
            return false;
        }

        private void ApplyUpperBodyMotion(float dt)
        {
            float turn = boat != null ? boat.TurnInput : 0f;
            float speedAbs = boat != null ? Mathf.Abs(boat.Speed) : 0f;
            float idleWeight = 1f - Mathf.Clamp01(speedAbs / startThreshold);
            float breath = Mathf.Sin(Time.time * 1.45f) * 1.6f * idleWeight;

            float k = 1f - Mathf.Exp(-6f * dt);
            _smoothSpine = Quaternion.Slerp(_smoothSpine, Quaternion.Euler(breath, turn * 10f, turn * 4f), k);
            _smoothHead = Quaternion.Slerp(_smoothHead, Quaternion.Euler(0f, turn * 8f, 0f), k);

            _spineOffset?.Apply(_smoothSpine);
            _headOffset?.Apply(_smoothHead);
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

        // Пока лопасть в воде - рождаем расходящиеся круги пены у её центра.
        private void Splash(Transform pivot, ParticleSystem ps, float side, bool blocked, ref bool inWater)
        {
            if (pivot == null || ps == null || blocked)
            {
                inWater = false;
                return;
            }

            Vector3 outboard = pivot.TransformDirection(new Vector3(side, 0f, 0f));
            Vector3 blade = pivot.position + outboard * bladeDistance;
            float water = Ferry.Water.WaveField.Height(blade.x, blade.z, Time.time);
            bool now = blade.y <= water + 0.12f;

            // Момент входа лопасти в воду - звук плеска и тактильный отклик.
            if (now && !inWater && boat != null)
            {
                float strength = Mathf.Clamp01(Mathf.Max(Mathf.Abs(boat.Speed) / 3f, Mathf.Abs(boat.TurnInput) * 0.55f));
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

        // side = +1 для правого борта, -1 для левого: наружу от уключины по оси X лодки.
        private void Follow(Transform pivot, Transform hand, float side, bool isVrHand, bool inWater, ref float feather, float dt)
        {
            if (TryGetNominalOutboard(pivot, hand, side, isVrHand, out Vector3 nominal))
            {
                ApplyOarPose(pivot, nominal, side, inWater, ref feather, dt, isVrHand ? 22f : 0f);
            }
        }

        private static bool TryGetNominalOutboard(Transform pivot, Transform hand, float side, bool isVrHand, out Vector3 nominal)
        {
            nominal = Vector3.zero;
            if (pivot == null || hand == null || pivot.parent == null)
            {
                return false;
            }

            Transform parent = pivot.parent;
            Vector3 pivotPos = parent.InverseTransformPoint(pivot.position);
            Vector3 handWorld = isVrHand ? hand.position : hand.TransformPoint(new Vector3(0f, 0.04f, 0f));
            Vector3 handPos = parent.InverseTransformPoint(handWorld);

            if (isVrHand)
            {
                // Ограничиваем хват в пределах кокпита, чтобы весло не выворачивалось внутрь.
                float minX = side > 0f ? 0.05f : -0.58f;
                float maxX = side > 0f ? 0.58f : -0.05f;
                handPos.x = Mathf.Clamp(handPos.x, minX, maxX);
                handPos.y = Mathf.Clamp(handPos.y, 0.35f, 0.95f);
                handPos.z = Mathf.Clamp(handPos.z, -0.55f, 0.45f);
            }

            Vector3 outboard = pivotPos - handPos;
            if (outboard.sqrMagnitude < 0.0001f)
            {
                return false;
            }

            nominal = outboard.normalized;
            return true;
        }

        private static void ApplyOarPose(
            Transform pivot,
            Vector3 nominal,
            float side,
            bool inWater,
            ref float feather,
            float dt,
            float followSpeed)
        {
            Quaternion baseRot = Quaternion.FromToRotation(new Vector3(side, 0f, 0f), nominal);
            float targetFeather = inWater ? 0f : 24f * side;
            feather = dt > 0f ? Mathf.Lerp(feather, targetFeather, 1f - Mathf.Exp(-10f * dt)) : targetFeather;
            Quaternion featherRot = Quaternion.AngleAxis(feather, new Vector3(side, 0f, 0f));

            Quaternion targetRot = baseRot * featherRot;
            pivot.localRotation = followSpeed > 0f && dt > 0f
                ? Quaternion.Slerp(pivot.localRotation, targetRot, 1f - Mathf.Exp(-followSpeed * dt))
                : targetRot;
        }

        private static bool IsOarBlocked(Transform pivot, Vector3 nominalOutboardWorld, bool wasBlocked)
        {
            Vector2 dir2 = new Vector2(nominalOutboardWorld.x, nominalOutboardWorld.z);
            float dirLen = dir2.magnitude;
            if (dirLen < 0.001f) return false;

            Vector2 u = dir2 / dirLen;
            Vector2 a = new Vector2(pivot.position.x, pivot.position.z);
            float segLen = 1.95f * dirLen;
            float threshold = wasBlocked ? 0.28f : 0.14f;

            var obstacles = Obstacle2D.All;
            for (int i = 0; i < obstacles.Count; i++)
            {
                Obstacle2D obs = obstacles[i];
                if (obs == null) continue;
                Vector2 center = obs.Position;
                Vector2 toObs = center - a;
                float proj = Mathf.Clamp(Vector2.Dot(toObs, u), 0f, segLen);
                Vector2 closest = a + u * proj;
                float clearance = Vector2.Distance(center, closest) - obs.Radius;
                if (clearance < threshold)
                {
                    return true;
                }
            }

            return false;
        }
    }
}
