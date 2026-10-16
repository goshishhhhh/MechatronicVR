using UnityEngine;
using UnityEngine.InputSystem;

namespace Ferry.XR
{
    /// <summary>
    /// Ставит голову игрока на сиденье лодки независимо от того, как шлем отсчитывает высоту.
    /// Работает при старте и по кнопке сброса (R, B на правом контроллере, Back/View на геймпаде).
    /// </summary>
    public class SeatCalibrator : MonoBehaviour
    {
        [SerializeField] private Transform cameraOffset;
        [SerializeField] private Transform head;
        [Tooltip("Высота глаз над началом XR-риги (лодка, локально).")]
        [SerializeField] private float eyeHeight = 0.95f;
        [Tooltip("Сколько ждать после старта, пока шлем начнёт отдавать позу.")]
        [SerializeField, Min(0f)] private float startDelay = 1.0f;

        private InputAction _recenter;
        private float _timer;
        private bool _done;

        private void Awake()
        {
            _recenter = new InputAction("Recenter", InputActionType.Button);
            _recenter.AddBinding("<Keyboard>/r");
            _recenter.AddBinding("<XRController>{RightHand}/secondaryButton");
            _recenter.AddBinding("<Gamepad>/select");
        }

        private void OnEnable() => _recenter.Enable();

        private void OnDisable() => _recenter.Disable();

        private void OnDestroy() => _recenter.Dispose();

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

            if (_recenter.WasPressedThisFrame())
            {
                Apply();
            }
        }

        public void Apply()
        {
            if (cameraOffset == null || head == null)
            {
                return;
            }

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
