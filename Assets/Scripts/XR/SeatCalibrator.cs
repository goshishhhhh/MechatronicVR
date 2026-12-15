using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.XR;

namespace Ferry.XR
{
    // Ставит голову игрока на сиденье лодки независимо от того, как шлем отсчитывает высоту.
    // Работает при старте и по кнопке сброса (R, B на правом контроллере, Back/View на геймпаде).
    public class SeatCalibrator : MonoBehaviour
    {
        [SerializeField] private Transform cameraOffset;
        [SerializeField] private Transform head;
        [Tooltip("Высота глаз над началом XR-риги (лодка, локально).")]
        [SerializeField] private float eyeHeight = 0.95f;
        [Tooltip("Сколько ждать после старта, пока шлем начнёт отдавать позу.")]
        [SerializeField, Min(0f)] private float startDelay = 1.0f;

        public static int RecenterCount { get; private set; }

        private InputAction _recenter;
        private Ferry.Boat.BoatMotion _boat;
        private Vector3 _baseLocalPos;
        private float _stabilizedY;
        private bool _hasStabilizedY;
        private float _timer;
        private bool _done;
        private bool _trackedOnce;
        private bool _prevXrRecenter;
        private bool _subscribedTracking;
        private bool _pendingRecenter;
        private readonly List<XRInputSubsystem> _xrSubsystems = new List<XRInputSubsystem>();

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics() => RecenterCount = 0;

        // Awake запоминает базовую точку сиденья и настраивает кнопку сброса вида (R / кнопка B / Select).
        private void Awake()
        {
            _boat = GetComponentInParent<Ferry.Boat.BoatMotion>();
            _baseLocalPos = transform.localPosition;

            _recenter = new InputAction("Recenter", InputActionType.Button);
            _recenter.AddBinding("<Keyboard>/r");
            _recenter.AddBinding("<XRController>{RightHand}/secondaryButton");
            _recenter.AddBinding("<OculusTouchController>{RightHand}/secondaryButton");
            _recenter.AddBinding("<MetaQuestTouchPlusController>{RightHand}/secondaryButton");
            _recenter.AddBinding("<Gamepad>/select");
        }

        private void OnEnable()
        {
            _recenter.Enable();
            SubscribeTrackingOrigin();
        }

        private void OnDisable()
        {
            _recenter.Disable();
            UnsubscribeTrackingOrigin();
        }

        private void OnDestroy()
        {
            UnsubscribeTrackingOrigin();
            _recenter.Dispose();
        }

        private void SubscribeTrackingOrigin()
        {
            if (_subscribedTracking || DesktopLook.Active) return;
            _xrSubsystems.Clear();
            SubsystemManager.GetSubsystems(_xrSubsystems);
            for (int i = 0; i < _xrSubsystems.Count; i++)
            {
                if (_xrSubsystems[i] != null)
                {
                    _xrSubsystems[i].trackingOriginUpdated += OnTrackingOriginUpdated;
                    _subscribedTracking = true;
                }
            }
        }

        private void UnsubscribeTrackingOrigin()
        {
            if (!_subscribedTracking) return;
            for (int i = 0; i < _xrSubsystems.Count; i++)
            {
                if (_xrSubsystems[i] != null)
                {
                    _xrSubsystems[i].trackingOriginUpdated -= OnTrackingOriginUpdated;
                }
            }
            _xrSubsystems.Clear();
            _subscribedTracking = false;
        }

        private void OnTrackingOriginUpdated(XRInputSubsystem subsystem)
        {
            _pendingRecenter = true;
        }

        private void Start()
        {
            Apply();
        }

        private void LateUpdate()
        {
            if (!_done)
            {
                _timer += Time.unscaledDeltaTime;
                if (_timer >= startDelay)
                {
                    Apply();
                    _done = true;
                }
            }

            if (!_subscribedTracking && !DesktopLook.Active)
            {
                SubscribeTrackingOrigin();
            }

            if (_pendingRecenter)
            {
                _pendingRecenter = false;
                Apply();
            }

            if (!_trackedOnce && !DesktopLook.Active && head != null &&
                (head.localPosition.sqrMagnitude > 0.0004f || Quaternion.Angle(Quaternion.identity, head.localRotation) > 0.5f))
            {
                _trackedOnce = true;
                Apply();
            }

            var dev = UnityEngine.XR.InputDevices.GetDeviceAtXRNode(UnityEngine.XR.XRNode.RightHand);
            bool xrB = dev.isValid && dev.TryGetFeatureValue(UnityEngine.XR.CommonUsages.secondaryButton, out bool bVal) && bVal;
            bool recenterPressed = _recenter.WasPressedThisFrame() || (xrB && !_prevXrRecenter);
            _prevXrRecenter = xrB;

            if (recenterPressed)
            {
                Apply();
            }

            StabilizeVrHorizon(false);
        }

        // Стабилизируем горизонт камеры в VR по высоте (Clamp +-8 см + плавный Lerp), чтобы качка на волнах не укачивала.
        private void StabilizeVrHorizon(bool snap)
        {
            if (DesktopLook.Active || _boat == null)
            {
                return;
            }

            Quaternion heading = _boat.Heading;
            Vector3 seatWorld = _boat.transform.position + heading * _baseLocalPos;
            if (snap || !_hasStabilizedY || (seatWorld - transform.position).sqrMagnitude > 4f)
            {
                _stabilizedY = Mathf.Clamp(seatWorld.y, -0.08f, 0.08f);
                _hasStabilizedY = true;
            }
            else
            {
                float dt = Mathf.Min(Time.unscaledDeltaTime, 0.05f);
                float targetY = Mathf.Lerp(_stabilizedY, seatWorld.y, 1f - Mathf.Exp(-1.2f * dt));
                _stabilizedY = Mathf.Clamp(targetY, -0.08f, 0.08f);
            }

            transform.SetPositionAndRotation(new Vector3(seatWorld.x, _stabilizedY, seatWorld.z), heading);
        }

        // Выравнивает голову игрока над сиденьем: компенсирует смещение и поворот шлема через Camera Offset.
        public void Apply()
        {
            StabilizeVrHorizon(true);
            if (cameraOffset == null || head == null)
            {
                return;
            }

            RecenterCount++;

            // Поза головы относительно Camera Offset (так её отдаёт шлем).
            // Без шлема голова неподвижна, поза от мыши в калибровку не входит.
            bool headset = !DesktopLook.Active;
            Vector3 headLocal = headset ? head.localPosition : Vector3.zero;
            float yaw = headset ? head.localEulerAngles.y : 0f;

            Quaternion rotation = Quaternion.Euler(0f, -yaw, 0f);
            Vector3 target = new Vector3(0f, eyeHeight, 0f);

            cameraOffset.localRotation = rotation;
            cameraOffset.localPosition = target - rotation * headLocal;
        }
    }
}
