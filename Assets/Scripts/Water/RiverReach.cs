using Ferry.Game;
using UnityEngine;

namespace Ferry.Water
{
    // Участки рейса по длине 550 м. У причалов и в левой протоке деревни вода спокойнее.
    public static class RiverReach
    {
        private static float Village(float z) => Envelope(z, 150f, 175f, 285f, 308f);
        private static float Rapids(float z) => Envelope(z, 368f, 392f, 456f, 478f);

        public static float WaveScale(float z) => WaveScale(0f, z);

        public static float WaveScale(float x, float z)
        {
            float village = Village(z);
            float rightChannel = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(-4f, 8f, x));
            float villageWave = village * Mathf.Lerp(0.08f, 0.34f, rightChannel);
            float rapids = Rapids(z);
            return (0.83f + villageWave + 0.82f * rapids) * (GameSettings.Windy ? 1.38f : 1f);
        }

        public static Vector3 Flow(Vector3 position)
        {
            float z = position.z;
            float village = Village(z);
            float rightChannel = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(-4f, 8f, position.x));
            float rapids = Rapids(z);

            Vector3 flow = new Vector3(
                0.28f * village * rightChannel + 0.36f * rapids * Mathf.Sin(z * 0.14f),
                0f,
                0.42f * village * rightChannel + 0.52f * rapids);

            if (GameSettings.Windy)
            {
                flow *= 1.35f;
                if (z > 20f && z < 485f)
                {
                    flow += new Vector3(-0.18f * Mathf.Sin(z * 0.08f + Time.time * 0.4f), 0f, 0.10f);
                }
            }
            return flow;
        }

        public static string Name(float z)
        {
            if (z >= 475f) return "Заводь у водопада";
            if (z >= 368f) return "Ущелье порогов";
            if (z >= 305f) return "Скала Маяка";
            if (z >= 150f) return "Затопленная деревня";
            return "Тихая вода";
        }

        private static float Envelope(float x, float start, float rise, float fall, float end) =>
            Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(start, rise, x)) *
            Mathf.SmoothStep(1f, 0f, Mathf.InverseLerp(fall, end, x));
    }
}
