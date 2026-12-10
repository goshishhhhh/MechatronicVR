using Ferry.Boat;
using Ferry.Water;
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

        // [Header] делит аудиополя в Инспекторе на блоки: ссылки, фоновые петли, разовые эффекты и громкость.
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
        private AudioSource _tensionDrone;
        private AudioSource _uiSource;
        private AudioLowPassFilter _musicFilter;
        private AudioClip _motorClip;
        private AudioClip _tensionClip;
        private AudioClip _uiMoveClip;
        private AudioClip _uiConfirmClip;
        private AudioClip _uiBackClip;
        private AudioClip[] _voiceClipsA;
        private AudioClip[] _voiceClipsB;
        private AudioClip _lanternSnuffClip;
        private AudioClip _matchStrikeClip;
        private AudioClip _waterDripClip;
        private AudioClip _fishSplashClip;
        private AudioClip _owlHootClip;
        private AudioSource[] _pool;
        private int _poolIndex;
        private float _nextCreak;
        private float _windSeed;
        private float _motorSmooth;
        private float _dangerSmooth;
        private float _hitTension;
        private LevelDirector _voyage;

        // Awake создаёт пул источников звука, процедурные клипы и помечает UI-канал как работающий на паузе.
        private void Awake()
        {
            Instance = this;
            _windSeed = Random.value * 100f;
            _voyage = FindAnyObjectByType<LevelDirector>();

            _water = CreateLoop("WaterAmbience", waterAmbience, 0.5f);
            _wind = CreateLoop("WindAmbience", windAmbience, 0.3f);
            _music = CreateLoop("Music", music, musicVolume);
            _musicFilter = _music.gameObject.AddComponent<AudioLowPassFilter>();
            _musicFilter.cutoffFrequency = 22000f;
            _musicFilter.lowpassResonanceQ = 1.0f;

            _motorClip = CreateMotorClip();
            _motor = CreateLoop("MotorAmbience", _motorClip, 0f);
            _tensionClip = CreateTensionDroneClip();
            _tensionDrone = CreateLoop("TensionDrone", _tensionClip, 0f);
            _uiSource = CreateSource("UiAudio", spatial: 0f, maxDistance: 500f);
            BuildProceduralClips();

            _pool = new AudioSource[PoolSize];
            for (int i = 0; i < PoolSize; i++)
            {
                _pool[i] = CreateSource("OneShot" + i, spatial: 1f, maxDistance: 45f);
            }

            _music.GetComponent<AudioLevel>().Music = true;
            _music.ignoreListenerPause = true;
            _tensionDrone.GetComponent<AudioLevel>().Music = true;
            _tensionDrone.ignoreListenerPause = true;
            AudioLevel.SetVolume(_uiSource, 0.55f);
            _uiSource.GetComponent<AudioLevel>().IgnorePause = true;
            _uiSource.ignoreListenerPause = true;
            _nextCreak = Time.time + 3f;
        }

        private void OnDestroy()
        {
            DestroyClip(ref _motorClip);
            DestroyClip(ref _tensionClip);
            DestroyClip(ref _uiMoveClip);
            DestroyClip(ref _uiConfirmClip);
            DestroyClip(ref _uiBackClip);
            DestroyClip(ref _lanternSnuffClip);
            DestroyClip(ref _matchStrikeClip);
            DestroyClip(ref _waterDripClip);
            DestroyClip(ref _fishSplashClip);
            DestroyClip(ref _owlHootClip);
            DestroyClipArray(ref _voiceClipsA);
            DestroyClipArray(ref _voiceClipsB);
            if (Instance == this)
            {
                Instance = null;
            }
        }

        private static void DestroyClip(ref AudioClip clip)
        {
            if (clip != null)
            {
                Destroy(clip);
                clip = null;
            }
        }

        private static void DestroyClipArray(ref AudioClip[] clips)
        {
            if (clips == null) return;
            for (int i = 0; i < clips.Length; i++)
            {
                if (clips[i] != null) Destroy(clips[i]);
            }
            clips = null;
        }

        private void BuildProceduralClips()
        {
            _voiceClipsA = new[]
            {
                CreateVoiceClip("VoiceA0", 0.27f, 142f, 1.03f, 0.88f, false),
                CreateVoiceClip("VoiceA1", 0.32f, 152f, 1.00f, 0.85f, true),
                CreateVoiceClip("VoiceA2", 0.24f, 136f, 1.04f, 0.91f, false)
            };
            _voiceClipsB = new[]
            {
                CreateVoiceClip("VoiceB0", 0.24f, 226f, 0.96f, 1.06f, false),
                CreateVoiceClip("VoiceB1", 0.29f, 238f, 0.98f, 1.08f, true),
                CreateVoiceClip("VoiceB2", 0.22f, 218f, 0.95f, 1.04f, false)
            };
            _lanternSnuffClip = CreateLanternSnuffClip();
            _matchStrikeClip = CreateMatchStrikeClip();
            _waterDripClip = CreateWaterDripClip();
            _fishSplashClip = CreateFishSplashClip();
            _owlHootClip = CreateOwlHootClip();
            _uiMoveClip = CreateUiToneClip("UiMove", 0.045f, 620f, 460f, false);
            _uiConfirmClip = CreateUiToneClip("UiConfirm", 0.12f, 520f, 780f, true);
            _uiBackClip = CreateUiToneClip("UiBack", 0.09f, 460f, 320f, false);
        }

        private static AudioClip CreateMotorClip()
        {
            const int sampleRate = 22050;
            const int samples = sampleRate * 2;
            var data = new float[samples];
            uint seed = 0x51A7F3C1u;
            float lp1 = 0f, lp2 = 0f;
            // Warm up low-pass filter so loop boundary has no discontinuity.
            for (int i = -64; i < samples; i++)
            {
                seed = seed * 1664525u + 1013904223u;
                float white = ((seed >> 8) / 16777216f) * 2f - 1f;
                lp1 += (white - lp1) * 0.08f;
                lp2 += (lp1 - lp2) * 0.06f;
                if (i >= 0)
                {
                    float t = i / (float)sampleRate;
                    float mod = 0.84f + 0.16f * Mathf.Sin(2f * Mathf.PI * 6.5f * t);
                    float hum = Mathf.Sin(2f * Mathf.PI * 66f * t) * 0.42f
                        + Mathf.Sin(2f * Mathf.PI * 132f * t) * 0.16f;
                    data[i] = (hum * mod + lp2 * 0.55f) * 0.26f;
                }
            }
            var clip = AudioClip.Create("ElectricMotorLoop", samples, 1, sampleRate, false);
            clip.SetData(data, 0);
            return clip;
        }

        private static AudioClip CreateVoiceClip(string name, float dur, float baseFreq, float pitchStart, float pitchEnd, bool twoSyllable)
        {
            const int sr = 22050;
            int n = Mathf.RoundToInt(sr * dur);
            var data = new float[n];
            float phase = 0f;
            float lp = 0f;
            uint rng = (uint)name.GetHashCode() ^ 0x9E3779B9u;
            for (int i = 0; i < n; i++)
            {
                float u = i / (float)n;
                float f = baseFreq * Mathf.Lerp(pitchStart, pitchEnd, u);
                phase += 2f * Mathf.PI * f / sr;
                // Soft muffled nasal formant (low harmonics + breath).
                float voice = Mathf.Sin(phase) * 0.65f + Mathf.Sin(phase * 2f) * 0.25f + Mathf.Sin(phase * 3f) * 0.08f;
                rng = rng * 1664525u + 1013904223u;
                float breath = ((rng >> 8) / 16777216f) * 2f - 1f;
                lp += (voice + breath * 0.16f - lp) * 0.18f;
                float env = Mathf.Sin(Mathf.PI * u);
                env = Mathf.Pow(env, 0.7f);
                if (twoSyllable)
                {
                    float dip = 1f - 0.55f * Mathf.Exp(-Mathf.Pow((u - 0.46f) / 0.10f, 2f));
                    env *= dip;
                }
                data[i] = lp * env * 0.34f;
            }
            var clip = AudioClip.Create(name, n, 1, sr, false);
            clip.SetData(data, 0);
            return clip;
        }

        private static AudioClip CreateLanternSnuffClip()
        {
            const int sr = 22050;
            int n = Mathf.RoundToInt(sr * 0.20f);
            var data = new float[n];
            uint rng = 0x31415927u;
            float lp = 0f, prev = 0f;
            for (int i = 0; i < n; i++)
            {
                float u = i / (float)n;
                float t = i / (float)sr;
                rng = rng * 1664525u + 1013904223u;
                float white = ((rng >> 8) / 16777216f) * 2f - 1f;
                lp += (white - lp) * 0.22f;
                float hp = lp - prev;
                prev = lp;
                float puff = hp * Mathf.Sin(Mathf.PI * Mathf.Clamp01(u / 0.65f)) * Mathf.Exp(-4f * u);
                float clink = Mathf.Sin(2f * Mathf.PI * 2350f * t) * Mathf.Exp(-75f * Mathf.Max(0f, t - 0.04f)) * (t >= 0.04f ? 0.12f : 0f);
                data[i] = (puff * 0.55f + clink) * 0.6f;
            }
            var clip = AudioClip.Create("LanternSnuff", n, 1, sr, false);
            clip.SetData(data, 0);
            return clip;
        }

        private static AudioClip CreateMatchStrikeClip()
        {
            const int sr = 22050;
            int n = Mathf.RoundToInt(sr * 0.42f);
            var data = new float[n];
            uint rng = 0x7F4A7C15u;
            float prev = 0f, lp = 0f;
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)sr;
                rng = rng * 1664525u + 1013904223u;
                float white = ((rng >> 8) / 16777216f) * 2f - 1f;
                float hp = white - prev * 0.72f;
                prev = white;
                lp += (white - lp) * 0.14f;
                float scratchEnv = t < 0.14f ? Mathf.Sin(Mathf.PI * (t / 0.14f)) : 0f;
                float whooshEnv = t > 0.11f ? Mathf.Exp(-9f * (t - 0.11f)) * Mathf.Clamp01((t - 0.11f) / 0.03f) : 0f;
                data[i] = (hp * scratchEnv * 0.38f + lp * whooshEnv * 0.52f) * 0.65f;
            }
            var clip = AudioClip.Create("MatchStrike", n, 1, sr, false);
            clip.SetData(data, 0);
            return clip;
        }

        private static AudioClip CreateWaterDripClip()
        {
            const int sr = 22050;
            int n = Mathf.RoundToInt(sr * 0.06f);
            var data = new float[n];
            float phase = 0f;
            for (int i = 0; i < n; i++)
            {
                float u = i / (float)n;
                float f = Mathf.Lerp(760f, 1340f, u);
                phase += 2f * Mathf.PI * f / sr;
                float env = Mathf.Clamp01(u / 0.08f) * Mathf.Exp(-7f * u);
                data[i] = Mathf.Sin(phase) * env * 0.42f;
            }
            var clip = AudioClip.Create("WaterDrip", n, 1, sr, false);
            clip.SetData(data, 0);
            return clip;
        }

        private static AudioClip CreateFishSplashClip()
        {
            const int sr = 22050;
            int n = Mathf.RoundToInt(sr * 0.38f);
            var data = new float[n];
            uint rng = 0x2468ACE1u;
            float lp = 0f, phase = 0f;
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)sr;
                float f = Mathf.Lerp(195f, 88f, Mathf.Clamp01(t / 0.09f));
                phase += 2f * Mathf.PI * f / sr;
                float bloop = Mathf.Sin(phase) * Mathf.Exp(-28f * t) * 0.45f;
                rng = rng * 1664525u + 1013904223u;
                float white = ((rng >> 8) / 16777216f) * 2f - 1f;
                lp += (white - lp) * 0.24f;
                float tail = lp * Mathf.Clamp01(t / 0.03f) * Mathf.Exp(-8.5f * t) * 0.55f;
                data[i] = (bloop + tail) * 0.65f;
            }
            var clip = AudioClip.Create("FishSplash", n, 1, sr, false);
            clip.SetData(data, 0);
            return clip;
        }

        private static AudioClip CreateOwlHootClip()
        {
            const int sr = 22050;
            int n = Mathf.RoundToInt(sr * 1.15f);
            var data = new float[n];
            float p1 = 0f, p2 = 0f;
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)sr;
                float s = 0f;
                if (t < 0.24f)
                {
                    float u = t / 0.24f;
                    p1 += 2f * Mathf.PI * Mathf.Lerp(395f, 382f, u) / sr;
                    s += Mathf.Sin(p1) * Mathf.Sin(Mathf.PI * u) * 0.85f;
                }
                else if (t >= 0.42f && t <= 1.08f)
                {
                    float u = (t - 0.42f) / 0.66f;
                    p2 += 2f * Mathf.PI * Mathf.Lerp(362f, 330f, u * u) / sr;
                    float env = Mathf.Sin(Mathf.PI * u) * Mathf.Exp(-0.8f * u);
                    s += Mathf.Sin(p2) * env;
                }
                data[i] = s * 0.26f;
            }
            var clip = AudioClip.Create("OwlHoot", n, 1, sr, false);
            clip.SetData(data, 0);
            return clip;
        }

        private static AudioClip CreateTensionDroneClip()
        {
            const int sr = 22050;
            const int samples = sr * 2;
            var data = new float[samples];
            for (int i = 0; i < samples; i++)
            {
                float t = i / (float)sr;
                float lfo = 0.78f + 0.22f * Mathf.Sin(2f * Mathf.PI * 0.5f * t);
                float tone = Mathf.Sin(2f * Mathf.PI * 55f * t) * 0.52f
                    + Mathf.Sin(2f * Mathf.PI * 82.5f * t) * 0.28f
                    + Mathf.Sin(2f * Mathf.PI * 65f * t) * 0.16f
                    + Mathf.Sin(2f * Mathf.PI * 110f * t) * 0.12f;
                data[i] = tone * lfo * 0.28f;
            }
            var clip = AudioClip.Create("TensionDrone", samples, 1, sr, false);
            clip.SetData(data, 0);
            return clip;
        }

        private static AudioClip CreateUiToneClip(string name, float dur, float freqA, float freqB, bool harmonic)
        {
            const int sr = 22050;
            int n = Mathf.RoundToInt(sr * dur);
            var data = new float[n];
            float phase = 0f;
            for (int i = 0; i < n; i++)
            {
                float u = i / (float)n;
                float f = Mathf.Lerp(freqA, freqB, u);
                phase += 2f * Mathf.PI * f / sr;
                float tone = Mathf.Sin(phase) * 0.72f + Mathf.Sin(phase * (harmonic ? 1.5f : 2f)) * 0.24f;
                float env = Mathf.Clamp01(u / 0.08f) * Mathf.Exp(-4.5f * u);
                data[i] = tone * env * 0.42f;
            }
            var clip = AudioClip.Create(name, n, 1, sr, false);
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
            // Lerp плавно меняет громкость и высоту тона воды в зависимости от скорости лодки.
            AudioLevel.SetVolume(_water, Mathf.Lerp(0.55f, 1f, speed01) + (windy ? 0.10f : 0f));
            _water.pitch = Mathf.Lerp(0.97f, 1.06f, speed01);
            AudioLevel.SetVolume(_wind, 0.18f + gust * 0.35f + speed01 * 0.3f + (windy ? 0.24f : 0f));
            _wind.pitch = windy ? 1.12f : 1f;

            float unscaledDt = Mathf.Min(Time.unscaledDeltaTime, 0.05f);
            _hitTension = Mathf.MoveTowards(_hitTension, 0f, unscaledDt * 0.18f);

            float targetDanger = 0f;
            if (!GameMenu.IsBlocking)
            {
                if (_voyage != null && _voyage.IsIncidentActive) targetDanger += 0.55f;
                if (motion != null)
                {
                    float ws = RiverReach.WaveScale(motion.transform.position.x, motion.transform.position.z);
                    targetDanger += Mathf.Clamp01((ws - 1.05f) / 0.85f) * 0.45f;
                }
                if (windy) targetDanger += 0.22f;
                targetDanger = Mathf.Clamp01(targetDanger + _hitTension);
            }
            _dangerSmooth = Mathf.Lerp(_dangerSmooth, targetDanger, 1f - Mathf.Exp(-2.2f * unscaledDt));

            // Адаптивная музыка: в порогах, при ветре и после ударов приглушаем высокие частоты (LowPass) и добавляем тревожный гул.
            if (GameMenu.IsBlocking)
            {
                AudioLevel.SetVolume(_music, musicVolume * 0.85f);
                _music.pitch = 1f;
                if (_musicFilter != null) _musicFilter.cutoffFrequency = 18000f;
                if (_tensionDrone != null) AudioLevel.SetVolume(_tensionDrone, 0f);
            }
            else
            {
                AudioLevel.SetVolume(_music, musicVolume * Mathf.Lerp(1.0f, 0.72f, _dangerSmooth));
                _music.pitch = Mathf.Lerp(1.0f, 0.94f, _dangerSmooth);
                if (_musicFilter != null) _musicFilter.cutoffFrequency = Mathf.Lerp(22000f, 1500f, _dangerSmooth);
                if (_tensionDrone != null)
                {
                    AudioLevel.SetVolume(_tensionDrone, musicVolume * 0.65f * _dangerSmooth);
                    _tensionDrone.pitch = Mathf.Lerp(0.96f, 1.08f, _dangerSmooth);
                }
            }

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

        public void PlayHit(float strength)
        {
            float s = Mathf.Clamp01(strength);
            _hitTension = Mathf.Max(_hitTension, Mathf.Lerp(0.35f, 0.70f, s));
            PlayAt(Pick(hitWoods), motion != null ? motion.transform.position : transform.position, Mathf.Lerp(0.55f, 1f, s), Random.Range(0.9f, 1.05f));
        }

        public void PlayUiMove() => PlayUi(_uiMoveClip, 0.42f, Random.Range(0.96f, 1.04f));

        public void PlayUiConfirm() => PlayUi(_uiConfirmClip, 0.56f, 1f);

        public void PlayUiBack() => PlayUi(_uiBackClip, 0.48f, 1f);

        private void PlayUi(AudioClip clip, float volume, float pitch)
        {
            if (clip == null || _uiSource == null) return;
            _uiSource.pitch = pitch;
            AudioLevel.SetVolume(_uiSource, volume);
            _uiSource.PlayOneShot(clip, 1f);
        }

        public void PlaySpill() =>
            PlayAt(spill, motion != null ? motion.transform.position : transform.position, 0.8f);

        public void PlayDock(Vector3 position) => PlayAt(dockThump, position, 0.9f);

        public void PlayChime() => PlayAt(chime, motion != null ? motion.transform.position : transform.position, 0.9f);

        public void PlayFootstep(Vector3 position) =>
            PlayAt(Pick(footsteps), position, Random.Range(0.45f, 0.65f), Random.Range(0.92f, 1.08f));

        public void PlayVoiceMurmur(Vector3 position, int speakerIndex) =>
            PlayAt(Pick(speakerIndex == 0 ? _voiceClipsA : _voiceClipsB), position + Vector3.up * 1.4f, 0.28f, Random.Range(0.94f, 1.06f));

        public void PlayLanternSnuff(Vector3 position) =>
            PlayAt(_lanternSnuffClip, position, 0.48f, Random.Range(0.95f, 1.05f));

        public void PlayMatchStrike(Vector3 position) =>
            PlayAt(_matchStrikeClip, position, 0.55f, Random.Range(0.96f, 1.04f));

        public void PlayBoardCreak(Vector3 position) =>
            PlayAt(Pick(hullCreaks), position, 0.42f, Random.Range(1.06f, 1.20f));

        public void PlayMillCreak(Vector3 position) =>
            PlayAt(Pick(hullCreaks), position, 0.20f, Random.Range(0.76f, 0.88f));

        public void PlayWaterDrip(Vector3 position) =>
            PlayAt(_waterDripClip, position, 0.12f, Random.Range(0.88f, 1.18f));

        public void PlayFishSplash(Vector3 position) =>
            PlayAt(_fishSplashClip, position, 0.34f, Random.Range(0.86f, 1.14f));

        public void PlayDistantOwl(Vector3 position) =>
            PlayAt(_owlHootClip, position, 0.22f, Random.Range(0.94f, 1.05f));
    }
}
