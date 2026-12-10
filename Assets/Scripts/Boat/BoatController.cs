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
        // [SerializeField] открывает private-поле в Инспекторе Unity, но не даёт другим скриптам менять его напрямую.
        [SerializeField] private BoatMotion boat;
        [SerializeField] private MotionRowing motionRowing;

        // [Header] группирует поля в Инспекторе под заголовком для удобства настройки баланса.
        [Header("Скорость")]
        [SerializeField, Min(0.1f)] private float maxForwardSpeed = 4.8f;
        [SerializeField, Min(0.1f)] private float maxReverseSpeed = 2.4f;
        [SerializeField, Min(0.1f)] private float acceleration = 2.8f;
        [SerializeField, Min(0.1f)] private float drag = 0.42f;

        [Header("Поворот")]
        [SerializeField, Min(1f)] private float maxTurnRate = 26f;
        // [Tooltip] показывает всплывающую подсказку при наведении курсора на поле в Инспекторе.
        [Tooltip("Минимальная доля поворота на нулевой скорости, чтобы можно было развернуться на месте.")]
        [SerializeField, Range(0f, 1f)] private float turnAtStandstill = 0.72f;

        [Header("Электромотор")]
        [SerializeField, Min(5f)] private float motorDurationSeconds = 32f;
        [SerializeField, Range(0.2f, 1f)] private float motorPowerScale = 0.85f;

        private const float StickDeadzone = 0.15f;

        private InputAction _moveLeft;
        private InputAction _moveRight;
#if !FERRY_VR_ONLY
        private InputAction _moveDesktop;
#endif
        private float _speed;
        private float _smoothTurn;
        private float _oarYawVel;
        private Vector3 _pushVelocity;
        private Vector3 _targetPushVelocity;
        private float _pushYawRate;
        private Vector3 _contactNormal;
        private float _contactNormalTimer;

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

        public void AddMotorCharge(float amount)
        {
            MotorBattery = Mathf.Clamp01(MotorBattery + amount);
        }

        // Удар: оставить долю скорости (0 - остановиться, 1 - ничего не потерять).
        public void Bump(float speedKept) => _speed *= Mathf.Clamp01(speedKept);

        // Толчок веслом от скалы, коряги или причала, когда лодка застряла.
        public void ApplyOarPushOff(Vector3 worldPushVel, float yawImpulseDeg)
        {
            Vector3 flat = new Vector3(worldPushVel.x, 0f, worldPushVel.z);
            if (flat.sqrMagnitude < 1e-6f) return;

            _targetPushVelocity = Vector3.ClampMagnitude(_targetPushVelocity + flat, 2.1f);
            _pushYawRate = Mathf.Clamp(_pushYawRate + yawImpulseDeg * 1.6f, -15f, 15f);
            if (boat != null)
            {
                if (Mathf.Abs(_speed) > 0.05f && Vector3.Dot(boat.Heading * Vector3.forward * _speed, flat) < 0f)
                {
                    _speed = Mathf.MoveTowards(_speed, 0f, 1.5f);
                }
            }
        }

        public void OnObstacleContact(Vector3 pushNormalWorld)
        {
            Vector3 n = new Vector3(pushNormalWorld.x, 0f, pushNormalWorld.z);
            if (n.sqrMagnitude < 1e-6f) return;
            n.Normalize();
            _contactNormal = n;
            _contactNormalTimer = 0.12f;

            float intoPush = Vector3.Dot(_pushVelocity, n);
            if (intoPush < 0f) _pushVelocity -= n * intoPush;
            float intoTarget = Vector3.Dot(_targetPushVelocity, n);
            if (intoTarget < 0f) _targetPushVelocity -= n * intoTarget;
        }

        // Мгновенно остановить лодку (посадка, финиш).
        public void Stop()
        {
            _speed = 0f;
            _smoothTurn = 0f;
            _oarYawVel = 0f;
            _pushVelocity = Vector3.zero;
            _targetPushVelocity = Vector3.zero;
            _pushYawRate = 0f;
            _contactNormal = Vector3.zero;
            _contactNormalTimer = 0f;
            TurnInput = 0f;
            MotorActive = false;
            MotorThrottle = 0f;
        }

        // Awake вызывается один раз при создании объекта до Start и даже если компонент выключен.
        // Здесь кэшируем ссылки на соседние компоненты и настраиваем InputAction.
        private void Awake()
        {
            MotorBattery = 1f;
            if (boat == null)
            {
                boat = GetComponent<BoatMotion>();
            }

#if !FERRY_VR_ONLY
            _moveDesktop = new InputAction("MoveDesktop", InputActionType.Value, expectedControlType: "Vector2");
            _moveDesktop.AddCompositeBinding("2DVector")
                .With("Up", "<Keyboard>/w")
                .With("Down", "<Keyboard>/s")
                .With("Left", "<Keyboard>/a")
                .With("Right", "<Keyboard>/d");
            _moveDesktop.AddCompositeBinding("2DVector")
                .With("Up", "<Keyboard>/upArrow")
                .With("Down", "<Keyboard>/downArrow")
                .With("Left", "<Keyboard>/leftArrow")
                .With("Right", "<Keyboard>/rightArrow");
            _moveDesktop.AddBinding("<Gamepad>/leftStick");
#endif
            _moveLeft = new InputAction("MoveLeft", InputActionType.Value, expectedControlType: "Vector2");
            _moveLeft.AddBinding("<XRController>{LeftHand}/primary2DAxis");
            _moveLeft.AddBinding("<OculusTouchController>{LeftHand}/thumbstick");
            _moveLeft.AddBinding("<MetaQuestTouchPlusController>{LeftHand}/thumbstick");

            _moveRight = new InputAction("MoveRight", InputActionType.Value, expectedControlType: "Vector2");
            _moveRight.AddBinding("<XRController>{RightHand}/primary2DAxis");
            _moveRight.AddBinding("<OculusTouchController>{RightHand}/thumbstick");
            _moveRight.AddBinding("<MetaQuestTouchPlusController>{RightHand}/thumbstick");
        }

        private void OnEnable()
        {
            _moveLeft?.Enable();
            _moveRight?.Enable();
#if !FERRY_VR_ONLY
            _moveDesktop?.Enable();
#endif
        }

        private void OnDisable()
        {
            _moveLeft?.Disable();
            _moveRight?.Disable();
#if !FERRY_VR_ONLY
            _moveDesktop?.Disable();
#endif
            motionRowing?.ResetStroke();
        }

        private void OnDestroy()
        {
            _moveLeft?.Dispose();
            _moveRight?.Dispose();
#if !FERRY_VR_ONLY
            _moveDesktop?.Dispose();
#endif
        }

        // Update выполняется каждый кадр: читаем ввод (стики/гребля) и интегрируем скорость, поворот и позицию лодки.
        private void Update()
        {
            // Пока открыто меню или пауза, блокируем управление и сбрасываем текущую тягу.
            if (Ferry.Game.GameMenu.IsBlocking)
            {
                MotorActive = false;
                MotorThrottle = 0f;
                _smoothTurn = 0f;
                _oarYawVel = 0f;
                motionRowing?.ResetStroke();
                return;
            }
            if (boat == null)
            {
                return;
            }

            float dt = Time.deltaTime;
            if (_contactNormalTimer > 0f)
            {
                _contactNormalTimer = Mathf.Max(0f, _contactNormalTimer - dt);
                if (_contactNormalTimer <= 0f) _contactNormal = Vector3.zero;
            }
            Vector2 input = ReadStickInput();

            bool gamepadUsed = Gamepad.current != null && Gamepad.current.leftStick.ReadValue().sqrMagnitude > 0.0225f;
            bool electricInput = !DesktopLook.Active || gamepadUsed;
            if (electricInput && input.sqrMagnitude > 0.001f)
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

            float oarForwardThrust = 0f;
            float oarTurnThrust = 0f;
            bool pivotInPlace = false;
            if (motionRowing != null)
            {
                motionRowing.ReadRowing(dt, out oarForwardThrust, out oarTurnThrust, out pivotInPlace);
            }

            bool stickDriving = Mathf.Abs(input.y) > 0.001f;
            bool oarDriving = Mathf.Abs(oarForwardThrust) > 0.001f;

            if (pivotInPlace && !stickDriving)
            {
                _speed = Mathf.MoveTowards(_speed, 0f, 3.2f * dt);
            }
            else if (oarDriving)
            {
                // Нелинейный импульсный разгон от вёсел: чем ниже текущая скорость, тем сильнее начальный толчок гребка.
                if (oarForwardThrust > 0f)
                {
                    // Clamp01 ограничивает значение строго диапазоном 0..1.
                    float headroom = Mathf.Clamp01(1f - Mathf.Max(0f, _speed) / (maxForwardSpeed * 1.12f));
                    float accel = oarForwardThrust * (4.2f + 6.8f * headroom);
                    _speed = Mathf.Min(maxForwardSpeed, _speed + accel * dt);
                }
                else
                {
                    float revHeadroom = Mathf.Clamp01(1f - Mathf.Max(0f, -_speed) / (maxReverseSpeed * 1.15f));
                    float revAccel = -oarForwardThrust * (3.6f + 5.8f * revHeadroom);
                    _speed = Mathf.Max(-maxReverseSpeed, _speed - revAccel * dt);
                }
            }

            if (stickDriving)
            {
                float targetSpeed = input.y >= 0f ? input.y * maxForwardSpeed : input.y * maxReverseSpeed;
                float rate = Mathf.Abs(targetSpeed) > Mathf.Abs(_speed) ? acceleration : drag;
                _speed = Mathf.MoveTowards(_speed, targetSpeed, rate * dt);
            }
            else if (!oarDriving && !pivotInPlace)
            {
                // Гидродинамическое скольжение: на высокой скорости лодка тормозит быстрее, на малой плавно докатывается.
                float absSpeed = Mathf.Abs(_speed);
                if (absSpeed > 0.0001f)
                {
                    float dragDecel = (0.18f + 0.065f * absSpeed) * absSpeed + 0.06f;
                    _speed = Mathf.MoveTowards(_speed, 0f, dragDecel * dt);
                }
            }

            if (Mathf.Abs(oarTurnThrust) > 0.001f)
            {
                float targetOarYaw = oarTurnThrust * maxTurnRate;
                _oarYawVel = Mathf.MoveTowards(_oarYawVel, targetOarYaw, 240f * dt);
            }
            else
            {
                // Экспоненциальное затухание угловой скорости после завершения гребка (не зависит от FPS).
                _oarYawVel *= Mathf.Exp(-3.6f * dt);
                if (Mathf.Abs(_oarYawVel) < 0.2f) _oarYawVel = 0f;
            }

            _smoothTurn = Mathf.MoveTowards(_smoothTurn, input.x, dt * 6.5f);
            float refSpeed = _speed >= 0f ? maxForwardSpeed : maxReverseSpeed;
            float speedFactor = Mathf.Clamp01(Mathf.Abs(_speed) / refSpeed);
            // Mathf.Lerp линейно интерполирует поворот между разворотом на месте (turnAtStandstill) и полным на ходу (1).
            float turnFactor = Mathf.Lerp(turnAtStandstill, 1f, speedFactor);
            float yawRate = (MotorActive && Mathf.Abs(input.x) > 0.05f)
                ? (_smoothTurn * maxTurnRate * turnFactor)
                : (_smoothTurn * maxTurnRate * turnFactor + _oarYawVel);
            boat.AddYaw((yawRate + _pushYawRate) * dt);
            _pushYawRate = Mathf.MoveTowards(_pushYawRate, 0f, 52f * dt);
            // Mathf.Clamp удерживает итоговый TurnInput в пределах [-1, 1] для HUD и аудио.
            TurnInput = Mathf.Clamp(_smoothTurn + _oarYawVel / Mathf.Max(1f, maxTurnRate), -1f, 1f);

            _targetPushVelocity = Vector3.MoveTowards(_targetPushVelocity, Vector3.zero, 2.8f * dt);
            // Экспоненциальный Lerp сглаживает импульс отталкивания веслом, чтобы камеру в VR не дёргало.
            _pushVelocity = Vector3.Lerp(_pushVelocity, _targetPushVelocity, 1f - Mathf.Exp(-10f * dt));
            if (_targetPushVelocity.sqrMagnitude < 1e-4f && _pushVelocity.sqrMagnitude < 1e-4f)
            {
                _pushVelocity = Vector3.zero;
            }

            Vector3 forward = boat.Heading * Vector3.forward;
            Vector3 moveVel = forward * _speed + _pushVelocity + RiverReach.Flow(transform.position);
            if (_contactNormal.sqrMagnitude > 0.01f)
            {
                float into = Vector3.Dot(moveVel, _contactNormal);
                if (into < 0f)
                {
                    moveVel -= _contactNormal * into;
                }
            }
            transform.position += moveVel * dt;
        }

        private Vector2 ReadStickInput()
        {
            Vector2 left = ApplyRadialDeadzone(_moveLeft != null ? _moveLeft.ReadValue<Vector2>() : Vector2.zero, StickDeadzone);
            Vector2 right = ApplyRadialDeadzone(_moveRight != null ? _moveRight.ReadValue<Vector2>() : Vector2.zero, StickDeadzone);
            Vector2 best = right.sqrMagnitude > left.sqrMagnitude ? right : left;

            if (!DesktopLook.Active && best.sqrMagnitude < 0.0001f)
            {
                best = ReadXrThumbsticks();
            }

#if !FERRY_VR_ONLY
            Vector2 desk = ApplyRadialDeadzone(_moveDesktop != null ? _moveDesktop.ReadValue<Vector2>() : Vector2.zero, StickDeadzone);
            if (desk.sqrMagnitude > best.sqrMagnitude)
            {
                best = desk;
            }
#endif
            return Vector2.ClampMagnitude(best, 1f);
        }

        private static Vector2 ApplyRadialDeadzone(Vector2 v, float deadzone)
        {
            float mag = v.magnitude;
            if (mag <= deadzone) return Vector2.zero;
            float scaled = Mathf.Clamp01((mag - deadzone) / (1f - deadzone));
            return (v / mag) * scaled;
        }

        private static Vector2 ReadXrThumbsticks()
        {
            Vector2 best = Vector2.zero;
            var left = UnityEngine.XR.InputDevices.GetDeviceAtXRNode(XRNode.LeftHand);
            if (left.isValid && left.TryGetFeatureValue(UnityEngine.XR.CommonUsages.primary2DAxis, out Vector2 l))
            {
                best = ApplyRadialDeadzone(l, StickDeadzone);
            }
            var right = UnityEngine.XR.InputDevices.GetDeviceAtXRNode(XRNode.RightHand);
            if (right.isValid && right.TryGetFeatureValue(UnityEngine.XR.CommonUsages.primary2DAxis, out Vector2 r))
            {
                Vector2 rd = ApplyRadialDeadzone(r, StickDeadzone);
                if (rd.sqrMagnitude > best.sqrMagnitude)
                {
                    best = rd;
                }
            }
            return Vector2.ClampMagnitude(best, 1f);
        }
    }
}
