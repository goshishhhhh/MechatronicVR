using Ferry.Water;
using Ferry.XR;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.XR;

namespace Ferry.Boat
{
    // Базовое управление лодкой: вперёд/назад и поворот.
    // Клавиатура (WASD/стрелки), геймпад (левый стик) и стики контроллеров Quest.
    // Разгон и торможение плавные, чтобы не вызывать укачивания.
    public class BoatController : MonoBehaviour
    {
        [SerializeField] private BoatMotion boat;
        [SerializeField] private MotionRowing motionRowing;

        [Header("Скорость")]
        [SerializeField, Min(0.1f)] private float maxForwardSpeed = 3.5f;
        [SerializeField, Min(0.1f)] private float maxReverseSpeed = 1.4f;
        [SerializeField, Min(0.1f)] private float acceleration = 1.35f;
        [SerializeField, Min(0.1f)] private float drag = 0.75f;

        [Header("Поворот")]
        [SerializeField, Min(1f)] private float maxTurnRate = 56f;
        [Tooltip("Минимальная доля поворота на нулевой скорости, чтобы можно было развернуться на месте.")]
        [SerializeField, Range(0f, 1f)] private float turnAtStandstill = 0.85f;

        [Header("Электромотор")]
        [SerializeField, Min(5f)] private float motorDurationSeconds = 32f;
        [SerializeField, Range(0.2f, 1f)] private float motorPowerScale = 0.85f;

        private InputAction _move;
        private float _speed;

        // Текущая скорость, м/с. Положительная - вперёд.
        public float Speed => _speed;

        // Поворот руля, -1..1 (положительный - вправо).
        public float TurnInput { get; private set; }

        // Остаток заряда электромотора (0..1), включается при движении стиком.
        public float MotorBattery { get; private set; } = 1f;
        public bool MotorActive { get; private set; }
        public float MotorThrottle { get; private set; }

        public void RefillMotor()
        {
            MotorBattery = 1f;
            MotorActive = false;
            MotorThrottle = 0f;
        }

        // Удар: оставить долю скорости (0 - остановиться, 1 - ничего не потерять).
        public void Bump(float speedKept) => _speed *= Mathf.Clamp01(speedKept);

        // Мгновенно остановить лодку (посадка, финиш).
        public void Stop()
        {
            _speed = 0f;
            TurnInput = 0f;
            MotorActive = false;
            MotorThrottle = 0f;
        }

        private void Awake()
        {
            MotorBattery = 1f;
            if (boat == null)
            {
                boat = GetComponent<BoatMotion>();
            }

            _move = new InputAction("Move", InputActionType.Value, expectedControlType: "Vector2");
#if !FERRY_VR_ONLY
            _move.AddCompositeBinding("2DVector")
                .With("Up", "<Keyboard>/w")
                .With("Down", "<Keyboard>/s")
                .With("Left", "<Keyboard>/a")
                .With("Right", "<Keyboard>/d");
            _move.AddCompositeBinding("2DVector")
                .With("Up", "<Keyboard>/upArrow")
                .With("Down", "<Keyboard>/downArrow")
                .With("Left", "<Keyboard>/leftArrow")
                .With("Right", "<Keyboard>/rightArrow");
            _move.AddBinding("<Gamepad>/leftStick");
#endif
            _move.AddBinding("<XRController>{LeftHand}/primary2DAxis");
            _move.AddBinding("<XRController>{RightHand}/primary2DAxis");
        }

        private void OnEnable() => _move.Enable();

        private void OnDisable()
        {
            _move.Disable();
            motionRowing?.ResetStroke();
        }

        private void OnDestroy() => _move.Dispose();

        private void Update()
        {
            if (Ferry.Game.GameMenu.IsBlocking)
            {
                MotorActive = false;
                MotorThrottle = 0f;
                motionRowing?.ResetStroke();
                return;
            }
            if (boat == null)
            {
                return;
            }

            float dt = Time.deltaTime;
            Vector2 input = Vector2.ClampMagnitude(_move.ReadValue<Vector2>(), 1f);
            if (!DesktopLook.Active && input.sqrMagnitude < 0.01f)
            {
                input = ReadXrThumbsticks();
            }

            bool gamepadUsed = Gamepad.current != null && Gamepad.current.leftStick.ReadValue().sqrMagnitude > 0.01f;
            bool electricInput = !DesktopLook.Active || gamepadUsed;
            if (electricInput && input.sqrMagnitude > 0.02f)
            {
                if (MotorBattery > 0f)
                {
                    MotorActive = true;
                    MotorThrottle = Mathf.Clamp01(input.magnitude);
                    MotorBattery = Mathf.MoveTowards(MotorBattery, 0f, MotorThrottle * dt / motorDurationSeconds);
                    input = new Vector2(input.x, input.y * motorPowerScale);
                }
                else
                {
                    MotorActive = false;
                    MotorThrottle = 0f;
                    input = Vector2.zero;
                }
            }
            else
            {
                MotorActive = false;
                MotorThrottle = 0f;
            }

            if (motionRowing != null)
                input = motionRowing.Read(input, dt);
            TurnInput = Mathf.Clamp(input.x, -1f, 1f);

            float targetSpeed = input.y >= 0f ? input.y * maxForwardSpeed : input.y * maxReverseSpeed;
            float rate = Mathf.Abs(targetSpeed) > Mathf.Abs(_speed) ? acceleration : drag;
            _speed = Mathf.MoveTowards(_speed, targetSpeed, rate * dt);

            float speedFactor = Mathf.Clamp01(Mathf.Abs(_speed) / maxForwardSpeed);
            float turnFactor = Mathf.Lerp(turnAtStandstill, 1f, speedFactor);
            float direction = _speed < -0.05f ? -1f : 1f;
            boat.AddYaw(input.x * maxTurnRate * turnFactor * direction * dt);

            Vector3 forward = boat.Heading * Vector3.forward;
            transform.position += (forward * _speed + RiverReach.Flow(transform.position)) * dt;
        }

        private static Vector2 ReadXrThumbsticks()
        {
            Vector2 best = Vector2.zero;
            var left = UnityEngine.XR.InputDevices.GetDeviceAtXRNode(XRNode.LeftHand);
            if (left.isValid && left.TryGetFeatureValue(UnityEngine.XR.CommonUsages.primary2DAxis, out Vector2 l))
            {
                best = l;
            }
            var right = UnityEngine.XR.InputDevices.GetDeviceAtXRNode(XRNode.RightHand);
            if (right.isValid && right.TryGetFeatureValue(UnityEngine.XR.CommonUsages.primary2DAxis, out Vector2 r) && r.sqrMagnitude > best.sqrMagnitude)
            {
                best = r;
            }
            return Vector2.ClampMagnitude(best, 1f);
        }
    }
}
