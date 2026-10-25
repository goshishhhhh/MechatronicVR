using Ferry.Boat;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Ferry.Audio
{
    /// <summary>
    /// Звук игры: фоновые петли (вода, ветер, музыка), которые меняются со скоростью лодки,
    /// и разовые звуки (плеск вёсел, скрип дерева, удары, шаги, причал). Остальные скрипты вызывают его
    /// через <see cref="Instance"/>. Клавиша M — выключить/включить звук.
    /// </summary>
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
        [SerializeField, Range(0f, 1f)] private float masterVolume = 1f;
        [SerializeField, Range(0f, 1f)] private float musicVolume = 0.26f;

        private const int PoolSize = 10;

        private AudioSource _water;
        private AudioSource _wind;
        private AudioSource _music;
        private AudioSource[] _pool;
        private int _poolIndex;
        private InputAction _mute;
        private bool _muted;
        private float _nextCreak;
        private float _windSeed;

        private void Awake()
        {
            Instance = this;
            _windSeed = Random.value * 100f;

            _water = CreateLoop("WaterAmbience", waterAmbience, 0.5f);
            _wind = CreateLoop("WindAmbience", windAmbience, 0.3f);
            _music = CreateLoop("Music", music, musicVolume);

            _pool = new AudioSource[PoolSize];
            for (int i = 0; i < PoolSize; i++)
            {
                _pool[i] = CreateSource("OneShot" + i, spatial: 1f, maxDistance: 45f);
            }

            _mute = new InputAction("Mute", InputActionType.Button, "<Keyboard>/m");
            _nextCreak = Time.time + 3f;
        }

        private void OnEnable() => _mute.Enable();

        private void OnDisable() => _mute.Disable();

        private void OnDestroy()
        {
            _mute.Dispose();
            if (Instance == this)
            {
                Instance = null;
            }

            AudioListener.volume = 1f;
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
            s.volume = volume;
            if (clip != null)
            {
                s.timeSamples = Random.Range(0, clip.samples);
                s.Play();
            }

            return s;
        }

        private void Update()
        {
            if (_mute.WasPressedThisFrame())
            {
                _muted = !_muted;
            }

            AudioListener.volume = _muted ? 0f : masterVolume;

            float speed01 = boat != null ? Mathf.Clamp01(Mathf.Abs(boat.Speed) / 3f) : 0f;
            float gust = Mathf.PerlinNoise(Time.time * 0.15f + _windSeed, 0.7f);

            _water.volume = Mathf.Lerp(0.55f, 1f, speed01);
            _water.pitch = Mathf.Lerp(0.97f, 1.06f, speed01);
            _wind.volume = 0.18f + gust * 0.35f + speed01 * 0.3f;
            _music.volume = musicVolume;

            UpdateHullCreak(speed01);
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
            if (clip == null)
            {
                return;
            }

            AudioSource s = _pool[_poolIndex];
            _poolIndex = (_poolIndex + 1) % PoolSize;
            s.transform.position = position;
            s.pitch = pitch;
            s.volume = volume;
            s.clip = clip;
            s.Play();
        }

        private static AudioClip Pick(AudioClip[] clips) =>
            clips != null && clips.Length > 0 ? clips[Random.Range(0, clips.Length)] : null;

        /// <summary>Лопасть вошла в воду. strength 0…1 — сила гребка.</summary>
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
