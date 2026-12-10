using System;
using System.Collections;
using System.Diagnostics;
using System.IO;
using Bhaptics.SDK2;
using Ferry.Boat;
using Ferry.Game;
using Ferry.Water;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Ferry.Platform
{
    // Передаёт тактильные события игры в bHaptics (жилет и предплечья).
    // Работает полностью офлайн через PlayMotors, а при наличии задеплоенных событий
    // из bHaptics Designer может вызывать их по Event ID. Безопасен без запущенного Player.
    public class HapticsBridge : MonoBehaviour
    {
        public static HapticsBridge Instance { get; private set; }

        // [Header] и [SerializeField] группируют настройки подключения bHaptics и имена Event ID в Инспекторе.
        [Header("Источник")]
        [SerializeField] private BoatMotion boat;
        [SerializeField] private BoatBalance balance;

        [Header("Инициализация bHaptics")]
        [SerializeField] private bool autoRunPlayer = true;
        [SerializeField] private string fallbackAppId = "MechatronicVR";
        [SerializeField] private string fallbackApiKey = "";

        [Header("Необязательные Event ID из bHaptics Designer")]
        [SerializeField] private string hitEventId = "hit";
        [SerializeField] private string spillEventId = "spill";
        [SerializeField] private string oarLeftEventId = "oar_left";
        [SerializeField] private string oarRightEventId = "oar_right";
        [SerializeField] private string oarPushOffEventId = "oar_push_off";
        [SerializeField] private string dockEventId = "dock";
        [SerializeField] private string lanternOutEventId = "lantern_out";
        [SerializeField] private string lanternRelitEventId = "lantern_relit";
        [SerializeField] private string chimeEventId = "chime";
        [SerializeField] private string rapidsEventId = "rapids_rumble";
        [SerializeField] private string passengerStepEventId = "passenger_step";
        [SerializeField] private string motorHumEventId = "motor_hum";
        [SerializeField] private string motorEmptyEventId = "motor_empty";
        [SerializeField] private string voyageStartEventId = "voyage_start";

        private const int VestMotorCount = 32; // 16 спереди (4x4) + 16 сзади (4x4)
        private const int ArmMotorCount = 3;

        private readonly int[] _vest = new int[VestMotorCount];
        private readonly int[] _arm = new int[ArmMotorCount];

        private bool _sdkInitialized;
        private bool _hasDeployedEvents;
        private bool _wasBlocking;
        private bool _launchedPlayer;
        private float _nextRefreshTime;
        private float _nextWarnPulseTime;
        private float _nextRapidsTime;
        private float _nextMotorHumTime;
        private float _prevMotorBattery = 1f;
        private float _lastLeftOarTime = -10f;
        private float _lastRightOarTime = -10f;
        private BoatController _controller;
        private Coroutine _spillRoutine;
        private Coroutine _sequenceRoutine;

        public bool IsAvailable { get; private set; }
        public int ConnectedDeviceCount { get; private set; }
        public string LastEvent { get; private set; } = "-";
        public string LastError { get; private set; } = string.Empty;

        public string StatusText
        {
            get
            {
                if (!string.IsNullOrEmpty(LastError))
                    return "bHaptics · ошибка: " + LastError;
                if (!IsAvailable)
                    return "bHaptics · Player не запущен";
                if (ConnectedDeviceCount > 0)
                    return $"bHaptics · подключено устр.: {ConnectedDeviceCount}";
                return "bHaptics · Player активен (эмулятор / 0 устр.)";
            }
        }

        private bool CanPlay => IsAvailable && GameSettings.Haptics > 0.01f && !GameMenu.IsBlocking;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics() => Instance = null;

        // Awake регистрирует Singleton Instance и находит ссылки на лодку до старта остальных скриптов.
        private void Awake()
        {
            Instance = this;
            if (boat == null) boat = FindAnyObjectByType<BoatMotion>();
            if (balance == null) balance = FindAnyObjectByType<BoatBalance>();
            _controller = boat != null ? boat.GetComponent<BoatController>() : FindAnyObjectByType<BoatController>();
            if (_controller != null) _prevMotorBattery = _controller.MotorBattery;
        }

        private void Start()
        {
            TryInitialize();
            RefreshConnection(autoRunPlayer || !Application.isEditor);
            _nextRefreshTime = Time.unscaledTime + 2.5f;
        }

        private void OnDisable() => StopAll();

        private void OnApplicationPause(bool paused)
        {
            if (paused) StopAll();
        }

        private void OnApplicationFocus(bool focused)
        {
            if (!focused) StopAll();
        }

        private void OnDestroy()
        {
            StopAll();
            if (Instance == this) Instance = null;
        }

        private void OnApplicationQuit()
        {
            StopAll();
            if (_sdkInitialized)
            {
                try { BhapticsLibrary.OnApplicationQuit(); }
                catch (Exception e) { LastError = e.Message; }
            }
        }

        private void TryInitialize()
        {
            if (_sdkInitialized) return;
            try
            {
                var settings = BhapticsSettings.Instance;
                string appId = settings != null && !string.IsNullOrEmpty(settings.AppId) ? settings.AppId : fallbackAppId;
                string apiKey = settings != null && !string.IsNullOrEmpty(settings.AppId) ? settings.ApiKey : fallbackApiKey;
                string deploy = settings != null && !string.IsNullOrEmpty(settings.AppId) ? settings.DefaultDeploy : string.Empty;
                _hasDeployedEvents = settings != null && settings.LastDeployVersion > 0;

                BhapticsLibrary.Initialize(appId, apiKey, deploy, false);
                _sdkInitialized = true;
                LastError = string.Empty;
            }
            catch (Exception e)
            {
                LastError = e.Message;
                IsAvailable = false;
            }
        }

        private void RefreshConnection(bool tryLaunch)
        {
            try
            {
                bool available = BhapticsLibrary.IsBhapticsAvailableForce(tryLaunch);
#if UNITY_STANDALONE_WIN || UNITY_EDITOR_WIN
                bool running = bhaptics_library.isPlayerRunning();
                if (!running && tryLaunch && !_launchedPlayer && !Application.isEditor)
                {
                    if (TryStartDesktopPlayer())
                    {
                        available = BhapticsLibrary.IsBhapticsAvailableForce(false);
                        running = bhaptics_library.isPlayerRunning();
                    }
                }
                IsAvailable = available && running;
#else
                IsAvailable = available;
#endif
                if (IsAvailable)
                {
                    if (!_sdkInitialized) TryInitialize();
                    var devices = BhapticsLibrary.GetDevices();
                    int connected = 0;
                    if (devices != null)
                    {
                        for (int i = 0; i < devices.Count; i++)
                        {
                            if (devices[i] != null && devices[i].IsConnected) connected++;
                        }
                    }
                    ConnectedDeviceCount = connected;
                }
                else
                {
                    ConnectedDeviceCount = 0;
                }
                LastError = string.Empty;
            }
            catch (Exception e)
            {
                IsAvailable = false;
                ConnectedDeviceCount = 0;
                LastError = e.Message;
            }
        }

        private bool TryStartDesktopPlayer()
        {
            _launchedPlayer = true;
            string[] candidates =
            {
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "bHapticsPlayer", "bHapticsPlayer.exe"),
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), "bHapticsPlayer", "bHapticsPlayer.exe"),
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", "bHapticsPlayer", "bHapticsPlayer.exe"),
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "bHapticsPlayer", "bHapticsPlayer.exe"),
            };

            foreach (string exe in candidates)
            {
                if (string.IsNullOrEmpty(exe) || !File.Exists(exe)) continue;
                try
                {
                    Process.Start(new ProcessStartInfo(exe) { UseShellExecute = true });
                    return true;
                }
                catch (Exception e)
                {
                    LastError = e.Message;
                }
            }
            return false;
        }

        private void Update()
        {
            if (Keyboard.current != null && Keyboard.current.f3Key.wasPressedThisFrame)
            {
                PlayTestPulse();
            }

            bool blocking = GameMenu.IsBlocking;
            if (blocking && !_wasBlocking)
            {
                StopAll();
            }
            _wasBlocking = blocking;

            if (Time.unscaledTime >= _nextRefreshTime)
            {
                _nextRefreshTime = Time.unscaledTime + 2.5f;
                RefreshConnection(false);
            }

            if (blocking || !CanPlay) return;

            UpdateBalanceWarning();
            UpdateRapidsRumble();
            UpdateMotorHum();
        }

        private void UpdateBalanceWarning()
        {
            if (balance == null || !balance.Active || !balance.Warning) return;
            if (Time.time < _nextWarnPulseTime) return;
            _nextWarnPulseTime = Time.time + 0.36f;

            float severity = Mathf.InverseLerp(balance.WarnDegrees, balance.SpillDegrees, Mathf.Abs(balance.RollBias));
            int intensity = Mathf.RoundToInt(Mathf.Lerp(18f, 50f, severity));
            // Положительный RollBias = правый борт вверх, левый борт к воде.
            bool lowLeft = balance.RollBias > 0f;
            int col = lowLeft ? 0 : 3;

            ClearVest();
            for (int row = 1; row <= 3; row++)
            {
                SetVest(true, row, col, intensity);
                SetVest(false, row, col, intensity);
            }
            SendVest(180, lowLeft ? "Крен влево" : "Крен вправо");
        }

        private void UpdateRapidsRumble()
        {
            if (boat == null || Time.time < _nextRapidsTime) return;
            bool windy = GameSettings.Windy;
            float threshold = windy ? 1.05f : 1.12f;
            float waveScale = RiverReach.WaveScale(boat.transform.position.x, boat.transform.position.z);
            if (waveScale <= threshold) return;
            _nextRapidsTime = Time.time + 0.45f;

            float rapids01 = Mathf.Clamp01((waveScale - threshold) / 0.8f);
            float tilt01 = Mathf.Clamp01(Mathf.Max(Mathf.Abs(boat.RollDeg), Mathf.Abs(boat.PitchDeg)) / 12f);
            float intensity01 = Mathf.Clamp01(rapids01 * 0.65f + tilt01 * 0.35f + (windy ? 0.12f : 0f));
            if (TryPlayDesignerEvent(rapidsEventId, Mathf.Lerp(0.45f, 1f, intensity01)))
            {
                LastEvent = "Пороги";
                return;
            }

            int intensity = Mathf.RoundToInt(Mathf.Lerp(12f, 28f, Mathf.Clamp01(rapids01 * 0.65f + tilt01 * 0.35f))) + (windy ? 5 : 0);

            ClearVest();
            for (int col = 0; col < 4; col++)
            {
                SetVest(true, 3, col, intensity);
                SetVest(false, 3, col, intensity);
            }
            SendVest(220, "Пороги");
        }

        private void UpdateMotorHum()
        {
            if (_controller == null) return;
            if (_prevMotorBattery > 0.005f && _controller.MotorBattery <= 0.005f)
            {
                PlayMotorEmpty();
            }
            _prevMotorBattery = _controller.MotorBattery;

            if (!_controller.MotorActive || Time.time < _nextMotorHumTime) return;
            _nextMotorHumTime = Time.time + 0.38f;
            float throttle = _controller.MotorThrottle;
            if (TryPlayDesignerEvent(motorHumEventId, Mathf.Lerp(0.35f, 0.85f, throttle)))
            {
                LastEvent = "Электромотор";
                return;
            }

            ClearVest();
            int p = Mathf.RoundToInt(Mathf.Lerp(10f, 22f, throttle));
            for (int col = 0; col < 4; col++)
            {
                SetVest(false, 3, col, p);
            }
            SendVest(180, "Электромотор");
        }

        public void StopAll()
        {
            if (_spillRoutine != null)
            {
                StopCoroutine(_spillRoutine);
                _spillRoutine = null;
            }
            if (_sequenceRoutine != null)
            {
                StopCoroutine(_sequenceRoutine);
                _sequenceRoutine = null;
            }
            if (!IsAvailable) return;
            try { BhapticsLibrary.StopAll(); }
            catch (Exception e) { LastError = e.Message; }
        }

        // ------------------------------------------------------------------ события игры

        // Удар о скалу или корягу: side/forwardDot - направление выталкивания от препятствия.
        public void PlayHit(float side, float forwardDot, float strength)
        {
            LastEvent = "Удар о скалу";
            if (!CanPlay) return;

            float s = Mathf.Clamp01(strength);
            // push отталкивает лодку ОТ препятствия, значит сам удар пришёлся в противоположную сторону.
            float impactRight = -side;
            float impactFront = -forwardDot;

            if (TryPlayDesignerEvent(hitEventId, Mathf.Lerp(0.55f, 1f, s), 1f,
                Mathf.Repeat(Mathf.Atan2(impactRight, impactFront) * Mathf.Rad2Deg, 360f), -0.1f))
            {
                return;
            }

            int basePower = Mathf.RoundToInt(Mathf.Lerp(55f, 100f, s));
            bool hitFront = impactFront >= -0.25f;
            bool hitBack = impactFront <= 0.25f;
            int colMin = impactRight < -0.25f ? 0 : impactRight > 0.25f ? 2 : 1;
            int colMax = impactRight < -0.25f ? 1 : impactRight > 0.25f ? 3 : 2;

            ClearVest();
            for (int row = 1; row <= 3; row++)
            {
                for (int col = colMin; col <= colMax; col++)
                {
                    if (hitFront) SetVest(true, row, col, basePower);
                    if (hitBack) SetVest(false, row, col, basePower);
                }
            }
            SendVest(260, LastEvent);

            int armPower = Mathf.RoundToInt(basePower * 0.65f);
            if (impactRight <= 0.25f) SendArm(false, armPower, 180);
            if (impactRight >= -0.25f) SendArm(true, armPower, 180);
        }

        // Зачерпывание воды бортом: волна снизу вверх по опущенному борту.
        public void PlaySpill(float rollBias)
        {
            LastEvent = "Заливание борта";
            if (!CanPlay) return;
            if (TryPlayDesignerEvent(spillEventId, 1f, 1f, rollBias >= 0f ? 270f : 90f, -0.2f)) return;

            if (_spillRoutine != null) StopCoroutine(_spillRoutine);
            _spillRoutine = StartCoroutine(SpillWaveRoutine(rollBias >= 0f));
        }

        // Гребок веслом: side < 0 - левое, >= 0 - правое.
        public void PlayOarStroke(float side, float strength)
        {
            bool right = side >= 0f;
            float now = Time.time;
            if (right)
            {
                if (now - _lastRightOarTime < 0.22f) return;
                _lastRightOarTime = now;
            }
            else
            {
                if (now - _lastLeftOarTime < 0.22f) return;
                _lastLeftOarTime = now;
            }

            LastEvent = right ? "Гребок справа" : "Гребок слева";
            if (!CanPlay) return;

            float s = Mathf.Clamp01(strength);
            string eventId = right ? oarRightEventId : oarLeftEventId;
            if (TryPlayDesignerEvent(eventId, Mathf.Lerp(0.55f, 1f, s), 1f, 0f, 0.25f)) return;

            int vestPower = Mathf.RoundToInt(Mathf.Lerp(24f, 42f, s));
            int col = right ? 3 : 0;
            ClearVest();
            for (int row = 0; row <= 1; row++)
            {
                SetVest(true, row, col, vestPower);
                SetVest(false, row, col, vestPower);
            }
            SendVest(130, LastEvent);
            SendArm(right, Mathf.RoundToInt(Mathf.Lerp(32f, 55f, s)), 130);
        }

        public void PlayOarPushOff(float side, float strength)
        {
            bool right = side >= 0f;
            LastEvent = "Толчок веслом";
            if (!CanPlay) return;

            float s = Mathf.Clamp01(strength);
            if (TryPlayDesignerEvent(oarPushOffEventId, Mathf.Lerp(0.6f, 1f, s), 1f, right ? 90f : 270f, 0.1f))
            {
                return;
            }

            int power = Mathf.RoundToInt(Mathf.Lerp(45f, 78f, s));
            int colOuter = right ? 3 : 0;
            int colInner = right ? 2 : 1;
            ClearVest();
            for (int row = 0; row <= 2; row++)
            {
                SetVest(true, row, colOuter, power);
                SetVest(false, row, colOuter, power);
                SetVest(true, row, colInner, Mathf.RoundToInt(power * 0.65f));
            }
            SendVest(160, LastEvent);
            SendArm(right, Mathf.RoundToInt(Mathf.Lerp(55f, 85f, s)), 150);
        }

        public void PlayPassengerStep(bool boarding, float side)
        {
            LastEvent = boarding ? "Посадка пассажира" : "Высадка пассажира";
            if (!CanPlay) return;
            if (TryPlayDesignerEvent(passengerStepEventId, boarding ? 0.85f : 0.65f, 1f, side >= 0f ? 90f : 270f, -0.25f))
            {
                return;
            }

            int colMin = side >= 0f ? 2 : 0;
            int colMax = side >= 0f ? 3 : 1;
            int power = boarding ? 44 : 30;
            ClearVest();
            for (int row = 2; row <= 3; row++)
            {
                for (int col = colMin; col <= colMax; col++)
                {
                    SetVest(true, row, col, power);
                    SetVest(false, row, col, power);
                }
            }
            SendVest(190, LastEvent);
        }

        public void PlayMotorEmpty()
        {
            LastEvent = "Мотор разряжен";
            if (!CanPlay) return;
            if (TryPlayDesignerEvent(motorEmptyEventId)) return;

            StartSequence(MotorEmptyRoutine());
        }

        public void PlayVoyageStart()
        {
            LastEvent = "Начало рейса";
            if (!CanPlay) return;
            if (TryPlayDesignerEvent(voyageStartEventId)) return;

            ClearVest();
            for (int row = 1; row <= 2; row++)
            {
                SetVest(true, row, 1, 34);
                SetVest(true, row, 2, 34);
            }
            SendVest(170, LastEvent);
        }

        public void PlayDock()
        {
            LastEvent = "Швартовка";
            if (!CanPlay) return;
            if (TryPlayDesignerEvent(dockEventId)) return;

            ClearVest();
            for (int row = 2; row <= 3; row++)
            {
                for (int col = 0; col < 4; col++)
                {
                    SetVest(true, row, col, 52);
                    SetVest(false, row, col, 52);
                }
            }
            SendVest(220, LastEvent);
        }

        public void PlayLanternOut()
        {
            LastEvent = "Фонарь погас";
            if (!CanPlay) return;
            if (TryPlayDesignerEvent(lanternOutEventId)) return;

            ClearVest();
            for (int row = 0; row <= 1; row++)
            {
                SetVest(true, row, 1, 32);
                SetVest(true, row, 2, 32);
            }
            SendVest(180, LastEvent);
        }

        public void PlayLanternRelit()
        {
            LastEvent = "Фонарь зажжён";
            if (!CanPlay) return;
            if (TryPlayDesignerEvent(lanternRelitEventId)) return;

            StartSequence(LanternRelitRoutine());
        }

        public void PlayChime()
        {
            LastEvent = "Финиш рейса";
            if (!CanPlay) return;
            if (TryPlayDesignerEvent(chimeEventId)) return;

            StartSequence(ChimeRoutine());
        }

        public void PlayTestPulse()
        {
            if (!IsAvailable)
            {
                RefreshConnection(true);
            }
            if (!IsAvailable)
            {
                LastEvent = "Тест (Player не запущен)";
                return;
            }
            if (GameSettings.Haptics <= 0.01f)
            {
                LastEvent = "Тест (вибрация 0%)";
                return;
            }
            StartSequence(TestPulseRoutine());
        }

        // ------------------------------------------------------------------ последовательности

        // Запускает корутину последовательного тактильного эффекта, предварительно остановив предыдущую.
        private void StartSequence(IEnumerator routine)
        {
            if (_sequenceRoutine != null) StopCoroutine(_sequenceRoutine);
            _sequenceRoutine = StartCoroutine(routine);
        }

        // Корутина (IEnumerator) выполняет волну заливания пошагово без блокировки основного потока игры.
        // yield return new WaitForSeconds(0.12f) ставит метод на паузу на 0.12 сек и продолжает со следующей строки.
        private IEnumerator SpillWaveRoutine(bool leftSide)
        {
            int colMin = leftSide ? 0 : 2;
            int colMax = leftSide ? 1 : 3;
            int[] rows = { 3, 2, 1 };
            int[] powers = { 80, 65, 45 };

            for (int step = 0; step < rows.Length; step++)
            {
                if (!CanPlay) break;
                ClearVest();
                for (int col = colMin; col <= colMax; col++)
                {
                    SetVest(true, rows[step], col, powers[step]);
                    SetVest(false, rows[step], col, powers[step]);
                }
                SendVest(140, "Заливание борта");
                yield return new WaitForSeconds(0.12f);
            }
            _spillRoutine = null;
        }

        private IEnumerator LanternRelitRoutine()
        {
            int[] powers = { 38, 50 };
            for (int step = 0; step < 2; step++)
            {
                if (!CanPlay) break;
                ClearVest();
                int r0 = step == 0 ? 2 : 0;
                for (int row = r0; row <= r0 + 1; row++)
                {
                    SetVest(true, row, 1, powers[step]);
                    SetVest(true, row, 2, powers[step]);
                }
                SendVest(150, "Фонарь зажжён");
                yield return new WaitForSeconds(0.13f);
            }
            _sequenceRoutine = null;
        }

        private IEnumerator ChimeRoutine()
        {
            int[][] rowBands = { new[] { 3 }, new[] { 2 }, new[] { 0, 1 } };
            for (int step = 0; step < rowBands.Length; step++)
            {
                if (!CanPlay) break;
                ClearVest();
                foreach (int row in rowBands[step])
                {
                    for (int col = 0; col < 4; col++)
                    {
                        SetVest(true, row, col, 35);
                    }
                }
                SendVest(140, "Финиш рейса");
                yield return new WaitForSeconds(0.13f);
            }
            _sequenceRoutine = null;
        }

        private IEnumerator MotorEmptyRoutine()
        {
            int[] powers = { 42, 22 };
            for (int step = 0; step < powers.Length; step++)
            {
                if (!CanPlay) break;
                ClearVest();
                for (int row = 2; row <= 3; row++)
                {
                    for (int col = 0; col < 4; col++)
                    {
                        SetVest(false, row, col, powers[step]);
                    }
                }
                SendVest(120, "Мотор разряжен");
                yield return new WaitForSeconds(0.14f);
            }
            _sequenceRoutine = null;
        }

        // Корутина для кнопки теста вибрации: поочерёдно включает передние и задние моторы жилета в реальном времени (даже на паузе).
        private IEnumerator TestPulseRoutine()
        {
            for (int pass = 0; pass < 2; pass++)
            {
                if (!IsAvailable || GameSettings.Haptics <= 0.01f) break;
                bool front = pass == 0;
                ClearVest();
                for (int row = 0; row < 4; row++)
                {
                    for (int col = 0; col < 4; col++)
                    {
                        SetVest(front, row, col, 60);
                    }
                }
                SendVest(200, front ? "Тест: грудь" : "Тест: спина");
                SendArm(false, 60, 200);
                SendArm(true, 60, 200);
                yield return new WaitForSecondsRealtime(0.24f);
            }
            _sequenceRoutine = null;
        }

        // ------------------------------------------------------------------ низкий уровень

        private bool TryPlayDesignerEvent(string eventId, float intensity = 1f, float duration = 1f, float angleX = 0f, float offsetY = 0f)
        {
            if (!_hasDeployedEvents || string.IsNullOrEmpty(eventId)) return false;
            try
            {
                int id = BhapticsLibrary.PlayParam(eventId, Mathf.Clamp(intensity * GameSettings.Haptics, 0f, 1.5f), duration, angleX, offsetY);
                return id >= 0;
            }
            catch (Exception e)
            {
                LastError = e.Message;
                return false;
            }
        }

        private void ClearVest() => Array.Clear(_vest, 0, VestMotorCount);

        // Ограничиваем координаты (0..3) и мощность мотора (0..100) через Mathf.Clamp, чтобы не выйти за границы массива жилета.
        private void SetVest(bool front, int row, int col, int value)
        {
            int r = Mathf.Clamp(row, 0, 3);
            int c = Mathf.Clamp(col, 0, 3);
            int index = (front ? 0 : 16) + r * 4 + c;
            int scaled = Mathf.Clamp(Mathf.RoundToInt(value * GameSettings.Haptics), 0, 100);
            if (scaled > _vest[index]) _vest[index] = scaled;
        }

        private void SendVest(int durationMs, string label)
        {
            LastEvent = label;
            try
            {
                BhapticsLibrary.PlayMotors((int)PositionType.Vest, _vest, durationMs);
            }
            catch (Exception e)
            {
                LastError = e.Message;
            }
        }

        private void SendArm(bool right, int intensity, int durationMs)
        {
            int scaled = Mathf.Clamp(Mathf.RoundToInt(intensity * GameSettings.Haptics), 0, 100);
            if (scaled <= 0) return;
            for (int i = 0; i < ArmMotorCount; i++) _arm[i] = scaled;
            try
            {
                BhapticsLibrary.PlayMotors((int)(right ? PositionType.ForearmR : PositionType.ForearmL), _arm, durationMs);
            }
            catch (Exception e)
            {
                LastError = e.Message;
            }
        }
    }
}
