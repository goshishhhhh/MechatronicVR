using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.XR;
using UnityEngine.XR;

namespace Ferry.XR
{
    /// <summary>
    /// Обзор мышью для теста без шлема (правая кнопка мыши + движение).
    /// Включается только если VR-устройства нет, в шлеме ничего не делает.
    /// </summary>
    public class DesktopLook : MonoBehaviour
    {
        [SerializeField] private TrackedPoseDriver poseDriver;
        [SerializeField, Min(0.01f)] private float sensitivity = 0.12f;
        [SerializeField] private float maxYaw = 110f;
        [SerializeField] private float maxPitch = 60f;
        [Tooltip("Начальный наклон взгляда вниз без шлема, чтобы в кадре были руки и вёсла.")]
        [SerializeField] private float startPitch = 16f;
        [Tooltip("Вертикальный угол обзора без шлема: шире, чтобы видеть вёсла по бокам.")]
        [SerializeField] private float desktopFov = 82f;

        private InputAction _delta;
        private InputAction _hold;
        private float _yaw;
        private float _pitch;

        /// <summary>True, если камера управляется мышью, а не шлемом.</summary>
        public static bool Active { get; private set; }

        private void Awake()
        {
            Active = !XRSettings.isDeviceActive && InputSystem.GetDevice<XRHMD>() == null;
            if (Active && poseDriver != null)
            {
                poseDriver.enabled = false;
            }

            if (Active)
            {
                _pitch = startPitch;
                var cam = GetComponent<Camera>();
                if (cam != null)
                {
                    cam.fieldOfView = desktopFov;
                }
            }

            _delta = new InputAction("LookDelta", InputActionType.Value, "<Mouse>/delta");
            _hold = new InputAction("LookHold", InputActionType.Button, "<Mouse>/rightButton");
        }

        private void OnEnable()
        {
            _delta.Enable();
            _hold.Enable();
        }

        private void OnDisable()
        {
            _delta.Disable();
            _hold.Disable();
        }

        private void OnDestroy()
        {
            _delta.Dispose();
            _hold.Dispose();
            Active = false;
        }

        private void Update()
        {
            if (Ferry.Game.GameMenu.IsBlocking) return;
            if (!Active)
            {
                return;
            }

            if (_hold.IsPressed())
            {
                Vector2 d = _delta.ReadValue<Vector2>() * sensitivity;
                _yaw = Mathf.Clamp(_yaw + d.x, -maxYaw, maxYaw);
                _pitch = Mathf.Clamp(_pitch - d.y, -maxPitch, maxPitch);
            }

            // Наклон корпуса игрока (Q/E): камера чуть смещается и кренится в ту же сторону.
            float lean = Ferry.Boat.BoatBalance.Lean;
            transform.localPosition = new Vector3(lean * 0.12f, 0f, 0f);
            transform.localRotation = Quaternion.Euler(_pitch, _yaw, -lean * 4f);
        }
    }
}
