using UnityEngine;

namespace Ferry.Water
{
    /// <summary>
    /// Единое описание волн. Поверхность воды и лодка читают высоту отсюда,
    /// поэтому визуально и физически они всегда согласованы.
    /// </summary>
    public static class WaveField
    {
        public struct Wave
        {
            public Vector2 direction;
            public float amplitude;
            public float wavelength;
            public float speed;

            public Wave(float angleDeg, float amplitude, float wavelength, float speed)
            {
                float a = angleDeg * Mathf.Deg2Rad;
                direction = new Vector2(Mathf.Cos(a), Mathf.Sin(a));
                this.amplitude = amplitude;
                this.wavelength = wavelength;
                this.speed = speed;
            }
        }

        private static readonly Wave[] Waves =
        {
            new Wave(20f, 0.16f, 14f, 1.6f),
            new Wave(75f, 0.09f, 7.5f, 1.1f),
            new Wave(-40f, 0.05f, 3.6f, 0.8f),
            new Wave(130f, 0.035f, 5.5f, 0.9f),
            new Wave(-115f, 0.025f, 4.6f, 1.15f),
        };

        /// <summary>Общий множитель высоты волн: 0 — штиль, 1 — норма, 2 — шторм.</summary>
        public static float Intensity = 1f;

        public static float Height(float x, float z, float time)
        {
            float h = 0f;
            for (int i = 0; i < Waves.Length; i++)
            {
                Wave w = Waves[i];
                float k = 2f * Mathf.PI / w.wavelength;
                float phase = k * (w.direction.x * x + w.direction.y * z) - w.speed * time * k;
                h += w.amplitude * Mathf.Sin(phase);
            }
            return h * Intensity;
        }
    }
}
