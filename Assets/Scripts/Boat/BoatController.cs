using Ferry.Water;
using Ferry.XR;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Ferry.Boat
{
    /// <summary>
    /// Базовое управление лодкой: вперёд/назад и поворот.
    /// Клавиатура (WASD/стрелки), геймпад (левый стик) и стики контроллеров Quest.
    /// Разгон и торможение плавные, чтобы не вызывать укачивания.
    /// </summary>
    public class BoatController : MonoBehaviour
    {
        [SerializeField] private BoatMotion boat;
        [SerializeField] private MotionRowing motionRowing;

        [Header("Скорость")]
        [SerializeField, Min(0.1f)] private float maxForwardSpeed = 3.0f;
        [SerializeField, Min(0.1f)] private float maxReverseSpeed = 1.0f;
        [SerializeField, Min(0.1f)] private float acceleration = 0.8f;
        [SerializeField, Min(0.1f)] private float drag = 0.85f;

        [Header("Поворот")]
        [SerializeField, Min(1f)] private float maxTurnRate = 30f;
        [Tooltip("Минимальная доля поворота на нулевой скорости, чтобы можно было развернуться на месте.")]
        [SerializeField, Range(0f, 1f)] private float turnAtStandstill = 0.3f;

        private InputAction _move;
        private float _speed;

        /// <summary>Текущая скорость, м/с. Положительная — вперёд.</summary>
        public float Speed => _speed;

        /// <summary>Поворот руля, −1…1 (положительный — вправо).</summary>
        public float TurnInput { get; private set; }

        /// <summary>Удар: оставить долю скорости (0 — остановиться, 1 — ничего не потерять).</summary>
        public void Bump(float speedKept) => _speed *= Mathf.Clamp01(speedKept);

        /// <summary>Мгновенно остановить лодку (посадка, финиш).</summary>
        public void Stop()
        {
            _speed = 0f;
            TurnInput = 0f;
        }

        private void Awake()
        {
            if (boat == null)
            {
                boat = GetComponent<BoatMotion>();
            }

            _move = new InputAction("Move", InputActionType.Value);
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
                motionRowing?.ResetStroke();
                return;
            }
            if (boat == null)
            {
                return;
            }

            float dt = Time.deltaTime;
            Vector2 input = Vector2.ClampMagnitude(_move.ReadValue<Vector2>(), 1f);
            if (motionRowing != null)
                input = motionRowing.Read(input, dt);
            TurnInput = input.x;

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
    }
}
