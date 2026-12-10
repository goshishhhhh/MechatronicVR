using Ferry.Boat;
using Ferry.Water;
using UnityEngine;

namespace Ferry.Game
{
    // Медленно плывущая по течению коряга с безопасным возвратом в начало участка вдали от лодки.
    public sealed class DriftingLog : MonoBehaviour
    {
        [SerializeField] private float driftSpeed = 0.65f;
        [SerializeField] private float spanLength = 42f;
        [SerializeField] private float yawSwayDeg = 12f;
        [SerializeField] private float heightOffset = -0.02f;

        private Vector3 _origin;
        private Quaternion _baseRot;
        private float _offset;
        private float _phase;
        private Transform _boat;
        private bool _waitingWrap;

        private void Start()
        {
            _origin = transform.position;
            _baseRot = transform.rotation;
            _phase = (transform.position.x * 0.37f + transform.position.z * 0.19f);
            var motion = FindAnyObjectByType<BoatMotion>();
            _boat = motion != null ? motion.transform : null;
        }

        private void Update()
        {
            if (GameMenu.IsBlocking) return;
            float dt = Mathf.Min(Time.deltaTime, 0.05f);

            if (!_waitingWrap)
            {
                _offset += driftSpeed * dt;
                if (_offset >= spanLength)
                {
                    _waitingWrap = true;
                }
            }

            if (_waitingWrap)
            {
                bool boatFar = _boat == null || (Vector3.Distance(_boat.position, _origin) > 18f
                    && Vector3.Distance(_boat.position, transform.position) > 18f);
                if (boatFar)
                {
                    _offset = 0f;
                    _waitingWrap = false;
                }
            }

            float t = Time.time + _phase;
            float wx = _origin.x + Mathf.Sin(t * 0.32f) * 0.55f;
            float wz = _origin.z + _offset;
            float wy = WaveField.Height(wx, wz, Time.time) + heightOffset;

            float roll = (WaveField.Height(wx + 0.6f, wz, Time.time) - WaveField.Height(wx - 0.6f, wz, Time.time)) * 26f;
            float pitch = (WaveField.Height(wx, wz + 0.6f, Time.time) - WaveField.Height(wx, wz - 0.6f, Time.time)) * 22f;
            float yaw = Mathf.Sin(t * 0.25f) * yawSwayDeg;

            transform.position = new Vector3(wx, wy, wz);
            transform.rotation = Quaternion.Euler(-pitch, yaw, roll) * _baseRot;
        }
    }
}
