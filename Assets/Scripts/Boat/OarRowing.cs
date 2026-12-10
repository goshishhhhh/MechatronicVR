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
        [SerializeField, Min(0.5f)] private float bladeDistance = 1.32f;
        [SerializeField] private float splashRate = 40f;

        [Header("Хват вёсел в VR")]
        [SerializeField, Min(0.15f)] private float vrGrabRadius = 0.52f;
        [SerializeField, Min(1f)] private float vrStrokeGainZ = 1.95f;
        [SerializeField, Min(1f)] private float vrLiftGainY = 2.1f;
        [SerializeField] private float vrNeutralBladeDip = 0.18f;

        private Transform _handLeft;
        private Transform _handRight;
        private Ferry.XR.VRHandRig _vrHands;
        private BoneOffset _spineOffset;
        private BoneOffset _headOffset;
        private ParticleSystem _splashLeft;
        private ParticleSystem _splashRight;
        private ParticleSystem _dripLeft;
        private ParticleSystem _dripRight;
        private bool _inWaterLeft;
        private bool _inWaterRight;
        private float _wetLeft;
        private float _wetRight;
        private float _dripTimerLeft;
        private float _dripTimerRight;
        private float _featherLeft;
        private float _featherRight;
        private Vector3 _vrAnchorLeft;
        private Vector3 _vrAnchorRight;
        private bool _hasVrAnchorLeft;
        private bool _hasVrAnchorRight;
        private Quaternion _smoothSpine = Quaternion.identity;
        private Quaternion _smoothHead = Quaternion.identity;

        public Transform LeftPivot => leftPivot;
        public Transform RightPivot => rightPivot;
        public bool LeftOarHeld { get; private set; }
        public bool RightOarHeld { get; private set; }
        public bool LeftOarBlocked { get; private set; }
        public bool RightOarBlocked { get; private set; }
        public bool LeftOarInWater { get; private set; }
        public bool RightOarInWater { get; private set; }
        public bool LeftOarTouchingObstacle { get; private set; }
        public bool RightOarTouchingObstacle { get; private set; }
        public Vector3 LeftOarPushDir { get; private set; }
        public Vector3 RightOarPushDir { get; private set; }
        public Vector3 LeftOarContactPoint { get; private set; }
        public Vector3 RightOarContactPoint { get; private set; }

        // Start вызывается перед первым Update, когда все Awake уже отработали: создаём системы частиц и ищем кости гребца.
        private void Start()
        {
            if (splashMaterial != null)
            {
                _splashLeft = CreateSplash("SplashLeft");
                _splashRight = CreateSplash("SplashRight");
                _dripLeft = CreateDrip("DripLeft");
                _dripRight = CreateDrip("DripRight");
            }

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

        // Update передаёт скорость лодки в Animator гребца для выбора темпа анимации на ПК.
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
                _hasVrAnchorLeft = false;
                _hasVrAnchorRight = false;
                _vrHands?.SetOarGrip(true, null, Vector3.zero, 1f, 0f);
                _vrHands?.SetOarGrip(false, null, Vector3.zero, -1f, 0f);
                return;
            }

            float dt = Mathf.Min(Time.deltaTime, 0.05f);
            if (dt > 0f) ApplyUpperBodyMotion(dt);

            bool useVr = !Ferry.XR.DesktopLook.Active && _vrHands != null;
            bool holdRight = useVr && CanHoldVrOar(rightPivot, _vrHands.RightHandTransform, _vrHands.RightTracked, _vrHands.RightGrabbed, +1f, RightOarHeld);
            bool holdLeft = useVr && CanHoldVrOar(leftPivot, _vrHands.LeftHandTransform, _vrHands.LeftTracked, _vrHands.LeftGrabbed, -1f, LeftOarHeld);
            if (useVr)
            {
                SyncVrAnchor(rightPivot, _vrHands.RightHandTransform, holdRight, ref _vrAnchorRight, ref _hasVrAnchorRight);
                SyncVrAnchor(leftPivot, _vrHands.LeftHandTransform, holdLeft, ref _vrAnchorLeft, ref _hasVrAnchorLeft);
            }
            else
            {
                _hasVrAnchorRight = false;
                _hasVrAnchorLeft = false;
            }

            RightOarBlocked = CheckOarBlocked(rightPivot, +1f, RightOarBlocked, useVr ? (holdRight ? _vrHands.RightHandTransform : null) : _handRight, holdRight, !holdRight);
            LeftOarBlocked = CheckOarBlocked(leftPivot, -1f, LeftOarBlocked, useVr ? (holdLeft ? _vrHands.LeftHandTransform : null) : _handLeft, holdLeft, !holdLeft);

            if (useVr)
            {
                if (RightOarBlocked && !holdRight)
                {
                    RightOarHeld = false;
                    TuckOar(rightPivot, +1f, ref _featherRight, dt);
                }
                else
                {
                    RightOarHeld = UpdateVrOar(rightPivot, _vrHands.RightHandTransform, _vrHands.RightTracked, _vrHands.RightGrabbed, +1f, RightOarHeld, _inWaterRight, ref _featherRight, dt);
                }

                if (LeftOarBlocked && !holdLeft)
                {
                    LeftOarHeld = false;
                    TuckOar(leftPivot, -1f, ref _featherLeft, dt);
                }
                else
                {
                    LeftOarHeld = UpdateVrOar(leftPivot, _vrHands.LeftHandTransform, _vrHands.LeftTracked, _vrHands.LeftGrabbed, -1f, LeftOarHeld, _inWaterLeft, ref _featherLeft, dt);
                }

                _vrHands.SetOarGrip(true, RightOarHeld ? rightPivot : null, new Vector3(-0.350f, 0f, 0f), +1f, dt);
                _vrHands.SetOarGrip(false, LeftOarHeld ? leftPivot : null, new Vector3(0.350f, 0f, 0f), -1f, dt);
            }
            else
            {
                RightOarHeld = false;
                LeftOarHeld = false;
                _vrHands?.SetOarGrip(true, null, Vector3.zero, 1f, dt);
                _vrHands?.SetOarGrip(false, null, Vector3.zero, -1f, dt);
                if (RightOarBlocked) TuckOar(rightPivot, +1f, ref _featherRight, dt);
                else Follow(rightPivot, _handRight, +1f, false, _inWaterRight, ref _featherRight, dt);

                if (LeftOarBlocked) TuckOar(leftPivot, -1f, ref _featherLeft, dt);
                else Follow(leftPivot, _handLeft, -1f, false, _inWaterLeft, ref _featherLeft, dt);
            }

            UpdateOarObstacleContact(rightPivot, +1f, holdRight ? _vrHands.RightHandTransform : null, holdRight, out bool touchR, out Vector3 pushR, out Vector3 contactR);
            RightOarTouchingObstacle = touchR;
            RightOarPushDir = pushR;
            RightOarContactPoint = contactR;

            UpdateOarObstacleContact(leftPivot, -1f, holdLeft ? _vrHands.LeftHandTransform : null, holdLeft, out bool touchL, out Vector3 pushL, out Vector3 contactL);
            LeftOarTouchingObstacle = touchL;
            LeftOarPushDir = pushL;
            LeftOarContactPoint = contactL;

            Splash(rightPivot, _splashRight, _dripRight, +1f, RightOarBlocked && !holdRight, ref _inWaterRight, ref _wetRight, ref _dripTimerRight, out bool rightRowSubmerged);
            Splash(leftPivot, _splashLeft, _dripLeft, -1f, LeftOarBlocked && !holdLeft, ref _inWaterLeft, ref _wetLeft, ref _dripTimerLeft, out bool leftRowSubmerged);
            RightOarInWater = rightRowSubmerged;
            LeftOarInWater = leftRowSubmerged;
        }

        private bool CanHoldVrOar(Transform pivot, Transform hand, bool tracked, bool pressing, float side, bool wasHeld)
        {
            if (pivot == null || !tracked || hand == null || !pressing) return false;
            if (wasHeld) return true;
            Vector3 handlePos = pivot.TransformPoint(new Vector3(-side * 0.36f, 0f, 0f));
            return Vector3.Distance(hand.position, handlePos) <= vrGrabRadius;
        }

        private static Vector3 RestOutboard(float side) => new Vector3(side * 0.92f, -0.32f, 0.22f).normalized;

        private bool CheckOarBlocked(Transform pivot, float side, bool wasBlocked, Transform hand, bool isVrHand, bool playBlockedHit)
        {
            if (pivot == null || pivot.parent == null) return false;
            Vector3 nominal = RestOutboard(side);
            if (TryGetNominalOutboard(pivot, hand, side, isVrHand, out Vector3 computed))
            {
                nominal = computed;
            }
            bool blocked = IsOarBlocked(pivot, pivot.parent.TransformDirection(nominal), wasBlocked);
            if (playBlockedHit && blocked && !wasBlocked)
            {
                Ferry.Audio.BoatAudio.Instance?.PlayHit(0.22f);
                Ferry.Platform.HapticsBridge.Instance?.PlayOarPushOff(side, 0.45f);
                _vrHands?.SendHaptic(side > 0f, 0.32f, 0.08f);
            }
            return blocked;
        }

        private void UpdateOarObstacleContact(
            Transform pivot,
            float side,
            Transform hand,
            bool isVrHand,
            out bool touching,
            out Vector3 pushDir,
            out Vector3 contactPoint)
        {
            touching = false;
            pushDir = Vector3.zero;
            contactPoint = Vector3.zero;
            if (pivot == null || pivot.parent == null) return;

            Vector3 nominal = RestOutboard(side);
            if (TryGetNominalOutboard(pivot, hand, side, isVrHand, out Vector3 computed))
            {
                nominal = computed;
            }

            Vector3 dir = pivot.parent.TransformDirection(nominal);
            dir.y = 0f;
            if (dir.sqrMagnitude < 0.0001f) return;
            dir.Normalize();

            Vector3 shaftA = pivot.position + dir * 0.25f;
            Vector3 shaftB = pivot.position + dir * 1.90f;
            Vector3 boatFwd = pivot.parent.forward;
            boatFwd.y = 0f;
            if (boatFwd.sqrMagnitude > 0.0001f) boatFwd.Normalize();
            Vector3 boatSide = pivot.parent.right * side;
            boatSide.y = 0f;
            if (boatSide.sqrMagnitude > 0.0001f) boatSide.Normalize();
            Vector3 bowA = pivot.parent.position + boatFwd * 0.35f;
            Vector3 bowB = pivot.parent.position + boatFwd * 1.85f + boatSide * 0.85f;

            var obstacles = Obstacle2D.All;
            Vector3 accumPush = Vector3.zero;
            Vector3 accumContact = Vector3.zero;
            int hitCount = 0;

            for (int i = 0; i < obstacles.Count; i++)
            {
                Obstacle2D obs = obstacles[i];
                if (obs == null) continue;
                if (obs.TryGetPushAwayFromSegment(shaftA, shaftB, 0.30f, out Vector3 push1, out Vector3 cp1))
                {
                    accumPush += push1;
                    accumContact += cp1;
                    hitCount++;
                }
                else if (obs.TryGetPushAwayFromSegment(bowA, bowB, 0.45f, out Vector3 push2, out Vector3 cp2))
                {
                    accumPush += push2;
                    accumContact += cp2;
                    hitCount++;
                }
            }

            if (hitCount > 0 && accumPush.sqrMagnitude > 1e-6f)
            {
                touching = true;
                pushDir = accumPush.normalized;
                contactPoint = accumContact / hitCount;
            }
        }

        private static void TuckOar(Transform pivot, float side, ref float feather, float dt)
        {
            if (pivot == null) return;
            Vector3 tucked = new Vector3(side * 0.16f, 0.22f, -0.96f).normalized;
            ApplyOarPose(pivot, tucked, side, false, ref feather, dt, 14f);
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
                    Vector3 handlePos = pivot.TransformPoint(new Vector3(-side * 0.36f, 0f, 0f));
                    if (Vector3.Distance(hand.position, handlePos) > vrGrabRadius)
                    {
                        ApplyOarPose(pivot, RestOutboard(side), side, inWater, ref feather, dt, 6f);
                        return false;
                    }

                    _vrHands.SendHaptic(side > 0f, 0.35f, 0.08f);
                }

                Follow(pivot, hand, side, true, inWater, ref feather, dt);
                return true;
            }

            ApplyOarPose(pivot, RestOutboard(side), side, inWater, ref feather, dt, 6f);
            return false;
        }

        private static void SyncVrAnchor(Transform pivot, Transform hand, bool held, ref Vector3 anchor, ref bool hasAnchor)
        {
            if (!held || pivot == null || pivot.parent == null || hand == null)
            {
                hasAnchor = false;
                return;
            }

            Vector3 localHand = pivot.parent.InverseTransformPoint(hand.position);
            if (!hasAnchor)
            {
                anchor = localHand;
                hasAnchor = true;
                return;
            }

            // Плавно подтягиваем опорную точку, если игрок сдвинулся в кресле.
            float dz = localHand.z - anchor.z;
            if (Mathf.Abs(dz) > 0.28f)
            {
                anchor.z = localHand.z - Mathf.Sign(dz) * 0.28f;
            }

            float dy = localHand.y - anchor.y;
            if (Mathf.Abs(dy) > 0.22f)
            {
                anchor.y = localHand.y - Mathf.Sign(dy) * 0.22f;
            }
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

        private ParticleSystem CreateDrip(string name)
        {
            var go = new GameObject(name);
            go.transform.SetParent(transform, false);
            var ps = go.AddComponent<ParticleSystem>();

            var main = ps.main;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.32f, 0.52f);
            main.startSpeed = 0.08f;
            main.startSize = new ParticleSystem.MinMaxCurve(0.025f, 0.045f);
            main.gravityModifier = 0.55f;
            main.startColor = new Color(0.86f, 0.92f, 1f, 0.65f);
            main.maxParticles = 40;
            main.playOnAwake = false;

            var emission = ps.emission;
            emission.enabled = false;
            var shape = ps.shape;
            shape.enabled = false;

            var renderer = go.GetComponent<ParticleSystemRenderer>();
            renderer.renderMode = ParticleSystemRenderMode.Billboard;
            renderer.sharedMaterial = splashMaterial;
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            return ps;
        }

        // Пока лопасть в воде - рождаем расходящиеся круги пены у её центра; при подъёме - капли.
        private void Splash(Transform pivot, ParticleSystem ps, ParticleSystem dripPs, float side, bool blocked, ref bool inWater, ref float wetTimer, ref float dripTimer, out bool rowSubmerged)
        {
            if (pivot == null)
            {
                inWater = false;
                rowSubmerged = false;
                wetTimer = 0f;
                return;
            }

            Vector3 outboard = pivot.TransformDirection(new Vector3(side, 0f, 0f));
            Vector3 blade = pivot.position + outboard * bladeDistance;
            float water = Ferry.Water.WaveField.Height(blade.x, blade.z, Time.time);
            rowSubmerged = blade.y <= water + 0.28f;
            if (blocked)
            {
                inWater = blade.y <= water + 0.20f;
                wetTimer = 0f;
                return;
            }

            bool now = blade.y <= water + 0.20f;

            // Момент входа лопасти в воду - звук плеска и тактильный отклик.
            if (now && !inWater && boat != null)
            {
                bool vrHeld = side > 0f ? RightOarHeld : LeftOarHeld;
                float strength = Mathf.Clamp01(Mathf.Max(Mathf.Abs(boat.Speed) / 3f, Mathf.Abs(boat.TurnInput) * 0.55f));
                if (vrHeld) strength = Mathf.Max(strength, 0.35f);
                Ferry.Audio.BoatAudio.Instance?.PlaySplash(blade, strength);
                if (boat.enabled && (vrHeld || Mathf.Abs(boat.Speed) > 0.25f))
                {
                    Ferry.Platform.HapticsBridge.Instance?.PlayOarStroke(side, strength);
                }
            }
            else if (!now && inWater)
            {
                wetTimer = 1.35f;
                dripTimer = 0.12f;
                if (Random.value < 0.55f)
                {
                    Ferry.Audio.BoatAudio.Instance?.PlayWaterDrip(blade);
                }
            }

            inWater = now;
            if (ps == null) return;
            float dt = Mathf.Min(Time.deltaTime, 0.05f);
            if (!now)
            {
                if (wetTimer > 0f && dripPs != null)
                {
                    wetTimer = Mathf.Max(0f, wetTimer - dt);
                    float rate = Mathf.Lerp(2f, 8f, wetTimer / 1.35f);
                    dripTimer += rate * dt;
                    while (dripTimer >= 1f)
                    {
                        dripTimer -= 1f;
                        var p = new ParticleSystem.EmitParams
                        {
                            position = blade + new Vector3(Random.Range(-0.08f, 0.08f), -0.02f, Random.Range(-0.08f, 0.08f)),
                            velocity = new Vector3(Random.Range(-0.06f, 0.06f), -0.15f, Random.Range(-0.06f, 0.06f)),
                            applyShapeToPosition = false
                        };
                        dripPs.Emit(p, 1);
                    }
                }
                return;
            }

            var emitParams = new ParticleSystem.EmitParams
            {
                position = new Vector3(blade.x, water + 0.05f, blade.z),
                applyShapeToPosition = false,
            };
            int count = Mathf.RoundToInt(splashRate * dt + Random.value);
            ps.Emit(emitParams, count);
        }

        // side = +1 для правого борта, -1 для левого: наружу от уключины по оси X лодки.
        private void Follow(Transform pivot, Transform hand, float side, bool isVrHand, bool inWater, ref float feather, float dt)
        {
            if (TryGetNominalOutboard(pivot, hand, side, isVrHand, out Vector3 nominal))
            {
                ApplyOarPose(pivot, nominal, side, inWater, ref feather, dt, isVrHand ? 30f : 0f);
            }
        }

        private bool TryGetNominalOutboard(Transform pivot, Transform hand, float side, bool isVrHand, out Vector3 nominal)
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
                // Компактная эргономика под капсулу: переводим небольшие движения кисти от точки хвата в полный гребок без ударов о стенки.
                bool hasAnchor = side > 0f ? _hasVrAnchorRight : _hasVrAnchorLeft;
                Vector3 anchor = side > 0f ? _vrAnchorRight : _vrAnchorLeft;
                if (!hasAnchor)
                {
                    anchor = new Vector3(side * 0.28f, 0.56f, 0.02f);
                }

                Vector3 offset = handPos - anchor;
                handPos.x = side * Mathf.Clamp(0.26f + side * offset.x * 0.55f, 0.12f, 0.46f);
                handPos.y = Mathf.Clamp(pivotPos.y + vrNeutralBladeDip + offset.y * vrLiftGainY, 0.30f, 0.96f);
                handPos.z = Mathf.Clamp(pivotPos.z - 0.08f + offset.z * vrStrokeGainZ, -0.52f, 0.50f);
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
            // Lerp плавно переводит поворот лопасти между вертикальным рабочим положением (0) и горизонтальным заносом (70 град).
            float targetFeather = inWater ? 0f : 70f * side;
            feather = dt > 0f ? Mathf.Lerp(feather, targetFeather, 1f - Mathf.Exp(-10f * dt)) : targetFeather;
            Quaternion featherRot = Quaternion.AngleAxis(feather, new Vector3(side, 0f, 0f));

            Quaternion targetRot = baseRot * featherRot;
            pivot.localRotation = followSpeed > 0f && dt > 0f
                ? Quaternion.Slerp(pivot.localRotation, targetRot, 1f - Mathf.Exp(-followSpeed * dt))
                : targetRot;
        }

        private static bool IsOarBlocked(Transform pivot, Vector3 nominalOutboardWorld, bool wasBlocked)
        {
            Vector3 flat = new Vector3(nominalOutboardWorld.x, 0f, nominalOutboardWorld.z);
            if (flat.sqrMagnitude < 0.0001f) return false;
            Vector3 dir = flat.normalized;

            Vector3 worldA = pivot.position + dir * 0.35f;
            Vector3 worldB = pivot.position + dir * 1.66f;
            float margin = wasBlocked ? 0.06f : 0.0f;

            var obstacles = Obstacle2D.All;
            for (int i = 0; i < obstacles.Count; i++)
            {
                Obstacle2D obs = obstacles[i];
                if (obs != null && obs.IntersectsSegmentXZ(worldA, worldB, margin))
                {
                    return true;
                }
            }

            return false;
        }
    }
}
