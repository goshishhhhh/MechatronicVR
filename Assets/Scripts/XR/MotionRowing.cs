using UnityEngine;
using UnityEngine.XR;

namespace Ferry.XR
{
    // Гребля руками в VR: весло удерживается кнопкой Grip/Trigger и гребёт только пока оно в руке.
    public sealed class MotionRowing : MonoBehaviour
    {
        [SerializeField] private Transform trackingSpace;
        [SerializeField] private VRHandRig handRig;
        [SerializeField] private Ferry.Boat.OarRowing oarRowing;

        private readonly Oar _left = new Oar();
        private readonly Oar _right = new Oar();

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
        }

        public Vector2 Read(Vector2 stick, float dt)
        {
            if (DesktopLook.Active || dt <= 0f)
                return stick;

            Quaternion cal = trackingSpace != null ? trackingSpace.localRotation : Quaternion.identity;
            float left = _left.Read(handRig, oarRowing, XRNode.LeftHand, cal, dt);
            float right = _right.Read(handRig, oarRowing, XRNode.RightHand, cal, dt);

            float balance = Mathf.Clamp01(Mathf.Min(Mathf.Abs(left), Mathf.Abs(right)) * 2f);
            float oarForward = Mathf.Clamp((left + right) * Mathf.Lerp(0.34f, 0.56f, balance), -1f, 1f);
            float oarTurn = Mathf.Clamp((left - right) * 1.65f, -1f, 1f);
            float forward = Mathf.Clamp(oarForward + stick.y, -1f, 1f);
            float turn = Mathf.Clamp(oarTurn + stick.x, -1f, 1f);
            return new Vector2(turn, forward);
        }

        public void ResetStroke()
        {
            _left.Reset();
            _right.Reset();
        }

        private sealed class Oar
        {
            private Vector3 _previous;
            private bool _hasPrev;
            private float _drive;
            private float _hapticCooldown;
            private float _recoveryBlock;

            public void Reset()
            {
                _hasPrev = false;
                _drive = 0f;
                _hapticCooldown = 0f;
                _recoveryBlock = 0f;
            }

            public float Read(VRHandRig rig, Ferry.Boat.OarRowing oars, XRNode hand, Quaternion calibration, float dt)
            {
                bool tracked = false;
                bool grabbed = false;
                Vector3 position = Vector3.zero;
                bool isRight = hand == XRNode.RightHand;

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

                bool blocked = oars != null && (isRight ? oars.RightOarBlocked : oars.LeftOarBlocked);
                bool activeGrip = !blocked && (oars != null ? (isRight ? oars.RightOarHeld : oars.LeftOarHeld) : grabbed);

                _hapticCooldown = Mathf.Max(0f, _hapticCooldown - dt);
                _recoveryBlock = Mathf.Max(0f, _recoveryBlock - dt);
                _drive = Mathf.MoveTowards(_drive, 0f, dt * (activeGrip ? 0.45f : 1.8f));

                if (!tracked || !activeGrip)
                {
                    _hasPrev = false;
                    return _drive;
                }

                if (!_hasPrev)
                {
                    _previous = position;
                    _hasPrev = true;
                    return _drive;
                }

                Vector3 delta = calibration * (position - _previous);
                _previous = position;

                // Отсекаем телепорт позы при восстановлении трекинга.
                if (delta.sqrMagnitude > 0.20f)
                {
                    return _drive;
                }

                float pullSpeed = -delta.z / Mathf.Max(dt, 0.005f);
                if (pullSpeed > 0.045f)
                {
                    float target = Mathf.Clamp(pullSpeed * 1.45f, 0.32f, 1.25f);
                    _drive = Mathf.MoveTowards(_drive, target, dt * 5.5f);
                    _recoveryBlock = 0.45f;
                    TriggerFeedback(rig, isRight, 0.25f, 0.85f);
                }
                else if (pullSpeed < -0.16f && _drive <= 0.10f && _recoveryBlock <= 0f)
                {
                    float target = -Mathf.Clamp(-pullSpeed * 0.95f, 0.22f, 0.95f);
                    _drive = Mathf.MoveTowards(_drive, target, dt * 4.5f);
                    TriggerFeedback(rig, isRight, 0.16f, 0.55f);
                }

                return _drive;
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
