using Ferry.Audio;
using UnityEngine;

namespace Ferry.Game
{
    public sealed class MillSails : MonoBehaviour
    {
        private float _accumDeg;
        private Transform _listener;

        private void Update()
        {
            if (GameMenu.IsBlocking) return;
            float speed = GameSettings.Windy ? 25f + Mathf.Sin(Time.time * 0.9f) * 5f : 12f;
            float step = speed * Time.deltaTime;
            transform.Rotate(0f, 0f, step, Space.Self);

            _accumDeg += step;
            if (_accumDeg < 90f) return;
            _accumDeg -= 90f;

            if (_listener == null && Camera.main != null) _listener = Camera.main.transform;
            if (_listener != null && (transform.position - _listener.position).sqrMagnitude <= 42f * 42f)
            {
                BoatAudio.Instance?.PlayMillCreak(transform.position);
            }
        }
    }
}
