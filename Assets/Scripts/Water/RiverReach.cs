using Ferry.Game;
using UnityEngine;

namespace Ferry.Water
{
    /// <summary>Участки рейса. У причалов остаётся тихая вода.</summary>
    public static class RiverReach
    {
        private static float Current(float z) => Envelope(z, 124f, 139f, 156f, 171f);
        private static float Rapids(float z) => Envelope(z, 163f, 179f, 199f, 218f);

        public static float WaveScale(float z) =>
            (.83f + .32f * Current(z) + .78f * Rapids(z)) * (GameSettings.Windy ? 1.38f : 1f);

        public static Vector3 Flow(Vector3 position)
        {
            float current = Current(position.z);
            float rapids = Rapids(position.z);
            Vector3 flow = new Vector3(-.43f * current + .34f * rapids * Mathf.Sin(position.z * .17f),
                0f, .38f * current + .48f * rapids);
            if (GameSettings.Windy)
            {
                flow *= 1.35f;
                if (position.z > 20f && position.z < 222f)
                {
                    flow += new Vector3(-0.18f * Mathf.Sin(position.z * 0.09f + Time.time * 0.4f), 0f, 0.10f);
                }
            }
            return flow;
        }

        public static string Name(float z)
        {
            if (z >= 218f) return "Заводь у водопада";
            if (z >= 170f) return "Пороги";
            if (z >= 124f) return "Быстрое течение";
            return "Тихая вода";
        }

        private static float Envelope(float x, float start, float rise, float fall, float end) =>
            Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(start, rise, x)) *
            Mathf.SmoothStep(1f, 0f, Mathf.InverseLerp(fall, end, x));
    }
}
