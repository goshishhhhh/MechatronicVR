using System;
using Ferry.Boat;
using Ferry.Game;
using Futurift;
using Futurift.DataSenders;
using Futurift.Options;
using UnityEngine;

namespace Ferry.Platform
{
    // Передаёт наклон лодки платформе Futurift. В редакторе работает как симулятор углов.
    public class PlatformBridge : MonoBehaviour
    {
        [Header("Источник")]
        [SerializeField] private BoatMotion boat;

        [Header("Отправка на железо")]
        [SerializeField] private bool sendToHardware;
        [SerializeField] private string ipAddress = "127.0.0.1";
        [SerializeField] private int port = 6065;
        [Tooltip("Частота отправки команд платформе, Гц.")]
        [SerializeField, Range(10, 60)] private int sendRateHz = 40;
        private const float SafeAngle = 6f;
        private const float SafeRate = 10f;
        private const float TestAngle = 3f;
        private const float TestDuration = 10.4f;

        [Header("Углы платформы")]
        [Tooltip("Доля реального наклона лодки, передаваемая платформе.")]
        [SerializeField, Range(0f, 1f)] private float gain = 0.7f;
        [SerializeField] private Vector2 pitchLimits = new Vector2(-15f, 21f);
        [SerializeField] private float rollLimit = 18f;
        [Tooltip("Плавность на стороне платформы, 1/сек.")]
        [SerializeField, Min(0.1f)] private float smoothing = 8f;

        [Header("Знаки осей (проверить на железе)")]
        [SerializeField] private bool invertPitch = true;
        [SerializeField] private bool invertRoll;

        private FutuRiftController _controller;
        private float _pitch;
        private float _roll;
        private bool _canUseHardware;
        private float _axisTestTime = -1f;
        private string _startError = string.Empty;
        private LevelDirector _voyage;

        public float Pitch => _pitch;
        public float Roll => _roll;
        public Vector2 PitchLimits => pitchLimits;
        public float RollLimit => rollLimit;
        public bool SendToHardware => sendToHardware;
        public bool HardwareConnected => _controller != null && _controller.IsConnected;
        public int SendRateHz => sendRateHz;
        public string LastError => _controller != null ? _controller.LastError : _startError;
        public bool LabMode => _canUseHardware;
        public string EndpointText => $"{ipAddress}:{port}";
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
        public string LabStatus => !string.IsNullOrEmpty(LastError) ? "Futurift / ошибка отправки"
            : sendToHardware ? $"Futurift UDP {EndpointText} · F2 - выкл" : $"Futurift выключен · F2 - вкл ({EndpointText})";

        private void Awake()
        {
            _canUseHardware = !Application.isEditor;
            _voyage = GetComponent<LevelDirector>();
            sendToHardware = false;
            invertPitch = GameSettings.InvertPitch;
            invertRoll = GameSettings.InvertRoll;
        }

        private void Start()
        {
            if (_canUseHardware)
            {
                StartHardware();
            }
        }

        private void OnDisable() => StopHardware();
        private void OnApplicationQuit() => StopHardware();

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

            var options = new UdpOptions { ip = ipAddress, port = port };
            var senderOptions = new FutuRiftOptions { interval = 1000.0 / Mathf.Clamp(sendRateHz, 10, 60) };
            try
            {
                _controller = new FutuRiftController(new UdpPortSender(options), senderOptions);
                _controller.Start();
                _startError = string.Empty;
                _pitch = _roll = 0f;
                sendToHardware = true;
            }
            catch (Exception error)
            {
                StopHardware();
                _startError = error.Message;
                Debug.LogWarning("Futurift: " + _startError);
            }
        }

        private void StopHardware()
        {
            StopAxisTest();
            sendToHardware = false;
            if (_controller == null)
            {
                return;
            }

            // Возвращаем платформу в ноль до остановки таймера отправки.
            _controller.StopAtNeutral();
            _controller = null;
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

            float targetPitch = 0f;
            float targetRoll = 0f;
            if (IsTestingAxes)
            {
                SampleAxisTest(out targetPitch, out targetRoll);
            }
            else if (boat != null && !GameMenu.IsBlocking && (_voyage == null || !_voyage.IsFinished))
            {
                targetPitch = boat.PitchDeg * gain * (InvertPitch ? -1f : 1f);
                targetRoll = boat.RollDeg * gain * (InvertRoll ? -1f : 1f);
            }

            targetPitch = Mathf.Clamp(targetPitch, pitchLimits.x, pitchLimits.y);
            targetRoll = Mathf.Clamp(targetRoll, -rollLimit, rollLimit);
            if (_canUseHardware)
            {
                targetPitch = Mathf.Clamp(targetPitch, -SafeAngle, SafeAngle);
                targetRoll = Mathf.Clamp(targetRoll, -SafeAngle, SafeAngle);
            }

            float dt = Mathf.Min(Time.unscaledDeltaTime, 0.05f);
            float k = 1f - Mathf.Exp(-smoothing * dt);
            float maxStep = _canUseHardware ? SafeRate * dt : float.PositiveInfinity;
            _pitch = Mathf.MoveTowards(_pitch, Mathf.Lerp(_pitch, targetPitch, k), maxStep);
            _roll = Mathf.MoveTowards(_roll, Mathf.Lerp(_roll, targetRoll, k), maxStep);

            if (_controller != null)
            {
                _controller.SetAngles(_pitch, _roll);
            }
        }

        private void SampleAxisTest(out float targetPitch, out float targetRoll)
        {
            _axisTestTime += Mathf.Min(Time.unscaledDeltaTime, 0.05f);
            float testP = 0f;
            float testR = 0f;

            if (_axisTestTime < 2.0f) { testP = TestAngle; AxisTestLabel = "Pitch +3° (нос вверх)"; }
            else if (_axisTestTime < 4.0f) { testP = -TestAngle; AxisTestLabel = "Pitch -3° (нос вниз)"; }
            else if (_axisTestTime < 5.2f) { AxisTestLabel = "Нейтраль"; }
            else if (_axisTestTime < 7.2f) { testR = TestAngle; AxisTestLabel = "Roll +3° (правый борт вверх)"; }
            else if (_axisTestTime < 9.2f) { testR = -TestAngle; AxisTestLabel = "Roll -3° (левый борт вверх)"; }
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
