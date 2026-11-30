using Ferry.Game;
using UnityEngine;

namespace Ferry.Boat
{
    /// <summary>
    /// Физичное покачивание носового фонаря как маятника на подвесе: реагирует на крен,
    /// тангаж, повороты лодки и порывы ветра. Не меняет иерархию Lantern_Glass.
    /// </summary>
    public class LanternSway : MonoBehaviour
    {
        [SerializeField] private BoatMotion motion;
        [SerializeField] private BoatController controller;
        [SerializeField] private Transform glass;
        [SerializeField] private Transform lamp;
        [SerializeField] private float hookOffsetY = 0.14f;

        private Vector3 _glassBasePos;
        private Quaternion _glassBaseRot;
        private Vector3 _lampBasePos;
        private bool _captured;

        private Vector2 _angle;
        private Vector2 _velocity;
        private float _prevRoll;
        private float _prevPitch;
        private float _seed;

        private void Start()
        {
            _seed = Random.value * 40f;
            if (glass != null)
            {
                _glassBasePos = glass.localPosition;
                _glassBaseRot = glass.localRotation;
            }
            if (lamp != null)
            {
                _lampBasePos = lamp.localPosition;
            }
            if (motion != null)
            {
                _prevRoll = motion.RollDeg;
                _prevPitch = motion.PitchDeg;
            }
            _captured = true;
        }

        private bool _wasBlocking;

        private void LateUpdate()
        {
            if (!_captured) return;
            bool blocking = GameMenu.IsBlocking;
            if (blocking)
            {
                _wasBlocking = true;
                return;
            }

            float dt = Mathf.Min(Time.deltaTime, 0.05f);
            if (dt <= 0.0001f) return;

            float roll = motion != null ? motion.RollDeg : 0f;
            float pitch = motion != null ? motion.PitchDeg : 0f;
            if (_wasBlocking)
            {
                _wasBlocking = false;
                _prevRoll = roll;
                _prevPitch = pitch;
            }

            float dRoll = Mathf.Clamp((roll - _prevRoll) / dt, -120f, 120f);
            float dPitch = Mathf.Clamp((pitch - _prevPitch) / dt, -120f, 120f);
            _prevRoll = roll;
            _prevPitch = pitch;

            float turn = controller != null ? controller.TurnInput * Mathf.Clamp01(Mathf.Abs(controller.Speed) / 2.2f) : 0f;
            float windy = GameSettings.Windy ? 1f : 0f;
            float windX = (Mathf.PerlinNoise(Time.time * 1.4f + _seed, 0.2f) - 0.5f) * (2.5f + windy * 8.5f);
            float windZ = (Mathf.PerlinNoise(0.7f, Time.time * 1.6f + _seed) - 0.5f) * (2.0f + windy * 7.5f);

            // Пружина-маятник с затуханием (локальные углы вокруг подвеса).
            Vector2 target = new Vector2(-pitch * 0.45f, -roll * 0.55f);
            Vector2 drive = new Vector2(
                -dPitch * 0.14f + windZ,
                -dRoll * 0.18f - turn * 18f + windX);

            const float stiffness = 26f;
            const float damping = 3.8f;
            Vector2 accel = (target - _angle) * stiffness + drive - _velocity * damping;
            _velocity += accel * dt;
            _angle += _velocity * dt;
            _angle.x = Mathf.Clamp(_angle.x, -16f, 16f);
            _angle.y = Mathf.Clamp(_angle.y, -18f, 18f);

            if (glass != null)
            {
                // Корпус фонаря закреплён на стойке: лёгкая вибрация стекла без выхода за металлические крышки.
                Quaternion sway = Quaternion.Euler(
                    Mathf.Clamp(_angle.x * 0.06f, -1.2f, 1.2f),
                    0f,
                    Mathf.Clamp(_angle.y * 0.06f, -1.2f, 1.2f));
                Vector3 hook = new Vector3(0f, hookOffsetY, 0f);
                glass.localRotation = _glassBaseRot * sway;
                glass.localPosition = _glassBasePos + hook - sway * hook;
            }

            if (lamp != null)
            {
                Vector3 swayOffset = new Vector3(
                    Mathf.Clamp(-Mathf.Sin(_angle.y * Mathf.Deg2Rad) * 0.11f, -0.035f, 0.035f),
                    0f,
                    Mathf.Clamp(Mathf.Sin(_angle.x * Mathf.Deg2Rad) * 0.11f, -0.035f, 0.035f));
                lamp.localPosition = _lampBasePos + swayOffset;
            }
        }
    }
}
