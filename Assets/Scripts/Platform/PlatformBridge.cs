using System;
using Ferry.Boat;
using Ferry.Game;
using Futurift;
using Futurift.DataSenders;
using Futurift.Options;
using UnityEngine;

namespace Ferry.Platform
{
    // Передаёт наклон лодки платформе Futurift. Без железа работает как симулятор:
    // считает и показывает целевые углы, ничего не отправляя.
    public class PlatformBridge : MonoBehaviour
    {
        [Header("Источник")]
        [SerializeField] private BoatMotion boat;

        [Header("Отправка на железо")]
        [SerializeField] private bool sendToHardware;
        [SerializeField] private string ipAddress = "127.0.0.1";
        [SerializeField] private int port = 6065;
        [Tooltip("Частота отправки команд платформе, Гц. Выше — меньше задержка, но больше нагрузка на сеть.")]
        [SerializeField, Range(10, 60)] private int sendRateHz = 40;
        private const float LabAngle = 5f;
        private const float LabRate = 8f;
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
        [Tooltip("Futurift ждёт тангаж как в Unity: положительный - нос вниз.")]
        [SerializeField] private bool invertPitch = true;
        [SerializeField] private bool invertRoll;

        private FutuRiftController _controller;
        private float _pitch;
        private float _roll;
        private bool _labMode;
        private float _axisTestTime = -1f;
        private string _startError = string.Empty;
        private LevelDirector _voyage;

        // Текущий угол платформы, градусы, в осях Futurift.
        public float Pitch => _pitch;

        // Текущий крен платформы, градусы, в осях Futurift.
        public float Roll => _roll;

        public Vector2 PitchLimits => pitchLimits;
        public float RollLimit => rollLimit;
        public bool SendToHardware => sendToHardware;
        public bool HardwareConnected => _controller != null && _controller.IsConnected;
        public int SendRateHz => sendRateHz;
        public string LastError => _controller != null ? _controller.LastError : _startError;
        public bool LabMode => _labMode;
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
        public string LabStatus => !string.IsNullOrEmpty(LastError) ? "Futurift · ошибка отправки"
            : sendToHardware ? "Futurift · UDP включён · F2 — отключить" : "Futurift · UDP выключен · F2 — включить";

        private void Awake()
        {
            _labMode = !Application.isEditor && Array.IndexOf(Environment.GetCommandLineArgs(), "-futurift") >= 0;
            _voyage = GetComponent<LevelDirector>();
            sendToHardware = false;
            invertPitch = GameSettings.InvertPitch;
            invertRoll = GameSettings.InvertRoll;
        }

        public void StartAxisTest() => _axisTestTime = 0f;

        public void StopAxisTest()
        {
            _axisTestTime = -1f;
            AxisTestLabel = string.Empty;
        }

        private void OnDisable() => StopHardware();
        private void OnApplicationFocus(bool focused) { if (!focused) SetHardware(false); }
        private void OnApplicationPause(bool paused) { if (paused) SetHardware(false); }

        // Включить или выключить отправку на платформу без пересборки сцены (F2).
        public void SetHardware(bool enabled)
        {
            if (enabled && _labMode)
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

            // Успеть вернуть платформу в ноль до остановки таймера,
            // иначе она останется в последнем наклоне после выхода из игры.
            _controller.StopAtNeutral();
            _controller = null;
        }

        private void Update()
        {
            var kb = UnityEngine.InputSystem.Keyboard.current;
            if (_labMode && kb != null && kb.f2Key.wasPressedThisFrame)
            {
                SetHardware(!sendToHardware);
            }
            if (kb != null && kb.f4Key.wasPressedThisFrame && !GameMenu.IsBlocking)
            {
                if (IsTestingAxes) StopAxisTest();
                else StartAxisTest();
            }

            if (GameMenu.IsBlocking)
            {
                StopAxisTest();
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
            if (_labMode)
            {
                targetPitch = Mathf.Clamp(targetPitch, -LabAngle, LabAngle);
                targetRoll = Mathf.Clamp(targetRoll, -LabAngle, LabAngle);
            }

            float k = 1f - Mathf.Exp(-smoothing * Time.unscaledDeltaTime);
            float maxStep = _labMode ? LabRate * Mathf.Min(Time.unscaledDeltaTime, .05f) : float.PositiveInfinity;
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
