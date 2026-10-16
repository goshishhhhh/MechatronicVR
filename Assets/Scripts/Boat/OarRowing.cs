using UnityEngine;

namespace Ferry.Boat
{
    /// <summary>
    /// Анимация вёсел: на ходу лодка гребёт (взмах назад, лопасть в воде, возврат над водой),
    /// на стоянке вёсла лежат в уключинах. Частота гребков растёт со скоростью.
    /// Вёсла вращаются вокруг уключин: для каждого весла есть пустой объект-шарнир в точке уключины.
    /// </summary>
    public class OarRowing : MonoBehaviour
    {
        [SerializeField] private BoatController boat;
        [SerializeField] private Transform leftPivot;
        [SerializeField] private Transform rightPivot;

        [Header("Гребок")]
        [SerializeField] private float sweepDegrees = 28f;
        [SerializeField] private float dipDegrees = 24f;
        [SerializeField, Min(0.1f)] private float minStrokeHz = 0.35f;
        [SerializeField, Min(0.2f)] private float maxStrokeHz = 0.85f;
        [SerializeField, Min(0.1f)] private float speedForMaxRate = 3f;

        [Header("Покой")]
        [SerializeField] private float restSweep = -8f;
        [SerializeField] private float restLift = 6f;

        private float _phase;
        private float _rowing; // 0 — вёсла лежат, 1 — гребёт

        private void Update()
        {
            if (boat == null)
            {
                return;
            }

            float dt = Time.deltaTime;
            float speed = boat.Speed;
            float speed01 = Mathf.Clamp01(Mathf.Abs(speed) / speedForMaxRate);

            _rowing = Mathf.MoveTowards(_rowing, Mathf.Abs(speed) > 0.25f ? 1f : 0f, dt * 2.2f);

            float hz = Mathf.Lerp(minStrokeHz, maxStrokeHz, speed01);
            float direction = speed >= 0f ? 1f : -1f;
            if (_rowing > 0.01f)
            {
                _phase += direction * hz * Mathf.PI * 2f * dt;
            }

            // Взмах: cos(phase) — угол назад, sin(phase) < 0 — идёт гребок, лопасть опущена.
            float sweep = Mathf.Lerp(restSweep, sweepDegrees * Mathf.Cos(_phase), _rowing);
            float dip = Mathf.Lerp(-restLift, dipDegrees * Mathf.Clamp01(-Mathf.Sin(_phase) * 1.6f) - 4f, _rowing);

            Apply(rightPivot, +1f, sweep, dip);
            Apply(leftPivot, -1f, sweep, dip);
        }

        /// <summary>side = +1 для правого борта, −1 для левого: движение зеркальное.</summary>
        private static void Apply(Transform pivot, float side, float sweep, float dip)
        {
            if (pivot == null)
            {
                return;
            }

            pivot.localRotation = Quaternion.Euler(0f, side * sweep, -side * dip);
        }
    }
}
