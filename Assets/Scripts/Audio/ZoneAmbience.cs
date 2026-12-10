using Ferry.Boat;
using Ferry.Water;
using UnityEngine;

namespace Ferry.Audio
{
    // Зональный ночной эмбиент: сверчки на тихих плёсах и гул порогов вдоль течения реки.
    public class ZoneAmbience : MonoBehaviour
    {
        [SerializeField] private BoatController boat;

        private AudioSource _crickets;
        private AudioSource _rapids;
        private AudioClip _cricketsClip;
        private AudioClip _rapidsClip;
        private float _cricketVol;
        private float _rapidsVol;

        private void Awake()
        {
            if (boat == null) boat = FindAnyObjectByType<BoatController>();
            _cricketsClip = CreateCricketsLoop();
            _rapidsClip = CreateRapidsLoop();
            _crickets = CreateBed("CricketsBed", _cricketsClip);
            _rapids = CreateBed("RapidsBed", _rapidsClip);
        }

        private void OnDestroy()
        {
            if (_cricketsClip != null) Destroy(_cricketsClip);
            if (_rapidsClip != null) Destroy(_rapidsClip);
            _cricketsClip = null;
            _rapidsClip = null;
        }

        private AudioSource CreateBed(string name, AudioClip clip)
        {
            var go = new GameObject(name);
            go.transform.SetParent(transform, false);
            var s = go.AddComponent<AudioSource>();
            s.playOnAwake = false;
            s.loop = true;
            s.spatialBlend = 0f;
            s.clip = clip;
            AudioLevel.SetVolume(s, 0f);
            if (clip != null)
            {
                s.timeSamples = Random.Range(0, clip.samples);
                s.Play();
            }
            return s;
        }

        private void Update()
        {
            if (boat == null || Ferry.Game.GameMenu.IsBlocking) return;
            float z = boat.transform.position.z;
            float dt = Mathf.Min(Time.deltaTime, 0.05f);

            float villageSwirl = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(155f, 185f, z))
                * Mathf.SmoothStep(1f, 0f, Mathf.InverseLerp(285f, 308f, z)) * 0.25f;
            float rapidsEnv = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(366f, 392f, z))
                * Mathf.SmoothStep(1f, 0f, Mathf.InverseLerp(455f, 478f, z));
            float basinRush = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(468f, 512f, z)) * 0.45f;
            float targetRapids = Mathf.Clamp01(villageSwirl + rapidsEnv * 0.36f + basinRush * 0.24f);

            float calmStart = z < 160f ? 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(140f, 162f, z)) : 0f;
            float lighthousePocket = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(312f, 330f, z))
                * Mathf.SmoothStep(1f, 0f, Mathf.InverseLerp(355f, 374f, z)) * 0.75f;
            float basinCalm = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(485f, 512f, z)) * 0.5f;
            float calmZone = calmStart + lighthousePocket + basinCalm;
            float targetCrickets = Mathf.Clamp01(calmZone) * (Ferry.Game.GameSettings.Windy ? 0.05f : 0.16f);

            float k = 1f - Mathf.Exp(-2.2f * dt);
            _cricketVol = Mathf.Lerp(_cricketVol, targetCrickets, k);
            _rapidsVol = Mathf.Lerp(_rapidsVol, targetRapids, k);

            if (_crickets != null) AudioLevel.SetVolume(_crickets, _cricketVol);
            if (_rapids != null) AudioLevel.SetVolume(_rapids, _rapidsVol);
        }

        private static AudioClip CreateCricketsLoop()
        {
            const int sr = 22050;
            const int len = sr * 4;
            var data = new float[len];
            // Несколько коротких серий стрекота с естественными паузами внутри 4-секундной петли.
            float[] centers = { 0.35f, 1.12f, 2.05f, 3.18f };
            float[] freqs = { 4180f, 4340f, 4120f, 4420f };
            for (int c = 0; c < centers.Length; c++)
            {
                int pulses = 4 + (c % 2);
                for (int p = 0; p < pulses; p++)
                {
                    float start = centers[c] + p * 0.068f;
                    int s0 = Mathf.RoundToInt(start * sr);
                    int dur = Mathf.RoundToInt(0.036f * sr);
                    float freq = freqs[c];
                    for (int i = 0; i < dur; i++)
                    {
                        int idx = (s0 + i) % len;
                        float u = i / (float)dur;
                        float env = Mathf.Sin(Mathf.PI * u);
                        float t = idx / (float)sr;
                        data[idx] += Mathf.Sin(2f * Mathf.PI * freq * t) * env * 0.18f;
                    }
                }
            }
            var clip = AudioClip.Create("CricketsAmbienceLoop", len, 1, sr, false);
            clip.SetData(data, 0);
            return clip;
        }

        private static AudioClip CreateRapidsLoop()
        {
            const int sr = 22050;
            const int len = sr * 3;
            var data = new float[len];
            uint rng = 0x6C078965u;
            float lp1 = 0f, lp2 = 0f;
            for (int i = -128; i < len; i++)
            {
                rng = rng * 1664525u + 1013904223u;
                float white = ((rng >> 8) / 16777216f) * 2f - 1f;
                lp1 += (white - lp1) * 0.12f;
                lp2 += (lp1 - lp2) * 0.08f;
                if (i >= 0)
                {
                    float t = i / (float)sr;
                    float surge = 0.78f + 0.22f * Mathf.Sin(2f * Mathf.PI * (t / 1.5f));
                    data[i] = lp2 * surge * 0.42f;
                }
            }
            var clip = AudioClip.Create("RapidsAmbienceLoop", len, 1, sr, false);
            clip.SetData(data, 0);
            return clip;
        }
    }
}
