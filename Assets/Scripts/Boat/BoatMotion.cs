using Ferry.Water;
using UnityEngine;

namespace Ferry.Boat
{
    /// <summary>
    /// Лодка на волнах: по четырём точкам корпуса берёт высоту воды,
    /// строит плоскость и плавно наклоняет лодку. Кинематика вместо Rigidbody —
    /// так движение предсказуемо и комфортно для VR и платформы.
    /// </summary>
    public class BoatMotion : MonoBehaviour
    {
        [Header("Геометрия опоры")]
        [SerializeField] private float halfLength = 1.8f;
        [SerializeField] private float halfWidth = 0.6f;
        [SerializeField] private float draftOffset = -0.02f;

        [Header("Отклик")]
        [SerializeField, Min(0.1f)] private float tiltSmoothing = 4f;
        [SerializeField, Min(0.1f)] private float heaveSmoothing = 6f;
        [SerializeField, Range(0f, 1.5f)] private float tiltGain = 1f;

        private float _yaw;
        private float _heave;
        private Quaternion _tilt = Quaternion.identity;
        private Vector2 _kick; // (тангаж, крен) от ударов, градусы, затухает сам

        /// <summary>Резко качнуть лодку (удар о скалу). Углы в градусах, затухают за пару секунд.</summary>
        public void Kick(float pitchDeg, float rollDeg) => _kick += new Vector2(pitchDeg, rollDeg);

        private Vector2 _bias; // постоянный наклон от баланса (тангаж, крен), градусы

        /// <summary>Задать постоянный наклон: крен положительный — правый борт вверх.</summary>
        public void SetBias(float pitchDeg, float rollDeg) => _bias = new Vector2(pitchDeg, rollDeg);

        /// <summary>Тангаж, градусы. Положительный — нос вверх.</summary>
        public float PitchDeg { get; private set; }

        /// <summary>Крен, градусы. Положительный — правый борт вверх.</summary>
        public float RollDeg { get; private set; }

        /// <summary>Курс лодки без учёта наклона на волнах.</summary>
        public Quaternion Heading => Quaternion.Euler(0f, _yaw, 0f);

        /// <summary>Повернуть лодку по курсу на указанное число градусов.</summary>
        public void AddYaw(float degrees) => _yaw = Mathf.Repeat(_yaw + degrees, 360f);

        private void Awake()
        {
            _yaw = transform.eulerAngles.y;
            _heave = transform.position.y;
        }

        private void Update()
        {
            if (Ferry.Game.GameMenu.IsBlocking) return;
            float dt = Time.deltaTime;
            Quaternion heading = Quaternion.Euler(0f, _yaw, 0f);
            Vector3 pos = transform.position;
            float t = Time.time;

            Vector3 bow = Sample(pos + heading * new Vector3(0f, 0f, halfLength), t);
            Vector3 stern = Sample(pos + heading * new Vector3(0f, 0f, -halfLength), t);
            Vector3 port = Sample(pos + heading * new Vector3(-halfWidth, 0f, 0f), t);
            Vector3 starboard = Sample(pos + heading * new Vector3(halfWidth, 0f, 0f), t);

            Vector3 forward = (bow - stern).normalized;
            Vector3 right = (starboard - port).normalized;
            Vector3 up = Vector3.Cross(forward, right).normalized;

            Quaternion targetTilt = Quaternion.FromToRotation(Vector3.up, Vector3.Slerp(Vector3.up, up, tiltGain * Ferry.Game.GameSettings.Rocking));

            if (_kick.sqrMagnitude > 0.0001f)
            {
                Quaternion kickLocal = Quaternion.Euler(_kick.x * Ferry.Game.GameSettings.Rocking, 0f, _kick.y * Ferry.Game.GameSettings.Rocking);
                targetTilt = heading * kickLocal * Quaternion.Inverse(heading) * targetTilt;
                _kick = Vector2.Lerp(_kick, Vector2.zero, 1f - Mathf.Exp(-2.5f * dt));
            }

            if (_bias.sqrMagnitude > 0.0001f)
            {
                targetTilt = heading * Quaternion.Euler(_bias.x, 0f, _bias.y) * Quaternion.Inverse(heading) * targetTilt;
            }
            float targetHeave = (bow.y + stern.y + port.y + starboard.y) * 0.25f + draftOffset;

            _tilt = Quaternion.Slerp(_tilt, targetTilt, 1f - Mathf.Exp(-tiltSmoothing * dt));
            _heave = Mathf.Lerp(_heave, targetHeave, 1f - Mathf.Exp(-heaveSmoothing * dt));

            transform.SetPositionAndRotation(new Vector3(pos.x, _heave, pos.z), _tilt * heading);

            Vector3 f = transform.forward;
            Vector3 r = transform.right;
            PitchDeg = Mathf.Asin(Mathf.Clamp(f.y, -1f, 1f)) * Mathf.Rad2Deg;
            RollDeg = Mathf.Asin(Mathf.Clamp(r.y, -1f, 1f)) * Mathf.Rad2Deg;
        }

        private static Vector3 Sample(Vector3 p, float t)
        {
            p.y = WaveField.Height(p.x, p.z, t);
            return p;
        }
    }
}
