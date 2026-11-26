using UnityEngine;
using UnityEngine.XR;

namespace Ferry.XR
{
    /// <summary>Гребок от движения зажатой руки в калиброванных осях сиденья.</summary>
    public sealed class MotionRowing : MonoBehaviour
    {
        [SerializeField] private Transform trackingSpace;
        private readonly Oar _left = new Oar();
        private readonly Oar _right = new Oar();

        public Vector2 Read(Vector2 stick, float dt)
        {
            if (DesktopLook.Active || trackingSpace == null || dt <= 0f)
                return stick;
            float left = _left.Read(XRNode.LeftHand, trackingSpace.localRotation, dt);
            float right = _right.Read(XRNode.RightHand, trackingSpace.localRotation, dt);
            if (stick.sqrMagnitude > .04f) return stick;
            return Vector2.ClampMagnitude(new Vector2((left - right) * .65f, Mathf.Clamp01((left + right) * .61f)), 1f);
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
            private float _travel;
            private float _pulse;
            private float _cooldown;

            public void Reset()
            {
                _gripped = false;
                _travel = _pulse = _cooldown = 0f;
            }

            public float Read(XRNode hand, Quaternion calibration, float dt)
            {
                InputDevice device = InputDevices.GetDeviceAtXRNode(hand);
                if (!device.isValid ||
                    (device.TryGetFeatureValue(CommonUsages.isTracked, out bool tracked) && !tracked) ||
                    !device.TryGetFeatureValue(CommonUsages.devicePosition, out Vector3 position))
                {
                    Reset();
                    return 0f;
                }

                _cooldown = Mathf.Max(0f, _cooldown - dt);
                _pulse = Mathf.MoveTowards(_pulse, 0f, dt * .85f);
                Vector3 delta = calibration * (position - _previous);
                _previous = position;
                if (!device.TryGetFeatureValue(CommonUsages.grip, out float grip) || grip < .5f)
                {
                    _gripped = false;
                    _travel = 0f;
                    return _pulse;
                }
                if (!_gripped || delta.sqrMagnitude > .14f)
                {
                    _gripped = true;
                    _travel = 0f;
                    return _pulse;
                }

                float pull = -delta.z;
                if (pull < 0f) _travel = Mathf.Max(0f, _travel + pull * 2f);
                else if (pull > dt * .18f && _cooldown == 0f) _travel += pull;
                if (_travel >= .14f)
                {
                    _travel = 0f;
                    _cooldown = .23f;
                    _pulse = 1f;
                    if (device.TryGetHapticCapabilities(out HapticCapabilities haptics) && haptics.supportsImpulse)
                        device.SendHapticImpulse(0, .22f, .075f);
                }
                return _pulse;
            }
        }
    }
}
