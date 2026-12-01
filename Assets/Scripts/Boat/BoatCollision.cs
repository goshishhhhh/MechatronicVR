using Ferry.Game;
using UnityEngine;

namespace Ferry.Boat
{
    // Столкновения лодки со скалами. Корпус - три круга (нос, середина, корма).
    // При ударе лодку отталкивает, скорость падает, корпус качнуло. Физики Unity не требуется.
    [RequireComponent(typeof(BoatMotion), typeof(BoatController))]
    public class BoatCollision : MonoBehaviour
    {
        [SerializeField] private float halfLength = 1.5f;
        [SerializeField] private float circleRadius = 0.75f;
        [SerializeField, Range(0f, 1f)] private float speedKept = 0.25f;
        [SerializeField] private float kickDegrees = 5f;
        [SerializeField, Min(0.1f)] private float cooldown = 1.0f;

        private BoatMotion _motion;
        private BoatController _controller;
        private float _lastHit = -10f;

        // Сколько раз лодка ударилась о скалы.
        public int Hits { get; private set; }

        private void Awake()
        {
            _motion = GetComponent<BoatMotion>();
            _controller = GetComponent<BoatController>();
        }

        public void ResetHits() => Hits = 0;

        private void LateUpdate()
        {
            if (GameMenu.IsBlocking || !_controller.enabled) return;
            Vector3 forward = _motion.Heading * Vector3.forward;
            Vector3 totalPush = Vector3.zero;
            bool hit = false;

            for (int pass = 0; pass < 2; pass++)
            {
                Vector3 passPush = Vector3.zero;
                Vector3 center = transform.position;
                for (int k = -1; k <= 1; k++)
                {
                    Vector3 c = center + forward * (k * halfLength);
                    var c2 = new Vector2(c.x, c.z);
                    var obstacles = Obstacle2D.All;
                    for (int i = 0; i < obstacles.Count; i++)
                    {
                        Obstacle2D obstacle = obstacles[i];
                        if (obstacle != null && obstacle.ResolveCirclePush(c2, circleRadius, out Vector2 obsPush))
                        {
                            passPush += new Vector3(obsPush.x, 0f, obsPush.y);
                            hit = true;
                        }
                    }
                }

                if (passPush.sqrMagnitude < 1e-6f) break;
                transform.position += passPush;
                totalPush += passPush;
            }

            if (!hit)
            {
                return;
            }

            Vector3 push = totalPush;

            if (Time.time - _lastHit > cooldown)
            {
                _lastHit = Time.time;
                Hits++;
                Vector3 pushDir = push.normalized;
                float side = Vector3.Dot(pushDir, transform.right);
                float forwardDot = Vector3.Dot(pushDir, forward);
                float hitStrength = Mathf.Clamp01(Mathf.Abs(_controller.Speed) / 3f);
                float pitch = -Mathf.Sign(Vector3.Dot(push, forward)) * kickDegrees * 0.5f;
                _motion.Kick(pitch, -side * kickDegrees);
                Ferry.Audio.BoatAudio.Instance?.PlayHit(hitStrength);
                Ferry.Platform.HapticsBridge.Instance?.PlayHit(side, forwardDot, hitStrength);
                _controller.Bump(speedKept);
            }
        }
    }
}
