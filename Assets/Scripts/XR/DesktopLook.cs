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

#if !FERRY_VR_ONLY
        private InputAction _delta;
        private InputAction _hold;
        private float _yaw;
        private float _pitch;
#endif
        private Camera _cam;

        public static bool Active { get; private set; }

        private void Awake()
        {
            _cam = GetComponent<Camera>();
#if FERRY_VR_ONLY
            ApplyMode(false);
            enabled = false;
            return;
#else
            bool xrActive = XRSettings.isDeviceActive || InputSystem.GetDevice<XRHMD>() != null;
            ApplyMode(!xrActive);

            _delta = new InputAction("LookDelta", InputActionType.Value, "<Mouse>/delta");
            _hold = new InputAction("LookHold", InputActionType.Button, "<Mouse>/rightButton");
#endif
        }

        private void ApplyMode(bool desktop)
        {
            Active = desktop;
            if (poseDriver != null)
            {
                poseDriver.enabled = !desktop;
            }
#if !FERRY_VR_ONLY
            if (desktop)
            {
                _pitch = startPitch;
                if (_cam != null) _cam.fieldOfView = desktopFov;
            }
#endif
        }

        private void OnEnable()
        {
#if !FERRY_VR_ONLY
            _delta?.Enable();
            _hold?.Enable();
#endif
        }

        private void OnDisable()
        {
#if !FERRY_VR_ONLY
            _delta?.Disable();
            _hold?.Disable();
#endif
        }

        private void OnDestroy()
        {
#if !FERRY_VR_ONLY
            _delta?.Dispose();
            _hold?.Dispose();
#endif
            Active = false;
        }

        private void Update()
        {
#if FERRY_VR_ONLY
            return;
#else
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
#endif
        }
    }
}
