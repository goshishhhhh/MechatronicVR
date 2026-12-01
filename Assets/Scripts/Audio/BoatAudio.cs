using Ferry.Boat;
using UnityEngine;
using Ferry.Game;

namespace Ferry.Audio
{
    // Звук игры: фоновые петли (вода, ветер, музыка), которые меняются со скоростью лодки,
    // и разовые звуки (плеск вёсел, скрип дерева, удары, шаги, причал). Остальные скрипты вызывают его
    // через Instance. Клавиша M - выключить/включить звук.
    public class BoatAudio : MonoBehaviour
    {
        public static BoatAudio Instance { get; private set; }

        [Header("Источники")]
        [SerializeField] private BoatController boat;
        [SerializeField] private BoatMotion motion;

        [Header("Петли")]
        [SerializeField] private AudioClip waterAmbience;
        [SerializeField] private AudioClip windAmbience;
        [SerializeField] private AudioClip music;

        [Header("Разовые звуки")]
        [SerializeField] private AudioClip[] oarSplashes;
        [SerializeField] private AudioClip[] oarCreaks;
        [SerializeField] private AudioClip[] hullCreaks;
        [SerializeField] private AudioClip[] footsteps;
        [SerializeField] private AudioClip[] hitWoods;
        [SerializeField] private AudioClip dockThump;
        [SerializeField] private AudioClip spill;
        [SerializeField] private AudioClip chime;

        [Header("Громкость")]
        [SerializeField, Range(0f, 1f)] private float musicVolume = 0.26f;

        private const int PoolSize = 10;

        private AudioSource _water;
        private AudioSource _wind;
        private AudioSource _music;
        private AudioSource _motor;
        private AudioClip _motorClip;
        private AudioSource[] _pool;
        private int _poolIndex;
        private float _nextCreak;
        private float _windSeed;
        private float _motorSmooth;

        private void Awake()
        {
            Instance = this;
            _windSeed = Random.value * 100f;

            _water = CreateLoop("WaterAmbience", waterAmbience, 0.5f);
            _wind = CreateLoop("WindAmbience", windAmbience, 0.3f);
            _music = CreateLoop("Music", music, musicVolume);
            _motorClip = CreateMotorClip();
            _motor = CreateLoop("MotorAmbience", _motorClip, 0f);

            _pool = new AudioSource[PoolSize];
            for (int i = 0; i < PoolSize; i++)
            {
                _pool[i] = CreateSource("OneShot" + i, spatial: 1f, maxDistance: 45f);
            }

            _music.GetComponent<AudioLevel>().Music = true;
            _music.ignoreListenerPause = true;
            _nextCreak = Time.time + 3f;
        }

        private void OnDestroy()
        {
            if (_motorClip != null)
            {
                Destroy(_motorClip);
                _motorClip = null;
            }
            if (Instance == this)
            {
                Instance = null;
            }

        }

        private static AudioClip CreateMotorClip()
        {
            const int sampleRate = 22050;
            const int samples = sampleRate;
            var data = new float[samples];
            for (int i = 0; i < samples; i++)
            {
                float t = i / (float)sampleRate;
                float s1 = Mathf.Sin(2f * Mathf.PI * 82f * t);
                float s2 = Mathf.Sin(2f * Mathf.PI * 164f * t) * 0.45f;
                float s3 = Mathf.Sin(2f * Mathf.PI * 246f * t) * 0.2f;
                data[i] = (s1 + s2 + s3) * 0.25f;
            }
            var clip = AudioClip.Create("ElectricMotorLoop", samples, 1, sampleRate, false);
            clip.SetData(data, 0);
            return clip;
        }

        private AudioSource CreateSource(string name, float spatial, float maxDistance)
        {
            var go = new GameObject(name);
            go.transform.SetParent(transform, false);
            var s = go.AddComponent<AudioSource>();
            s.playOnAwake = false;
            s.spatialBlend = spatial;
            s.rolloffMode = AudioRolloffMode.Linear;
            s.minDistance = 2f;
            s.maxDistance = maxDistance;
            return s;
        }

        private AudioSource CreateLoop(string name, AudioClip clip, float volume)
        {
            AudioSource s = CreateSource(name, spatial: 0f, maxDistance: 500f);
            s.clip = clip;
            s.loop = true;
            AudioLevel.SetVolume(s, volume);
            if (clip != null)
            {
                s.timeSamples = Random.Range(0, clip.samples);
                s.Play();
            }

            return s;
        }

        private void Update()
        {
            float speed01 = boat != null ? Mathf.Clamp01(Mathf.Abs(boat.Speed) / 3f) : 0f;
            float gust = Mathf.PerlinNoise(Time.time * 0.15f + _windSeed, 0.7f);

            bool windy = GameSettings.Windy;
            AudioLevel.SetVolume(_water, Mathf.Lerp(0.55f, 1f, speed01) + (windy ? 0.10f : 0f));
            _water.pitch = Mathf.Lerp(0.97f, 1.06f, speed01);
            AudioLevel.SetVolume(_wind, 0.18f + gust * 0.35f + speed01 * 0.3f + (windy ? 0.24f : 0f));
            _wind.pitch = windy ? 1.12f : 1f;
            AudioLevel.SetVolume(_music, musicVolume);

            if (_motor != null)
            {
                float targetMotor = boat != null && boat.MotorActive && !GameMenu.IsBlocking ? boat.MotorThrottle : 0f;
                _motorSmooth = Mathf.Lerp(_motorSmooth, targetMotor, 1f - Mathf.Exp(-8f * Time.deltaTime));
                AudioLevel.SetVolume(_motor, _motorSmooth * 0.24f);
                _motor.pitch = Mathf.Lerp(0.82f, 1.24f, _motorSmooth);
            }

            if (!GameMenu.IsBlocking) UpdateHullCreak(speed01);
        }

        private void UpdateHullCreak(float speed01)
        {
            if (hullCreaks == null || hullCreaks.Length == 0 || Time.time < _nextCreak || motion == null)
            {
                return;
            }

            float tilt = Mathf.Max(Mathf.Abs(motion.RollDeg), Mathf.Abs(motion.PitchDeg));
            _nextCreak = Time.time + Random.Range(3.5f, 8f) / (1f + tilt * 0.12f);
            if (speed01 < 0.1f && tilt < 3f)
            {
                return;
            }

            float volume = Mathf.Clamp01(0.18f + speed01 * 0.2f + tilt * 0.03f);
            PlayAt(hullCreaks[Random.Range(0, hullCreaks.Length)], motion.transform.position, volume, Random.Range(0.92f, 1.06f));
        }

        // ------------------------------------------------------------------ события

        public void PlayAt(AudioClip clip, Vector3 position, float volume = 1f, float pitch = 1f)
        {
            if (clip == null || GameMenu.IsBlocking)
            {
                return;
            }

            AudioSource s = _pool[_poolIndex];
            _poolIndex = (_poolIndex + 1) % PoolSize;
            s.transform.position = position;
            s.pitch = pitch;
            AudioLevel.SetVolume(s, volume);
            s.clip = clip;
            s.Play();
        }

        private static AudioClip Pick(AudioClip[] clips) =>
            clips != null && clips.Length > 0 ? clips[Random.Range(0, clips.Length)] : null;

        // Лопасть вошла в воду. strength 0..1 - сила гребка.
        public void PlaySplash(Vector3 position, float strength)
        {
            PlayAt(Pick(oarSplashes), position, Mathf.Lerp(0.3f, 0.85f, strength), Random.Range(0.9f, 1.12f));
            if (Random.value < 0.5f)
            {
                PlayAt(Pick(oarCreaks), position + Vector3.up * 0.5f, Mathf.Lerp(0.15f, 0.4f, strength), Random.Range(0.9f, 1.1f));
            }
        }

        public void PlayHit(float strength) =>
            PlayAt(Pick(hitWoods), motion != null ? motion.transform.position : transform.position, Mathf.Lerp(0.55f, 1f, strength), Random.Range(0.9f, 1.05f));

        public void PlaySpill() =>
            PlayAt(spill, motion != null ? motion.transform.position : transform.position, 0.8f);

        public void PlayDock(Vector3 position) => PlayAt(dockThump, position, 0.9f);

        public void PlayChime() => PlayAt(chime, motion != null ? motion.transform.position : transform.position, 0.9f);

        public void PlayFootstep(Vector3 position) =>
            PlayAt(Pick(footsteps), position, Random.Range(0.45f, 0.65f), Random.Range(0.92f, 1.08f));
    }
}
