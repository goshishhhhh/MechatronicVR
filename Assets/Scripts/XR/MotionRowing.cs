using UnityEngine;
using UnityEngine.XR;

namespace Ferry.XR
{
    // Гребля руками в VR: гребки вперёд и назад по воде, а также отталкивание веслом от препятствий.
    public sealed class MotionRowing : MonoBehaviour
    {
        [SerializeField] private Transform trackingSpace;
        [SerializeField] private VRHandRig handRig;
        [SerializeField] private Ferry.Boat.OarRowing oarRowing;
        [SerializeField] private Ferry.Boat.BoatController boatController;
        [SerializeField] private Ferry.Boat.BoatMotion boatMotion;

        private readonly Oar _left = new Oar();
        private readonly Oar _right = new Oar();
        private float _clock;
        private float _smoothOarTurn;
        private float _singleSideTime;

        public float LastForwardThrust { get; private set; }
        public float LastTurnThrust { get; private set; }
        public bool LastPivotInPlace { get; private set; }
        public float LastLeftVelZ { get; private set; }
        public float LastRightVelZ { get; private set; }
        public float LastLeftThrust { get; private set; }
        public float LastRightThrust { get; private set; }

        // Awake находит и связывает зависимости в сцене до начала первого кадра (Start/Update).
        private void Awake()
        {
            if (handRig == null)
            {
                handRig = GetComponentInChildren<VRHandRig>() ?? FindAnyObjectByType<VRHandRig>();
            }
            if (oarRowing == null)
            {
                oarRowing = GetComponentInChildren<Ferry.Boat.OarRowing>() ?? FindAnyObjectByType<Ferry.Boat.OarRowing>();
            }
            if (boatController == null)
            {
                boatController = GetComponentInParent<Ferry.Boat.BoatController>() ?? FindAnyObjectByType<Ferry.Boat.BoatController>();
            }
            if (boatMotion == null)
            {
                boatMotion = GetComponentInParent<Ferry.Boat.BoatMotion>() ?? FindAnyObjectByType<Ferry.Boat.BoatMotion>();
            }
        }

        public Vector2 Read(Vector2 stick, float dt)
        {
            ReadRowing(dt, out float forwardThrust, out float turnThrust, out _);
            // Clamp не даёт суммарной тяге вёсел и стиков выйти за [-1, 1].
            return new Vector2(Mathf.Clamp(turnThrust + stick.x, -1f, 1f), Mathf.Clamp(forwardThrust + stick.y, -1f, 1f));
        }

        // Главный расчёт VR-гребли за кадр: прямая/обратная тяга, разворот на месте (вразнобой) и подруливание одним веслом.
        public void ReadRowing(float dt, out float forwardThrust, out float turnThrust, out bool pivotInPlace)
        {
            forwardThrust = 0f;
            turnThrust = 0f;
            pivotInPlace = false;
            if (DesktopLook.Active || dt <= 0f)
            {
                LastForwardThrust = 0f;
                LastTurnThrust = 0f;
                LastPivotInPlace = false;
                LastLeftVelZ = 0f;
                LastRightVelZ = 0f;
                LastLeftThrust = 0f;
                LastRightThrust = 0f;
                return;
            }

            _clock += dt;
            Quaternion cal = trackingSpace != null ? trackingSpace.localRotation : Quaternion.identity;
            float leftVel = _left.SampleMotion(handRig, oarRowing, boatController, boatMotion, XRNode.LeftHand, cal, dt);
            float rightVel = _right.SampleMotion(handRig, oarRowing, boatController, boatMotion, XRNode.RightHand, cal, dt);

            float left = _left.ComputeThrust(handRig, false, _clock, rightVel > 0.045f, rightVel < -0.045f);
            float right = _right.ComputeThrust(handRig, true, _clock, leftVel > 0.045f, leftVel < -0.045f);

            // Противоход (одно весло вперёд, другое назад) - режим разворота на месте "как гусеницы у танка".
            bool counterStroke = (left > 0.03f && right < -0.03f) || (left < -0.03f && right > 0.03f);
            bool bothSameSign = (left > 0.03f && right > 0.03f) || (left < -0.03f && right < -0.03f);
            float diff = left - right;

            float rawOarTurn = 0f;
            if (counterStroke)
            {
                pivotInPlace = true;
                forwardThrust = 0f;
                _singleSideTime = 0f;
                // Clamp задаёт максимальную угловую тягу при быстром встречном вращении двумя вёслами.
                rawOarTurn = Mathf.Clamp(diff * 1.25f, -2.20f, 2.20f);
            }
            else
            {
                float sum = left + right;
                float pairBonus = bothSameSign ? 1.12f : 1.0f;
                forwardThrust = Mathf.Clamp(sum * 0.60f * pairBonus, -1.25f, 1.25f);

                // Если оба весла в воде и гребут синхронно (вперёд или назад), стабилизируем курс (straightLock),
                // чтобы мелкая разница скорости рук не крутила лодку.
                bool bothRecentForward = _left.HadForwardWithin(_clock, 0.42f) && _right.HadForwardWithin(_clock, 0.42f);
                bool bothRecentBackward = _left.HadBackwardWithin(_clock, 0.42f) && _right.HadBackwardWithin(_clock, 0.42f);
                bool bothInWater = _left.InWater && _right.InWater;
                bool straightLock = bothSameSign || Mathf.Abs(diff) < 0.04f || (bothInWater && (bothRecentForward || bothRecentBackward));

                if (straightLock)
                {
                    _singleSideTime = 0f;
                }
                else if (!(_left.IsHeld && _right.IsHeld) || (_singleSideTime += dt) >= 0.06f)
                {
                    rawOarTurn = Mathf.Clamp(diff * 0.95f, -0.95f, 0.95f);
                }
            }

            float turnRate = rawOarTurn == 0f ? 12.0f : 16.0f;
            _smoothOarTurn = Mathf.MoveTowards(_smoothOarTurn, rawOarTurn, dt * turnRate);
            turnThrust = _smoothOarTurn;

            LastLeftVelZ = leftVel;
            LastRightVelZ = rightVel;
            LastLeftThrust = left;
            LastRightThrust = right;
            LastForwardThrust = forwardThrust;
            LastTurnThrust = turnThrust;
            LastPivotInPlace = pivotInPlace;
        }

        public void ResetStroke()
        {
            _left.Reset();
            _right.Reset();
            _smoothOarTurn = 0f;
            _singleSideTime = 0f;
            LastForwardThrust = 0f;
            LastTurnThrust = 0f;
            LastPivotInPlace = false;
            LastLeftVelZ = 0f;
            LastRightVelZ = 0f;
            LastLeftThrust = 0f;
            LastRightThrust = 0f;
        }

        private sealed class Oar
        {
            private Vector3 _previous;
            private bool _hasPrev;
            private float _smoothVelZ;
            private float _lastForwardTime = -10f;
            private float _lastBackwardTime = -10f;
            private float _hapticCooldown;
            private float _pushOffCooldown;

            public bool IsHeld { get; private set; }
            public bool InWater { get; private set; }
            public bool HadForwardWithin(float now, float window) => (now - _lastForwardTime) <= window;
            public bool HadBackwardWithin(float now, float window) => (now - _lastBackwardTime) <= window;

            public void Reset()
            {
                _hasPrev = false;
                _smoothVelZ = 0f;
                _lastForwardTime = -10f;
                _lastBackwardTime = -10f;
                _hapticCooldown = 0f;
                _pushOffCooldown = 0f;
                IsHeld = false;
                InWater = false;
            }

            public float SampleMotion(
                VRHandRig rig,
                Ferry.Boat.OarRowing oars,
                Ferry.Boat.BoatController controller,
                Ferry.Boat.BoatMotion motion,
                XRNode hand,
                Quaternion calibration,
                float dt)
            {
                bool tracked = false;
                bool grabbed = false;
                Vector3 position = Vector3.zero;
                bool isRight = hand == XRNode.RightHand;
                float side = isRight ? 1f : -1f;

                if (rig != null)
                {
                    tracked = isRight ? rig.RightTracked : rig.LeftTracked;
                    grabbed = isRight ? rig.RightGrabbed : rig.LeftGrabbed;
                    Transform t = isRight ? rig.RightHandTransform : rig.LeftHandTransform;
                    if (t != null) position = t.localPosition;
                }
                else
                {
                    InputDevice device = InputDevices.GetDeviceAtXRNode(hand);
                    if (device.isValid &&
                        device.TryGetFeatureValue(CommonUsages.devicePosition, out position) &&
                        position.sqrMagnitude > 0.0001f)
                    {
                        tracked = true;
                        float grip = 0f;
                        float trig = 0f;
                        device.TryGetFeatureValue(CommonUsages.grip, out grip);
                        device.TryGetFeatureValue(CommonUsages.trigger, out trig);
                        grabbed = Mathf.Max(grip, trig) >= 0.30f;
                    }
                }

                bool activeGrip = oars != null ? (isRight ? oars.RightOarHeld : oars.LeftOarHeld) : grabbed;
                bool touchingObstacle = oars != null && (isRight ? oars.RightOarTouchingObstacle : oars.LeftOarTouchingObstacle);
                IsHeld = activeGrip;

                _hapticCooldown = Mathf.Max(0f, _hapticCooldown - dt);
                _pushOffCooldown = Mathf.Max(0f, _pushOffCooldown - dt);

                if (!tracked || !activeGrip)
                {
                    _hasPrev = false;
                    _smoothVelZ = 0f;
                    InWater = false;
                    return 0f;
                }

                if (!_hasPrev)
                {
                    _previous = position;
                    _hasPrev = true;
                    return 0f;
                }

                Vector3 delta = calibration * (position - _previous);
                _previous = position;

                // Отсекаем телепорт позы при восстановлении трекинга.
                if (delta.sqrMagnitude > 0.20f)
                {
                    return 0f;
                }

                // 1) Активное отталкивание веслом от скалы, коряги или пирса (не блокирует обычную греблю).
                if (touchingObstacle && oars != null)
                {
                    float handSpeed = delta.magnitude / Mathf.Max(dt, 0.005f);
                    Vector3 pushDir = isRight ? oars.RightOarPushDir : oars.LeftOarPushDir;
                    Vector3 contactPos = isRight ? oars.RightOarContactPoint : oars.LeftOarContactPoint;
                    if (handSpeed > 0.16f && _pushOffCooldown <= 0f && pushDir.sqrMagnitude > 0.01f)
                    {
                        float shove = Mathf.Clamp(handSpeed * 1.15f, 1.10f, 1.85f);
                        float yawNudge = -side * Mathf.Clamp(handSpeed * 5.5f, 2.5f, 7.0f);
                        controller?.ApplyOarPushOff(pushDir.normalized * shove, yawNudge);
                        motion?.Kick(0.30f, -side * 0.85f);
                        Ferry.Audio.BoatAudio.Instance?.PlayBoardCreak(contactPos);
                        Ferry.Audio.BoatAudio.Instance?.PlayHit(0.24f);
                        rig?.SendHaptic(isRight, 0.55f, 0.10f);
                        Ferry.Platform.HapticsBridge.Instance?.PlayOarPushOff(side, 0.90f);
                        _pushOffCooldown = 0.38f;
                    }
                }

                // 2) Импульсная гребля по воде: тяга действует сразу в момент проводки и обнуляется при подъёме лопасти.
                bool inWater = oars == null || (isRight ? oars.RightOarInWater : oars.LeftOarInWater);
                InWater = inWater;
                if (!inWater)
                {
                    _smoothVelZ = 0f;
                    return 0f;
                }

                float velZ = delta.z / Mathf.Max(dt, 0.005f);
                _smoothVelZ = Mathf.Lerp(_smoothVelZ, velZ, 1f - Mathf.Exp(-32f * dt));
                return _smoothVelZ;
            }

            public float ComputeThrust(VRHandRig rig, bool isRight, float now, bool oppositeMovingForward, bool oppositeMovingBackward)
            {
                if (_smoothVelZ > 0.055f && (oppositeMovingBackward || (now - _lastBackwardTime) > 0.18f))
                {
                    float norm = Mathf.Clamp01((_smoothVelZ - 0.055f) / 0.65f);
                    float thrust = Mathf.Pow(norm, 0.80f);
                    if (thrust >= 0.18f) _lastForwardTime = now;
                    TriggerFeedback(rig, isRight, Mathf.Lerp(0.18f, 0.36f, thrust), Mathf.Lerp(0.55f, 1.0f, thrust));
                    return thrust;
                }

                if (_smoothVelZ < -0.060f && (oppositeMovingForward || (now - _lastForwardTime) > 0.18f))
                {
                    float norm = Mathf.Clamp01((-_smoothVelZ - 0.060f) / 0.65f);
                    float thrust = -Mathf.Pow(norm, 0.80f);
                    if (-thrust >= 0.18f) _lastBackwardTime = now;
                    TriggerFeedback(rig, isRight, Mathf.Lerp(0.16f, 0.30f, -thrust), Mathf.Lerp(0.50f, 0.90f, -thrust));
                    return thrust;
                }

                return 0f;
            }

            private void TriggerFeedback(VRHandRig rig, bool isRight, float amp, float strength)
            {
                if (_hapticCooldown > 0f) return;
                _hapticCooldown = 0.35f;
                rig?.SendHaptic(isRight, amp, 0.065f);
                Ferry.Platform.HapticsBridge.Instance?.PlayOarStroke(isRight ? 1f : -1f, strength);
            }
        }
    }
}
