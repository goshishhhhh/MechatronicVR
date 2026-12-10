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
        private float _stuckTime;
        private Vector3 _prevPos;
        private bool _hasPrevPos;
        private bool _wasInContact;

        // Сколько раз лодка ударилась о скалы.
        public int Hits { get; private set; }

        // Awake получает ссылки на компоненты того же GameObject (гарантированы через [RequireComponent]).
        private void Awake()
        {
            _motion = GetComponent<BoatMotion>();
            _controller = GetComponent<BoatController>();
        }

        public void ResetHits()
        {
            Hits = 0;
            _stuckTime = 0f;
            _wasInContact = false;
            _hasPrevPos = false;
        }

        // LateUpdate выполняется после Update BoatController: корректирует итоговую позицию при пересечении со скалами.
        private void LateUpdate()
        {
            if (GameMenu.IsBlocking || !_controller.enabled) return;
            float dt = Mathf.Min(Time.deltaTime, 0.05f);
            float movedXZ = _hasPrevPos
                ? Vector2.Distance(new Vector2(transform.position.x, transform.position.z), new Vector2(_prevPos.x, _prevPos.z))
                : 1f;

            Vector3 forward = _motion.Heading * Vector3.forward;
            Vector3 totalPush = Vector3.zero;
            float totalSumMag = 0f;
            bool hit = false;

            // До 4 итераций выталкивания: берём максимальное проникновение из 3 кругов лодки (корма, центр, нос) для каждого препятствия.
            var obstacles = Obstacle2D.All;
            for (int pass = 0; pass < 4; pass++)
            {
                Vector3 passPush = Vector3.zero;
                float passSumMag = 0f;
                Vector3 center = transform.position;
                for (int i = 0; i < obstacles.Count; i++)
                {
                    Obstacle2D obstacle = obstacles[i];
                    if (obstacle == null) continue;

                    Vector3 bestObsPush = Vector3.zero;
                    float bestPushSq = 0f;
                    for (int k = -1; k <= 1; k++)
                    {
                        Vector3 c = center + forward * (k * halfLength);
                        var c2 = new Vector2(c.x, c.z);
                        if (obstacle.ResolveCirclePush(c2, circleRadius, out Vector2 obsPush))
                        {
                            float sq = obsPush.sqrMagnitude;
                            if (sq > bestPushSq)
                            {
                                bestPushSq = sq;
                                bestObsPush = new Vector3(obsPush.x, 0f, obsPush.y);
                            }
                        }
                    }

                    if (bestPushSq > 1e-8f)
                    {
                        passPush += bestObsPush;
                        passSumMag += Mathf.Sqrt(bestPushSq);
                        hit = true;
                    }
                }

                if (passPush.sqrMagnitude < 1e-8f) break;
                passPush = Vector3.ClampMagnitude(passPush, 0.35f);
                transform.position += passPush;
                totalPush += passPush;
                totalSumMag += passSumMag;
            }

            if (!hit)
            {
                _stuckTime = Mathf.Max(0f, _stuckTime - dt * 2.5f);
                _wasInContact = false;
                _prevPos = transform.position;
                _hasPrevPos = true;
                return;
            }

            Vector3 pushDir = totalPush.sqrMagnitude > 1e-6f ? totalPush.normalized : -forward;
            _controller.OnObstacleContact(pushDir);

            bool pinched = totalSumMag > 0.03f && totalPush.magnitude < totalSumMag * 0.48f;
            bool stalled = _hasPrevPos && dt > 0.0001f && (movedXZ / dt) < 0.30f;
            if (pinched || stalled)
            {
                _stuckTime += dt;
            }
            else
            {
                _stuckTime = Mathf.Max(0f, _stuckTime - dt);
            }

            // Если лодку зажало между препятствиями (силы гасят друг друга или скорость упала), плавно выводим её к свободной воде.
            if ((pinched && _stuckTime > 0.22f) || _stuckTime > 0.65f)
            {
                Vector3 escapeDir = FindOpenEscapeDirection(transform.position, forward, transform.right);
                transform.position += escapeDir * (1.75f * dt);
            }

            // Фиксируем удар и запускаем отклик (звук, виброжилет, толчок капсулы и падение скорости) не чаще cooldown.
            float speedIntoWall = -Vector3.Dot(forward * _controller.Speed, pushDir);
            if (Time.time - _lastHit > cooldown && (speedIntoWall > 0.15f || !_wasInContact))
            {
                _lastHit = Time.time;
                Hits++;
                float side = Vector3.Dot(pushDir, transform.right);
                float forwardDot = Vector3.Dot(pushDir, forward);
                float hitStrength = Mathf.Clamp01(Mathf.Abs(_controller.Speed) / 3f);
                float pitch = -Mathf.Sign(Vector3.Dot(pushDir, forward)) * kickDegrees * 0.5f;
                _motion.Kick(pitch, -side * kickDegrees);
                Ferry.Audio.BoatAudio.Instance?.PlayHit(hitStrength);
                Ferry.Platform.HapticsBridge.Instance?.PlayHit(side, forwardDot, hitStrength);
                Ferry.Platform.PlatformBridge.Instance?.PulseImpact(side, hitStrength);
                if (speedIntoWall > 0.05f)
                {
                    _controller.Bump(speedKept);
                }
            }

            _wasInContact = true;
            _prevPos = transform.position;
            _hasPrevPos = true;
        }

        private Vector3 FindOpenEscapeDirection(Vector3 pos, Vector3 forward, Vector3 right)
        {
            Vector3[] candidates =
            {
                -forward,
                forward,
                right,
                -right,
                (-forward + right).normalized,
                (-forward - right).normalized,
                (forward + right).normalized,
                (forward - right).normalized,
            };

            Vector3 bestDir = -forward;
            float bestScore = float.MaxValue;
            var obstacles = Obstacle2D.All;
            float probeRadius = circleRadius + 0.25f;

            for (int c = 0; c < candidates.Length; c++)
            {
                Vector3 dir = new Vector3(candidates[c].x, 0f, candidates[c].z);
                if (dir.sqrMagnitude < 1e-4f) continue;
                dir.Normalize();

                Vector3 probePos = pos + dir * 1.45f;
                var p2 = new Vector2(probePos.x, probePos.z);
                float penalty = 0f;
                for (int i = 0; i < obstacles.Count; i++)
                {
                    Obstacle2D obs = obstacles[i];
                    if (obs != null && obs.ResolveCirclePush(p2, probeRadius, out Vector2 pen))
                    {
                        penalty += pen.magnitude;
                    }
                }

                // Мягкий приоритет центру русла (x = 0) и отходу назад при равенстве.
                penalty += Mathf.Abs(probePos.x) * 0.02f;
                if (Vector3.Dot(dir, -forward) > 0.5f)
                {
                    penalty -= 0.05f;
                }

                if (penalty < bestScore)
                {
                    bestScore = penalty;
                    bestDir = dir;
                }
            }

            return bestDir;
        }
    }
}
