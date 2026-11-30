using Ferry.XR;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Ferry.Boat
{
    /// <summary>
    /// Баланс лодки с грузом. Пока на борту пассажиры, лодка валкая: пассажиры смещаются и сползают
    /// к нижнему борту (это само усиливает крен), добавляются порывы ветра и крен на поворотах.
    /// Игрок гасит крен наклоном корпуса: в шлеме — смещением головы вбок, на мониторе — клавишами Q/E
    /// (на геймпаде — правый стик). Крен уходит в BoatMotion, а оттуда на платформу.
    /// </summary>
    public class BoatBalance : MonoBehaviour
    {
        [SerializeField] private BoatMotion motion;
        [SerializeField] private BoatController controller;
        [Tooltip("Голова игрока (камера): в шлеме наклон считается по её смещению вбок.")]
        [SerializeField] private Transform head;
        [Tooltip("Места пассажиров: наклоняются вместе с их весом.")]
        [SerializeField] private Transform[] passengerSeats;
        [Tooltip("Фигура гребца: наклоняется вместе с игроком.")]
        [SerializeField] private Transform ferrymanSeat;

        [Header("Возмущения")]
        [SerializeField] private float passengerAmplitude = 9.5f;
        [SerializeField] private float slideRate = 0.08f;
        [SerializeField] private float gustAmplitude = 3f;
        [SerializeField] private float heelDegrees = 4f;

        [Header("Игрок")]
        [SerializeField] private float leanDegrees = 8f;
        [SerializeField] private float headReach = 0.18f;
        [SerializeField, Range(0f, 0.1f)] private float headDeadzone = 0.03f;

        [Header("Опасность")]
        [SerializeField] private float warnDegrees = 6f;
        [SerializeField] private float spillDegrees = 10f;
        [SerializeField] private float spillHold = 0.9f;
        [Tooltip("Насколько быстро пассажиры успокаиваются, когда лодка идёт ровно (единиц комфорта в секунду).")]
        [SerializeField] private float comfortRecovery = 0.35f;
        [SerializeField] private Material splashMaterial;

        private InputAction _leanInput;
        private float? _leanOverride; // только для автоматической проверки
        private float _shift;
        private float _shiftTarget;
        private float _nextShift;
        private float _spillTimer;
        private float _lastSpill = -10f;
        private float _discomfort;
        private float _toastUntil;
        private float _seed;
        private ParticleSystem _spillSplash;

        /// <summary>Наклон корпуса игрока, −1…1 (положительный — вправо). Нужен камере.</summary>
        public static float Lean { get; private set; }

        /// <summary>Включено ли испытание (есть пассажиры на борту).</summary>
        public bool Active { get; set; }

        public float IncidentWeight { get; set; }

        /// <summary>Доля нагрузки 0…1 (число пассажиров на борту).</summary>
        public float Load { get; set; } = 1f;

        /// <summary>Итоговый крен от баланса, градусы (положительный — правый борт вверх).</summary>
        public float RollBias { get; private set; }

        /// <summary>Смещение веса пассажиров, −1…1 (положительное — вправо).</summary>
        public float Shift => _shift;

        public int Spills { get; private set; }

        public bool Warning => Mathf.Abs(RollBias) > warnDegrees;

        public bool SpillToast => Time.time < _toastUntil;

        public float ComfortPercent => Mathf.Clamp(100f - _discomfort * 10f, 5f, 100f);

        public float WarnDegrees => warnDegrees;

        public float SpillDegrees => spillDegrees;

        private void Awake()
        {
            _seed = Random.value * 50f;
            _leanInput = new InputAction("Lean", InputActionType.Value);
            _leanInput.AddCompositeBinding("1DAxis")
                .With("Negative", "<Keyboard>/q")
                .With("Positive", "<Keyboard>/e");
            _leanInput.AddBinding("<Gamepad>/rightStick/x");
        }

        private void Start()
        {
            if (splashMaterial != null) CreateSpillSplash();
        }

        private void OnEnable() => _leanInput.Enable();

        private void OnDisable()
        {
            _leanInput.Disable();
            Lean = 0f;
        }

        private void OnDestroy()
        {
            _leanInput.Dispose();
            Lean = 0f;
        }

        public void ResetBalance()
        {
            _shift = 0f;
            _shiftTarget = 0f;
            _discomfort = 0f;
            _spillTimer = 0f;
            _toastUntil = 0f;
            IncidentWeight = 0f;
            Spills = 0;
            RollBias = 0f;
        }

        private void Update()
        {
            if (Ferry.Game.GameMenu.IsBlocking) return;
            float dt = Time.deltaTime;

            float target = _leanOverride ?? ReadLean();
            Lean = Mathf.MoveTowards(Lean, Mathf.Clamp(target, -1f, 1f), 4f * dt);

            float disturbance = 0f;
            if (Active)
            {
                disturbance = UpdateDisturbance(dt);
            }
            else
            {
                _shift = Mathf.MoveTowards(_shift, 0f, dt);
            }

            float counter = -Lean * leanDegrees;
            float total = Active ? disturbance + counter : 0f;
            RollBias = Mathf.Clamp(Mathf.Lerp(RollBias, total, 1f - Mathf.Exp(-6f * dt)), -18f, 18f);
            motion.SetBias(0f, RollBias);

            if (Active)
            {
                UpdateDanger(dt);
            }

            ApplyVisuals();
        }

        private float ReadLean()
        {
            float keys = _leanInput.ReadValue<float>();
            if (!DesktopLook.Active && head != null)
            {
                float x = motion.transform.InverseTransformPoint(head.position).x;
                float absX = Mathf.Abs(x);
                if (absX > headDeadzone)
                {
                    keys += Mathf.Sign(x) * Mathf.InverseLerp(headDeadzone, headReach, absX);
                }
            }

            return keys;
        }

        private float UpdateDisturbance(float dt)
        {
            // Пассажиры ёрзают: вес медленно блуждает, а ещё сползает к нижнему борту.
            if (Time.time >= _nextShift)
            {
                _shiftTarget = Random.Range(-0.8f, 0.8f);
                _nextShift = Time.time + Random.Range(2.5f, 4.5f);
            }

            _shift += (_shiftTarget - _shift) * 0.35f * dt;
            _shift -= RollBias * slideRate * dt * Load;
            _shift = Mathf.Clamp(_shift, -1f, 1f);

            float passengers = -_shift * passengerAmplitude * Load;
            float gust = (Mathf.PerlinNoise(Time.time * 0.22f + _seed, 0.5f) - 0.5f) * 2f * gustAmplitude * (0.5f + 0.5f * Load)
                * (Ferry.Game.GameSettings.Windy ? 1.65f : 1f);
            float heel = controller.TurnInput * Mathf.Clamp01(Mathf.Abs(controller.Speed) / 3f) * heelDegrees * Load;
            return passengers + gust + heel + IncidentWeight;
        }

        private void UpdateDanger(float dt)
        {
            float abs = Mathf.Abs(RollBias);
            if (abs > warnDegrees)
            {
                _discomfort += (abs - warnDegrees) / (spillDegrees - warnDegrees) * dt;
            }
            else
            {
                // Ровный ход успокаивает пассажиров: без восстановления комфорт падал бы до нуля навсегда.
                _discomfort = Mathf.Max(0f, _discomfort - comfortRecovery * dt);
            }

            if (abs > spillDegrees)
            {
                _spillTimer += dt;
                if (_spillTimer > spillHold && Time.time - _lastSpill > 2.5f)
                {
                    // Зачерпнули воду: лодка тяжелеет и замедляется, пассажирам неуютно.
                    Spills++;
                    _lastSpill = Time.time;
                    _toastUntil = Time.time + 2.2f;
                    _discomfort += 1.5f;
                    _spillTimer = 0f;
                    Ferry.Audio.BoatAudio.Instance?.PlaySpill();
                    Ferry.Platform.HapticsBridge.Instance?.PlaySpill(RollBias);
                    EmitSpillSplash();
                    controller.Bump(0.55f);
                }
            }
            else
            {
                _spillTimer = Mathf.Max(0f, _spillTimer - dt);
            }
        }

        private void ApplyVisuals()
        {
            // Пассажиры наклоняются в сторону смещённого веса, гребец — вместе с игроком.
            for (int i = 0; i < passengerSeats.Length; i++)
            {
                var seat = passengerSeats[i];
                if (seat != null)
                {
                    float reaction = i == 0 ? -IncidentWeight * 2.2f : 0f;
                    seat.localRotation = Quaternion.Euler(0f, 0f, -_shift * 8f + reaction);
                }
            }

            if (ferrymanSeat != null)
            {
                ferrymanSeat.localRotation = Quaternion.Euler(0f, 0f, -Lean * 7f);
            }
        }

        private void CreateSpillSplash()
        {
            var go = new GameObject("SpillSplash");
            go.transform.SetParent(transform, false);
            var ps = go.AddComponent<ParticleSystem>();

            var main = ps.main;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.startLifetime = 0.9f;
            main.startSpeed = new ParticleSystem.MinMaxCurve(1.6f, 2.6f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.22f, 0.45f);
            main.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
            main.startColor = new Color(0.88f, 0.94f, 1f, 0.65f);
            main.gravityModifier = 1.1f;
            main.maxParticles = 64;
            main.playOnAwake = false;

            var emission = ps.emission;
            emission.enabled = false;
            var shape = ps.shape;
            shape.enabled = false;

            var color = ps.colorOverLifetime;
            color.enabled = true;
            var gradient = new Gradient();
            gradient.SetKeys(
                new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.1f), new GradientAlphaKey(0f, 1f) });
            color.color = gradient;

            var renderer = go.GetComponent<ParticleSystemRenderer>();
            renderer.renderMode = ParticleSystemRenderMode.HorizontalBillboard;
            renderer.sharedMaterial = splashMaterial;
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            _spillSplash = ps;
        }

        private void EmitSpillSplash()
        {
            if (_spillSplash == null) return;
            float sideSign = RollBias >= 0f ? -1f : 1f;
            Vector3 origin = transform.TransformPoint(new Vector3(sideSign * 0.62f, 0.30f, -0.25f));
            Vector3 inward = transform.TransformDirection(new Vector3(-sideSign * 0.7f, 0.9f, 0f)).normalized;

            for (int i = 0; i < 22; i++)
            {
                Vector3 jitter = new Vector3(Random.Range(-0.25f, 0.25f), Random.Range(0f, 0.2f), Random.Range(-0.55f, 0.55f));
                var p = new ParticleSystem.EmitParams
                {
                    position = origin + transform.TransformDirection(jitter),
                    velocity = inward * Random.Range(1.5f, 2.5f) + Random.insideUnitSphere * 0.45f,
                    applyShapeToPosition = false,
                };
                _spillSplash.Emit(p, 1);
            }
        }
    }
}
