using UnityEngine;

namespace Ferry.Game
{
    /// <summary>Живое мерцание огня: яркость и оттенок плавно «дышат» по шуму Перлина.</summary>
    [RequireComponent(typeof(Light))]
    public class FlickerLight : MonoBehaviour
    {
        [SerializeField, Range(0f, 0.6f)] private float amount = 0.14f;
        [SerializeField, Min(0.1f)] private float speed = 3.2f;
        [SerializeField] private float seed;

        private Light _light;
        private float _baseIntensity;
        private Color _baseColor;

        private void Awake()
        {
            _light = GetComponent<Light>();
            _baseIntensity = _light.intensity;
            _baseColor = _light.color;
            if (seed == 0f)
            {
                seed = Random.value * 100f;
            }
        }

        private void Update()
        {
            float t = Time.time * speed + seed;
            float slow = Mathf.PerlinNoise(t, 0.3f) - 0.5f;
            float fast = Mathf.PerlinNoise(t * 3.1f, 7.7f) - 0.5f;
            float n = slow * 1.2f + fast * 0.5f;
            float windBoost = GameSettings.Windy ? 1.45f : 1f;

            _light.intensity = _baseIntensity * (1f + n * amount * windBoost * 2f);
            // Ярче — чуть жёлтее, тусклее — краснее.
            _light.color = Color.Lerp(_baseColor, new Color(1f, 0.55f, 0.25f), Mathf.Clamp01(-n * 0.8f));
        }
    }
}
