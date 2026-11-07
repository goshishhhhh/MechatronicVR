using Ferry.Boat;
using Futurift;
using Futurift.DataSenders;
using Futurift.Options;
using UnityEngine;

namespace Ferry.Platform
{
    /// <summary>
    /// Передаёт наклон лодки платформе Futurift. Без железа работает как симулятор:
    /// считает и показывает целевые углы, ничего не отправляя.
    /// </summary>
    public class PlatformBridge : MonoBehaviour
    {
        [Header("Источник")]
        [SerializeField] private BoatMotion boat;

        [Header("Отправка на железо")]
        [SerializeField] private bool sendToHardware;
        [SerializeField] private string ipAddress = "127.0.0.1";
        [SerializeField] private int port = 6065;

        [Header("Углы платформы")]
        [Tooltip("Доля реального наклона лодки, передаваемая платформе.")]
        [SerializeField, Range(0f, 1f)] private float gain = 0.7f;
        [SerializeField] private Vector2 pitchLimits = new Vector2(-15f, 21f);
        [SerializeField] private float rollLimit = 18f;
        [Tooltip("Плавность на стороне платформы, 1/сек.")]
        [SerializeField, Min(0.1f)] private float smoothing = 8f;

        [Header("Знаки осей (проверить на железе)")]
        [Tooltip("Futurift ждёт тангаж как в Unity: положительный — нос вниз.")]
        [SerializeField] private bool invertPitch = true;
        [SerializeField] private bool invertRoll;

        private FutuRiftController _controller;
        private float _pitch;
        private float _roll;

        /// <summary>Текущий угол платформы, градусы, в осях Futurift.</summary>
        public float Pitch => _pitch;

        /// <summary>Текущий крен платформы, градусы, в осях Futurift.</summary>
        public float Roll => _roll;

        public Vector2 PitchLimits => pitchLimits;
        public float RollLimit => rollLimit;
        public bool SendToHardware => sendToHardware;
        public bool HardwareConnected => _controller != null && _controller.IsConnected;

        private void OnEnable()
        {
            if (!sendToHardware)
            {
                return;
            }

            var options = new UdpOptions { ip = ipAddress, port = port };
            _controller = new FutuRiftController(new UdpPortSender(options));
            _controller.Start();
        }

        private void OnDisable()
        {
            if (_controller == null)
            {
                return;
            }

            _controller.Pitch = 0f;
            _controller.Roll = 0f;
            _controller.Stop();
            _controller = null;
        }

        private void Update()
        {
            if (boat == null)
            {
                return;
            }

            float targetPitch = boat.PitchDeg * gain * (invertPitch ? -1f : 1f);
            float targetRoll = boat.RollDeg * gain * (invertRoll ? -1f : 1f);

            targetPitch = Mathf.Clamp(targetPitch, pitchLimits.x, pitchLimits.y);
            targetRoll = Mathf.Clamp(targetRoll, -rollLimit, rollLimit);

            if (Ferry.Game.GameMenu.IsBlocking) { targetPitch = 0f; targetRoll = 0f; }
            float k = 1f - Mathf.Exp(-smoothing * Time.unscaledDeltaTime);
            _pitch = Mathf.Lerp(_pitch, targetPitch, k);
            _roll = Mathf.Lerp(_roll, targetRoll, k);

            if (_controller != null)
            {
                _controller.Pitch = _pitch;
                _controller.Roll = _roll;
            }
        }
    }
}
