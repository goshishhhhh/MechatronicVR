using System;
using System.IO.MemoryMappedFiles;
using System.IO.Ports;
using Ferry.Boat;
using Ferry.Game;
using Ferry.Water;
using Futurift;
using Futurift.DataSenders;
using Futurift.Options;
using UnityEngine;

namespace Ferry.Platform
{
    // Передаёт углы лодки платформе: Futurift (UDP/COM) и общую память 2DOF (2DOFMemoryDataGrabber).
    public class PlatformBridge : MonoBehaviour
    {
        public static PlatformBridge Instance { get; private set; }

        [Header("Источник")]
        [SerializeField] private BoatMotion boat;

        [Header("Динамика капсулы")]
        [SerializeField] private float accelPitchGain = 1.35f;
        [SerializeField] private float turnRollGain = 2.6f;
        [SerializeField] private float turbulenceGain = 1.1f;
        [SerializeField] private float impactShakeGain = 2.4f;

        [Header("Отправка на железо")]
        [SerializeField] private bool sendToHardware;
        [SerializeField] private string ipAddress = "127.0.0.1";
        [SerializeField] private int port = 6065;
        [Tooltip("Частота отправки команд платформе, Гц.")]
        [SerializeField, Range(10, 60)] private int sendRateHz = 40;
        private const float SafeAngle = 10f;
        private const float SafeRate = 18f;
        private const float TestAngle = 5f;
        private const float TestDuration = 10.4f;
        private const string ShmMapName = "2DOFMemoryDataGrabber";

        [Header("Углы платформы")]
        [Tooltip("Доля реального наклона лодки, передаваемая платформе.")]
        [SerializeField, Range(0f, 1f)] private float gain = 0.85f;
        [SerializeField] private Vector2 pitchLimits = new Vector2(-15f, 21f);
        [SerializeField] private float rollLimit = 18f;
        [Tooltip("Плавность на стороне платформы, 1/сек.")]
        [SerializeField, Min(0.1f)] private float smoothing = 8f;

        [Header("Знаки осей (проверить на железе)")]
        [SerializeField] private bool invertPitch = false;
        [SerializeField] private bool invertRoll = true;

        private FutuRiftController _controller;
        private MemoryMappedFile _shmFile;
        private MemoryMappedViewAccessor _shmView;
        private readonly double[] _shmData = new double[6];
        private float _nextShmWrite;
        private string _shmError = string.Empty;

        private float _pitch;
        private float _roll;
        private bool _canUseHardware;
        private float _axisTestTime = -1f;
        private string _startError = string.Empty;
        private string[] _comPorts = Array.Empty<string>();
        private LevelDirector _voyage;
        private BoatController _boatController;
        private float _prevSpeed;
        private float _smoothAccel;
        private float _impactTime;
        private float _impactStrength;
        private float _impactSign = 1f;
        private float _turbSeed;

        public float Pitch => _pitch;
        public float Roll => _roll;
        public float DynamicPitch { get; private set; }
        public float DynamicRoll { get; private set; }
        public Vector2 PitchLimits => pitchLimits;
        public float RollLimit => rollLimit;
        public bool SendToHardware => sendToHardware;
        public bool HardwareConnected => _controller != null && _controller.IsConnected;
        public int SendRateHz => sendRateHz;
        public string LastError => _controller != null && !string.IsNullOrEmpty(_controller.LastError) ? _controller.LastError : _startError;
        public bool LabMode => _canUseHardware;
        public bool ShmActive => _shmView != null;
        public string ShmError => _shmError;
        public string EndpointText => string.IsNullOrEmpty(GameSettings.PlatformCom)
            ? $"{GameSettings.PlatformIp}:{GameSettings.PlatformPort}"
            : GameSettings.PlatformCom;
        public string TransportText => string.IsNullOrEmpty(GameSettings.PlatformCom)
            ? $"UDP {GameSettings.PlatformIp}:{GameSettings.PlatformPort}"
            : GameSettings.PlatformCom;
        public string[] AvailableComPorts => _comPorts;
        public bool IsTestingAxes => _axisTestTime >= 0f;
        public string AxisTestLabel { get; private set; } = string.Empty;
        public bool InvertPitch
        {
            get => GameSettings.InvertPitch;
            set { GameSettings.InvertPitch = value; invertPitch = value; GameSettings.Save(); }
        }
        public bool InvertRoll
        {
            get => GameSettings.InvertRoll;
            set { GameSettings.InvertRoll = value; invertRoll = value; GameSettings.Save(); }
        }
        public string LabStatus => !string.IsNullOrEmpty(LastError) ? "Платформа / ошибка: " + LastError
            : sendToHardware ? $"Стенд {TransportText} · вкл" : $"Стенд {TransportText} · выкл";

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics() => Instance = null;

        // Awake задаёт Singleton, подтягивает настройки инверсии осей и сканирует COM-порты.
        // Вызывается раньше Start и OnEnable любых других скриптов, поэтому Instance уже готов к их обращению.
        private void Awake()
        {
            Instance = this;
            _canUseHardware = !Application.isEditor;
            _voyage = GetComponent<LevelDirector>();
            _boatController = boat != null ? boat.GetComponent<BoatController>() : FindAnyObjectByType<BoatController>();
            _turbSeed = UnityEngine.Random.value * 100f;
            sendToHardware = false;
            invertPitch = GameSettings.InvertPitch;
            invertRoll = GameSettings.InvertRoll;
            RefreshComPorts();
        }

        private void Start()
        {
            if (_canUseHardware)
            {
                StartHardware();
            }
        }

        private void OnDestroy()
        {
            if (Instance == this) Instance = null;
        }

        private void OnDisable() => StopHardware();
        private void OnApplicationQuit() => StopHardware();

        public void PulseImpact(float side, float strength)
        {
            _impactTime = 0.55f;
            _impactStrength = Mathf.Clamp01(strength);
            _impactSign = side >= 0f ? 1f : -1f;
        }

        public void RefreshComPorts()
        {
            try
            {
                _comPorts = SerialPort.GetPortNames();
                Array.Sort(_comPorts, StringComparer.OrdinalIgnoreCase);
            }
            catch
            {
                _comPorts = Array.Empty<string>();
            }
        }

        public void SetUdp(string ip, int udpPort)
        {
            GameSettings.PlatformIp = string.IsNullOrWhiteSpace(ip) ? "127.0.0.1" : ip.Trim();
            GameSettings.PlatformPort = Mathf.Clamp(udpPort, 1, 65535);
            GameSettings.PlatformCom = "";
            ipAddress = GameSettings.PlatformIp;
            port = GameSettings.PlatformPort;
            GameSettings.Save();
            if (sendToHardware)
            {
                StopHardware();
                StartHardware();
            }
        }

        public void CycleComPort()
        {
            RefreshComPorts();
            if (_comPorts.Length == 0)
            {
                GameSettings.PlatformCom = "";
            }
            else if (string.IsNullOrEmpty(GameSettings.PlatformCom))
            {
                GameSettings.PlatformCom = _comPorts[0];
            }
            else
            {
                int idx = Array.FindIndex(_comPorts, p => string.Equals(p, GameSettings.PlatformCom, StringComparison.OrdinalIgnoreCase));
                GameSettings.PlatformCom = (idx >= 0 && idx + 1 < _comPorts.Length) ? _comPorts[idx + 1] : "";
            }
            GameSettings.Save();
            if (sendToHardware)
            {
                StopHardware();
                StartHardware();
            }
        }

        public void StartAxisTest() => _axisTestTime = 0f;

        public void StopAxisTest()
        {
            _axisTestTime = -1f;
            AxisTestLabel = string.Empty;
        }

        public void SetHardware(bool enabled)
        {
            if (enabled && _canUseHardware)
            {
                StartHardware();
            }
            else
            {
                StopHardware();
            }
        }

        private void StartHardware()
        {
            if (_controller != null)
            {
                return;
            }

            StartSharedMemory();
            string comName = GameSettings.PlatformCom;
            string udpIp = string.IsNullOrEmpty(GameSettings.PlatformIp) ? ipAddress : GameSettings.PlatformIp;
            int udpPort = GameSettings.PlatformPort > 0 ? GameSettings.PlatformPort : port;

            IDataSender sender;
            if (!string.IsNullOrEmpty(comName) && TryParseComNumber(comName, out int comNum))
            {
                sender = new ComPortSender(new ComPortOptions { comPort = comNum });
            }
            else
            {
                sender = new UdpPortSender(new UdpOptions { ip = udpIp, port = udpPort });
            }

            var senderOptions = new FutuRiftOptions { interval = 1000.0 / Mathf.Clamp(sendRateHz, 10, 60) };
            try
            {
                _controller = new FutuRiftController(sender, senderOptions);
                _controller.Start();
                _startError = string.Empty;
                _pitch = _roll = 0f;
                sendToHardware = true;
            }
            catch (Exception error)
            {
                if (_controller != null)
                {
                    try { _controller.Dispose(); } catch { }
                    _controller = null;
                }
                _startError = error.Message;
                sendToHardware = _shmView != null;
                Debug.LogWarning("Futurift: " + _startError);
            }
        }

        private void StopHardware()
        {
            StopAxisTest();
            sendToHardware = false;
            WriteSharedMemory(0f, 0f, true);
            StopSharedMemory();
            if (_controller == null)
            {
                return;
            }

            try { _controller.StopAtNeutral(); }
            catch { }
            _controller = null;
        }

        private void StartSharedMemory()
        {
            if (_shmView != null) return;
            try
            {
                _shmFile = MemoryMappedFile.CreateOrOpen(ShmMapName, 48);
                _shmView = _shmFile.CreateViewAccessor(0, 48);
                _shmError = string.Empty;
            }
            catch (Exception e)
            {
                _shmError = e.Message;
                StopSharedMemory();
            }
        }

        private void StopSharedMemory()
        {
            try { _shmView?.Dispose(); } catch { }
            try { _shmFile?.Dispose(); } catch { }
            _shmView = null;
            _shmFile = null;
        }

        private void WriteSharedMemory(float pitch, float roll, bool force)
        {
            if (_shmView == null) return;
            if (!force && Time.unscaledTime < _nextShmWrite) return;
            _nextShmWrite = Time.unscaledTime + 0.02f;
            _shmData[0] = pitch;
            _shmData[1] = 0.0;
            _shmData[2] = roll;
            _shmData[3] = 0.0;
            _shmData[4] = 0.0;
            _shmData[5] = 0.0;
            try
            {
                _shmView.WriteArray(0, _shmData, 0, 6);
            }
            catch (Exception e)
            {
                _shmError = e.Message;
            }
        }

        private static bool TryParseComNumber(string portName, out int number)
        {
            number = 0;
            if (string.IsNullOrEmpty(portName)) return false;
            string s = portName.Trim();
            if (s.StartsWith("COM", StringComparison.OrdinalIgnoreCase)) s = s.Substring(3);
            return int.TryParse(s, out number) && number > 0;
        }

        private void Update()
        {
            var kb = UnityEngine.InputSystem.Keyboard.current;
            if (_canUseHardware && kb != null && kb.f2Key.wasPressedThisFrame)
            {
                SetHardware(!sendToHardware);
            }
            if (kb != null && kb.f4Key.wasPressedThisFrame)
            {
                if (IsTestingAxes) StopAxisTest();
                else StartAxisTest();
            }

            float dt = Mathf.Min(Time.unscaledDeltaTime, 0.05f);
            float targetPitch = 0f;
            float targetRoll = 0f;
            if (IsTestingAxes)
            {
                _smoothAccel = 0f;
                _impactTime = 0f;
                DynamicPitch = 0f;
                DynamicRoll = 0f;
                if (_boatController != null) _prevSpeed = _boatController.Speed;
                SampleAxisTest(out targetPitch, out targetRoll);
            }
            else if (boat != null && !GameMenu.IsBlocking && (_voyage == null || !_voyage.IsFinished))
            {
                float dynPitch = 0f;
                float dynRoll = 0f;

                if (_boatController != null)
                {
                    if (dt > 0.0001f)
                    {
                        float rawAccel = Mathf.Clamp((_boatController.Speed - _prevSpeed) / dt, -6f, 6f);
                        _prevSpeed = _boatController.Speed;
                        _smoothAccel = Mathf.Lerp(_smoothAccel, rawAccel, 1f - Mathf.Exp(-5f * dt));
                    }
                    dynPitch += Mathf.Clamp(_smoothAccel * accelPitchGain, -3.5f, 3.5f);

                    float speed01 = Mathf.Clamp01(Mathf.Abs(_boatController.Speed) / 3.5f);
                    dynRoll += Mathf.Clamp(_boatController.TurnInput * speed01 * turnRollGain, -3.0f, 3.0f);

                    if (_boatController.MotorActive)
                    {
                        dynPitch += 0.22f * _boatController.MotorThrottle * Mathf.Sin(Time.time * 42f);
                    }
                }

                float waveScale = RiverReach.WaveScale(boat.transform.position.x, boat.transform.position.z);
                float rapids01 = Mathf.Clamp01((waveScale - 1.02f) / 0.85f);
                if (GameSettings.Windy) rapids01 = Mathf.Clamp01(rapids01 + 0.25f);
                if (rapids01 > 0.001f)
                {
                    float t = Time.time;
                    float noiseP = (Mathf.PerlinNoise(t * 2.4f + _turbSeed, 0.3f) - 0.5f) * 2f;
                    float noiseR = (Mathf.PerlinNoise(0.7f, t * 2.8f + _turbSeed) - 0.5f) * 2f;
                    float chopP = (noiseP * 0.65f + Mathf.Sin(t * 9.5f + _turbSeed) * 0.35f) * rapids01 * turbulenceGain;
                    float chopR = (noiseR * 0.65f + Mathf.Cos(t * 11.2f + _turbSeed) * 0.35f) * rapids01 * turbulenceGain;
                    dynPitch += Mathf.Clamp(chopP, -1.2f, 1.2f);
                    dynRoll += Mathf.Clamp(chopR, -1.2f, 1.2f);
                }

                if (_impactTime > 0f)
                {
                    _impactTime = Mathf.Max(0f, _impactTime - dt);
                    float elapsed = 0.55f - _impactTime;
                    float env = Mathf.Exp(-6.5f * elapsed) * _impactStrength * impactShakeGain;
                    dynPitch += Mathf.Sin(elapsed * 30f) * env * 0.7f;
                    dynRoll += Mathf.Cos(elapsed * 26f) * env * _impactSign;
                }

                dynPitch *= GameSettings.Rocking;
                dynRoll *= GameSettings.Rocking;
                DynamicPitch = dynPitch;
                DynamicRoll = dynRoll;

                targetPitch = (boat.PitchDeg + dynPitch) * gain * (InvertPitch ? -1f : 1f);
                targetRoll = (boat.RollDeg + dynRoll) * gain * (InvertRoll ? -1f : 1f);
            }
            else
            {
                _smoothAccel = 0f;
                _impactTime = 0f;
                DynamicPitch = 0f;
                DynamicRoll = 0f;
                if (_boatController != null) _prevSpeed = _boatController.Speed;
            }

            // Итоговое ограничение углов платформы: Clamp защищает механику стенда от опасных углов.
            if (float.IsNaN(targetPitch) || float.IsInfinity(targetPitch)) targetPitch = 0f;
            if (float.IsNaN(targetRoll) || float.IsInfinity(targetRoll)) targetRoll = 0f;
            targetPitch = Mathf.Clamp(targetPitch, pitchLimits.x, pitchLimits.y);
            targetRoll = Mathf.Clamp(targetRoll, -rollLimit, rollLimit);
            if (_canUseHardware)
            {
                targetPitch = Mathf.Clamp(targetPitch, -SafeAngle, SafeAngle);
                targetRoll = Mathf.Clamp(targetRoll, -SafeAngle, SafeAngle);
            }

            // Плавный Lerp + ограничение скорости углов (SafeRate град/с), чтобы капсула двигалась мягко и безопасно.
            float k = 1f - Mathf.Exp(-smoothing * dt);
            float maxStep = _canUseHardware ? SafeRate * dt : float.PositiveInfinity;
            _pitch = Mathf.MoveTowards(_pitch, Mathf.Lerp(_pitch, targetPitch, k), maxStep);
            _roll = Mathf.MoveTowards(_roll, Mathf.Lerp(_roll, targetRoll, k), maxStep);

            if (_controller != null)
            {
                _controller.SetAngles(_pitch, _roll);
            }
            if (sendToHardware)
            {
                WriteSharedMemory(_pitch, _roll, false);
            }
        }

        private void SampleAxisTest(out float targetPitch, out float targetRoll)
        {
            _axisTestTime += Mathf.Min(Time.unscaledDeltaTime, 0.05f);
            float testP = 0f;
            float testR = 0f;

            if (_axisTestTime < 2.0f) { testP = TestAngle; AxisTestLabel = $"Pitch +{TestAngle:0}° (нос вверх)"; }
            else if (_axisTestTime < 4.0f) { testP = -TestAngle; AxisTestLabel = $"Pitch -{TestAngle:0}° (нос вниз)"; }
            else if (_axisTestTime < 5.2f) { AxisTestLabel = "Нейтраль"; }
            else if (_axisTestTime < 7.2f) { testR = TestAngle; AxisTestLabel = $"Roll +{TestAngle:0}° (правый вверх)"; }
            else if (_axisTestTime < 9.2f) { testR = -TestAngle; AxisTestLabel = $"Roll -{TestAngle:0}° (левый вверх)"; }
            else if (_axisTestTime < TestDuration) { AxisTestLabel = "Возврат в ноль"; }
            else
            {
                StopAxisTest();
                targetPitch = 0f;
                targetRoll = 0f;
                return;
            }

            targetPitch = testP * (InvertPitch ? -1f : 1f);
            targetRoll = testR * (InvertRoll ? -1f : 1f);
        }
    }
}
