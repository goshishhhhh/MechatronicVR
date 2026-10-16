using Ferry.Water;
using UnityEngine;

namespace Ferry.Game
{
    /// <summary>Объект покачивается на волнах: буи, бочки и прочее.</summary>
    public class FloatOnWaves : MonoBehaviour
    {
        [SerializeField] private float heightOffset;
        [SerializeField, Min(0f)] private float tiltGain = 2.2f;

        private Vector3 _basePosition;
        private Quaternion _baseRotation;

        private void Start()
        {
            _basePosition = transform.position;
            _baseRotation = transform.rotation;
        }

        private void Update()
        {
            float t = Time.time;
            Vector3 p = _basePosition;
            float h = WaveField.Height(p.x, p.z, t);
            float hx = WaveField.Height(p.x + 0.8f, p.z, t) - WaveField.Height(p.x - 0.8f, p.z, t);
            float hz = WaveField.Height(p.x, p.z + 0.8f, t) - WaveField.Height(p.x, p.z - 0.8f, t);

            transform.position = new Vector3(p.x, h + heightOffset, p.z);
            transform.rotation = Quaternion.Euler(-hz * tiltGain * Mathf.Rad2Deg * 0.3f, 0f, hx * tiltGain * Mathf.Rad2Deg * 0.3f) * _baseRotation;
        }
    }
}
