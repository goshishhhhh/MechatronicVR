using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.XR;
using UnityEngine.XR;

namespace Ferry.XR
{
    // Обзор мышью для ПК без шлема (ПКМ + мышь). В VR автоматически отключается.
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
        private Camera _cam;

        public static bool Active { get; private set; }

        private void Awake()
        {
            _cam = GetComponent<Camera>();
            bool xrActive = XRSettings.isDeviceActive || InputSystem.GetDevice<XRHMD>() != null;
            ApplyMode(!xrActive);

            _delta = new InputAction("LookDelta", InputActionType.Value, "<Mouse>/delta");
            _hold = new InputAction("LookHold", InputActionType.Button, "<Mouse>/rightButton");
        }

        private void ApplyMode(bool desktop)
        {
            Active = desktop;
            if (poseDriver != null)
            {
                poseDriver.enabled = !desktop;
            }
            if (desktop)
            {
                _pitch = startPitch;
                if (_cam != null) _cam.fieldOfView = desktopFov;
            }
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
            bool xrActive = XRSettings.isDeviceActive || InputSystem.GetDevice<XRHMD>() != null;
            if (Active == xrActive)
            {
                ApplyMode(!xrActive);
            }

            if (Ferry.Game.GameMenu.IsBlocking || !Active)
            {
                return;
            }

            if (_hold.IsPressed())
            {
                Vector2 d = _delta.ReadValue<Vector2>() * sensitivity;
                _yaw = Mathf.Clamp(_yaw + d.x, -maxYaw, maxYaw);
                _pitch = Mathf.Clamp(_pitch - d.y, -maxPitch, maxPitch);
            }

            transform.localPosition = Vector3.zero;
            transform.localRotation = Quaternion.Euler(_pitch, _yaw, 0f);
        }
    }
}
