using UnityEngine;
using UnityEngine.XR;

namespace Ferry.XR
{
    // Плавная гребля руками в VR по скорости тяги (Grip или триггер). Стик работает параллельно.
    public sealed class MotionRowing : MonoBehaviour
    {
        [SerializeField] private Transform trackingSpace;
        [SerializeField] private VRHandRig handRig;

        private readonly Oar _left = new Oar();
        private readonly Oar _right = new Oar();

        private void Awake()
        {
            if (handRig == null)
            {
                handRig = GetComponentInChildren<VRHandRig>() ?? FindAnyObjectByType<VRHandRig>();
            }
        }

        public Vector2 Read(Vector2 stick, float dt)
        {
            if (DesktopLook.Active || dt <= 0f)
                return stick;

            Quaternion cal = trackingSpace != null ? trackingSpace.localRotation : Quaternion.identity;
            float left = _left.Read(handRig, XRNode.LeftHand, cal, dt);
            float right = _right.Read(handRig, XRNode.RightHand, cal, dt);

            if (stick.sqrMagnitude > 0.04f) return stick;
            float forward = Mathf.Clamp((left + right) * 0.65f, -1f, 1f);
            float turn = Mathf.Clamp((left - right) * 0.85f, -1f, 1f);
            return Vector2.ClampMagnitude(new Vector2(turn, forward), 1f);
        }

        public void ResetStroke()
        {
            _left.Reset();
            _right.Reset();
        }

        private sealed class Oar
        {
            private Vector3 _previous;
            private bool _gripped;
            private float _drive;
            private float _hapticCooldown;

            public void Reset()
            {
                _gripped = false;
                _drive = 0f;
                _hapticCooldown = 0f;
            }

            public float Read(VRHandRig rig, XRNode hand, Quaternion calibration, float dt)
            {
                bool tracked = false;
                bool grabbed = false;
                Vector3 position = Vector3.zero;
                bool isRight = hand == XRNode.RightHand;

                if (rig != null)
                {
                    tracked = isRight ? rig.RightTracked : rig.LeftTracked;
                    grabbed = isRight ? rig.RightGrabbed : rig.LeftGrabbed;
                    position = isRight ? rig.RightLocalPos : rig.LeftLocalPos;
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
                        grabbed = Mathf.Max(grip, trig) >= 0.35f;
                    }
                }

                _hapticCooldown = Mathf.Max(0f, _hapticCooldown - dt);
                _drive = Mathf.MoveTowards(_drive, 0f, dt * 0.55f);

                if (!tracked)
                {
                    _gripped = false;
                    return _drive;
                }

                Vector3 delta = calibration * (position - _previous);
                _previous = position;

                if (!grabbed)
                {
                    _gripped = false;
                    return _drive;
                }

                if (!_gripped || delta.sqrMagnitude > 0.18f)
                {
                    _gripped = true;
                    return _drive;
                }

                float pullSpeed = -delta.z / Mathf.Max(dt, 0.005f);
                if (pullSpeed > 0.08f)
                {
                    float target = Mathf.Clamp(pullSpeed * 1.15f, 0.25f, 1.15f);
                    _drive = Mathf.MoveTowards(_drive, target, dt * 4.5f);
                    TriggerFeedback(rig, isRight, 0.24f, 0.85f);
                }
                else if (pullSpeed < -0.10f)
                {
                    float target = -Mathf.Clamp(-pullSpeed * 0.9f, 0.2f, 0.9f);
                    _drive = Mathf.MoveTowards(_drive, target, dt * 4.0f);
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
