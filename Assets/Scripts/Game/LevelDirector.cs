using System.Linq;
using Ferry.Audio;
using Ferry.Boat;
using Ferry.Water;
using Ferry.XR;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Ferry.Game
{
    // Ход первого уровня: доплыть до причала, швартовка, посадка двух пассажиров,
    // рейс до второго причала, высадка и финиш. Экранный интерфейс: цель, расстояние, компас.
    public class LevelDirector : MonoBehaviour
    {
        // Конечный автомат (State Machine) этапов рейса: от заставки и посадки до промежуточного маяка, высадки и финиша.
        private enum State { Intro, ToPickup, DockPickup, Boarding, ToMid, DockMid, MidExchange, ToDropoff, DockDropoff, Unloading, Finished }

        [Header("Лодка")]
        [SerializeField] private BoatController boat;
        [SerializeField] private BoatCollision collision;

        [Header("Причалы: старт, посадка, промежуточный, высадка")]
        [SerializeField] private DockStop pickupDock;
        [SerializeField] private DockStop midDock;
        [SerializeField] private DockStop dropoffDock;

        [Header("Баланс с грузом")]
        [SerializeField] private BoatBalance balance;

        [Header("Пассажиры (с аниматорами) и места в лодке")]
        [SerializeField] private Transform[] passengers;
        [SerializeField] private Transform midPassenger;
        [SerializeField] private Transform[] seatAnchors;
        [SerializeField] private Transform gangway;
        [SerializeField] private GameObject lantern;

        [Header("Параметры")]
        [SerializeField] private float introTime = 4.5f;
        [SerializeField] private float dockSpeedMax = 1.2f;
        [SerializeField] private float dockTime = 1.6f;
        [SerializeField] private float transferTime = 2.8f;
        [SerializeField, Min(3f)] private float autoReturnDelay = 12f;

        private State _state = State.Intro;
        private float _timer;
        private float _finishCountdown;
        private float _dockProgress;
        private float _elapsed;
        private bool _running;
        private Vector3[] _from;
        private Animator[] _animators;
        private Animator _midAnimator;
        private float[] _stepTimer;
        private bool[] _transferred;
        private bool[] _weightShifted;
        private Vector3 _midOutFrom;
        private Vector3 _midInFrom;
        private bool _midOutDone;
        private bool _midInDone;
        private bool _midOutWeightDone;
        private bool _midInWeightDone;
        private float _midOutStepTimer;
        private float _midInStepTimer;
        private Vector3 _dockFrom;
        private BoatMotion _motion;
        private float _dockYaw;
        private float _loadedDistance;
        private float _incidentTime;
        private float _steadyTime;
        private bool _incidentStarted;
        private bool _incidentActive;
        private bool _matchPlayed;
        private float _toastUntil;
        private bool _steadyRelight;
        private string _remarkText;
        private float _remarkUntil;
        private int _remarkSeed;
        private int _farewellIndex;
        private int _lastHits;
        private bool _seenVillage;
        private bool _seenLighthouse;
        private bool _seenRapids;
        private bool _seenBasin;
        private Renderer _lanternGlass;
        private MaterialPropertyBlock _darkGlass;
        private float _gangwayDeploy;
        private bool _gangwayWantActive;
        private DockStop _gangwayDock;
        private bool _wasBlocking;
        private bool _isReturnLeg;
        private bool _isNewRecord;
        private static readonly int BaseColor = Shader.PropertyToID("_BaseColor");
        private static readonly int EmissionColorId = Shader.PropertyToID("_EmissionColor");
        private bool _prevXrRestart;
        private bool _prevXrReturn;

        private static readonly int WalkingId = Animator.StringToHash("Walking");
        private static readonly int SeatedId = Animator.StringToHash("Seated");

        private GUIStyle _title, _subtitle, _body, _small, _caption, _hudLine;
        private GUIStyle _trackStyle, _fillStyle, _btnStyle;
        private bool _stylesReady;
        private bool _stylesSmooth;
        private Texture2D _pixel, _vignetteTex, _dividerTex, _trackTex, _fillTex;
        private Texture2D _dialTex, _arrowTex, _btnClearTex, _btnHoverTex, _btnActiveTex;
        private float _displayAngle;
        private InputAction _restart;
        private InputAction _returnVoyage;

        private bool HasMidStop => midDock != null && midPassenger != null && passengers != null && passengers.Length >= 2;
        private DockStop Target => _state <= State.Boarding ? pickupDock
            : (_state <= State.MidExchange && HasMidStop ? midDock : dropoffDock);
        private bool Approaching => _state == State.ToPickup || _state == State.ToMid || _state == State.ToDropoff;
        public bool IsFinished => _state == State.Finished;
        public float DockProgress => _dockProgress;
        public BoatBalance Balance => balance;
        public bool IsIncidentActive => _incidentActive;
        public float IncidentProgress => _incidentActive ? Mathf.Clamp01(_steadyTime / 2.2f) : 0f;
        public int LastSpeakerIndex { get; private set; }
        public float LastRemarkTime { get; private set; } = -100f;
        public bool HasBanner => ShowIncident || (balance != null && balance.SpillToast) || HasRemark;
        public bool HasHudAlert => _state == State.Intro || ShowIncident || HasRemark || _dockProgress > 0.01f || !Approaching
            || (boat != null && (boat.MotorActive || boat.MotorBattery <= 0.005f));
        public Vector3 CurrentTargetPosition => Target != null ? Target.BerthPosition : boat.transform.position;
        public bool HasActiveTarget => Approaching;
        public string Objective => _state switch
        {
            State.Intro => "ПОСЛЕДНИЙ РЕЙС",
            State.ToPickup => pickupDock != null ? pickupDock.StopName : "Причал",
            State.ToMid => midDock != null ? midDock.StopName : "Маяк",
            State.ToDropoff => dropoffDock != null ? dropoffDock.StopName : "Пристань",
            State.DockPickup or State.DockMid or State.DockDropoff => "Швартовка",
            State.Boarding => "Посадка",
            State.MidExchange => "Пересадка",
            State.Unloading => "Высадка",
            _ => "Рейс завершён"
        };
        private int VoyageComfort => Mathf.Clamp(100 - (collision != null ? collision.Hits * 15 : 0), 10, 100);
        private string Results
        {
            get
            {
                string rec = _isNewRecord ? "\nНовый рекорд!"
                    : GameSettings.BestTime > 0f ? $"\nРекорд: {FormatTime(GameSettings.BestTime)} · {GameSettings.BestComfort}%"
                    : string.Empty;
                return $"{FormatTime(_elapsed)} · ударов: {collision.Hits} · {VoyageComfort}%\n{Farewell}{rec}";
            }
        }
        private string Farewell => collision.Hits <= 1
            ? (_farewellIndex % 2 == 0 ? "«Хорошо дошли. Бывай, паромщик.»" : "«Ровно довёз, спасибо.»")
            : (_farewellIndex % 2 == 0 ? "«Ну, добрались — и ладно. Бывай.»" : "«Тряхнуло знатно… счастливо, паромщик.»");
        private string IncidentText => _incidentActive
            ? "«Фитиль сдуло. Придержи, я чиркну.»"
            : _steadyRelight ? "«Схватилось. Можно идти.»" : "«Разжёг кое-как. Пошли дальше.»";
        private bool ShowIncident => _incidentActive || Time.time < _toastUntil;
        private bool HasRemark => !string.IsNullOrEmpty(_remarkText) && Time.time < _remarkUntil;
        public string HeadsetStatus
        {
            get
            {
                if (IsFinished) return Results;
                if (_state == State.Intro)
                {
                    return HasMidStop
                        ? $"{pickupDock.StopName} · {midDock.StopName} · {dropoffDock.StopName}"
                        : $"{pickupDock.StopName} · {dropoffDock.StopName}";
                }
                if (!Approaching) return "У причала";
                if (ShowIncident) return IncidentText;
                if (HasRemark) return _remarkText;
                Vector3 offset = Target.BerthPosition - boat.transform.position;
                offset.y = 0f;
                int dist = Mathf.RoundToInt(offset.magnitude);
                if (boat != null && boat.MotorActive) return $"{Target.StopName} · {dist} м · мотор {Mathf.RoundToInt(boat.MotorBattery * 100f)}%";
                if (boat != null && boat.MotorBattery <= 0.005f) return $"{Target.StopName} · {dist} м · мотор пуст";
                return $"{Target.StopName} · {dist} м";
            }
        }
        public string HeadsetHint => IsFinished ? $"A: обратный рейс · Триггер: заново · Меню: {Mathf.Max(1, Mathf.CeilToInt(_finishCountdown))} с"
            : ShowIncident && _incidentActive ? BalanceHint
            : _dockProgress > 0.01f ? $"Швартовка {_dockProgress:P0}"
            : boat != null && boat.MotorActive ? $"Мотор {Mathf.RoundToInt(boat.MotorBattery * 100f)}%"
            : boat != null && boat.MotorBattery <= 0.005f ? "Мотор разряжен"
            : string.Empty;
        private string BalanceHint => "Сбавьте ход, пока зажигается фонарь";

        // Start инициализирует массивы пассажиров, настраивает интерфейс и привязывает кнопки рестарта/обратного рейса.
        private void Start()
        {
            _from = new Vector3[passengers.Length];
            _transferred = new bool[passengers.Length];
            _weightShifted = new bool[passengers.Length];
            _motion = boat.GetComponent<BoatMotion>();
            var glass = boat.transform.Find("Model/Lantern_Glass");
            if (glass != null)
            {
                _lanternGlass = glass.GetComponent<Renderer>();
                _darkGlass = new MaterialPropertyBlock();
                _darkGlass.SetColor(BaseColor, new Color(.06f, .045f, .032f));
                _darkGlass.SetColor(EmissionColorId, Color.black);
            }
            LockBoat();
            _stepTimer = new float[passengers.Length];
            _animators = passengers.Select(p => p != null ? p.GetComponentInChildren<Animator>() : null).ToArray();
            _midAnimator = midPassenger != null ? midPassenger.GetComponentInChildren<Animator>() : null;

            pickupDock?.SetTargeted(false);
            midDock?.SetTargeted(false);
            dropoffDock?.SetTargeted(false);
            BuildTextures();

            // После финиша можно начать заново не только с клавиатуры: в шлеме Enter нет.
            _restart = new InputAction("FerryRestart", InputActionType.Button);
            _restart.AddBinding("<Keyboard>/enter");
            _restart.AddBinding("<Gamepad>/buttonSouth");
            _restart.AddBinding("<XRController>{RightHand}/triggerPressed");
            _restart.AddBinding("<XRController>{LeftHand}/triggerPressed");
            _restart.AddBinding("<OculusTouchController>{RightHand}/triggerPressed");
            _restart.AddBinding("<OculusTouchController>{LeftHand}/triggerPressed");
            _restart.AddBinding("<MetaQuestTouchPlusController>{RightHand}/triggerPressed");
            _restart.AddBinding("<MetaQuestTouchPlusController>{LeftHand}/triggerPressed");
            _restart.Enable();

            _returnVoyage = new InputAction("FerryReturnVoyage", InputActionType.Button);
            _returnVoyage.AddBinding("<Keyboard>/space");
            _returnVoyage.AddBinding("<Gamepad>/buttonWest");
            _returnVoyage.AddBinding("<XRController>{RightHand}/primaryButton");
            _returnVoyage.AddBinding("<OculusTouchController>{RightHand}/primaryButton");
            _returnVoyage.AddBinding("<MetaQuestTouchPlusController>{RightHand}/primaryButton");
            _returnVoyage.Enable();
        }

        private void OnDestroy()
        {
            _stylesReady = false;
            _restart?.Dispose();
            _returnVoyage?.Dispose();
            FerryUiArt.DestroySafely(_pixel);
            FerryUiArt.DestroySafely(_vignetteTex);
            FerryUiArt.DestroySafely(_dividerTex);
            FerryUiArt.DestroySafely(_trackTex);
            FerryUiArt.DestroySafely(_fillTex);
            FerryUiArt.DestroySafely(_dialTex);
            FerryUiArt.DestroySafely(_arrowTex);
            FerryUiArt.DestroySafely(_btnClearTex);
            FerryUiArt.DestroySafely(_btnHoverTex);
            FerryUiArt.DestroySafely(_btnActiveTex);
        }

        private void Update()
        {
            if (Ferry.Game.GameMenu.IsBlocking)
            {
                _wasBlocking = true;
                return;
            }
            bool justUnblocked = _wasBlocking;
            _wasBlocking = false;
            float dt = Time.deltaTime;
            if (_running)
            {
                _elapsed += dt;
            }

            if (Approaching && Target != null && _motion != null)
            {
                Vector3 d = Target.BerthPosition - boat.transform.position;
                d.y = 0f;
                float angle = Vector3.SignedAngle(_motion.Heading * Vector3.forward, d, Vector3.up);
                _displayAngle = Mathf.LerpAngle(_displayAngle, angle, 1f - Mathf.Exp(-10f * dt));
            }

            // switch / case переключает логику кадра в зависимости от текущего этапа рейса (_state).
            switch (_state)
            {
                case State.Intro:
                    _timer += dt;
                    if (_timer >= introTime)
                    {
                        BeginState(State.ToPickup);
                    }

                    break;
                case State.ToPickup:
                    if (UpdateDocking(pickupDock, dt))
                    {
                        BeginState(State.DockPickup);
                    }

                    break;
                case State.DockPickup:
                case State.DockMid:
                case State.DockDropoff:
                    AlignToBerth(dt);
                    break;
                case State.Boarding:
                    if (Transfer(dt, true))
                    {
                        BeginState(HasMidStop ? State.ToMid : State.ToDropoff);
                    }

                    break;
                case State.ToMid:
                    UpdateRemarks();
                    UpdateIncident(dt);
                    if (UpdateDocking(midDock, dt))
                    {
                        BeginState(State.DockMid);
                    }

                    break;
                case State.MidExchange:
                    if (TransferMid(dt))
                    {
                        BeginState(State.ToDropoff);
                    }

                    break;
                case State.ToDropoff:
                    UpdateRemarks();
                    UpdateIncident(dt);
                    if (UpdateDocking(dropoffDock, dt))
                    {
                        BeginState(State.DockDropoff);
                    }

                    break;
                case State.Unloading:
                    if (Transfer(dt, false))
                    {
                        BeginState(State.Finished);
                    }

                    break;
                case State.Finished:
                    _finishCountdown = Mathf.Max(0f, _finishCountdown - dt);
                    bool xrReturnNow = ReadXrBtn(UnityEngine.XR.XRNode.RightHand, UnityEngine.XR.CommonUsages.primaryButton);
                    bool xrRestartNow = ReadXrBtn(UnityEngine.XR.XRNode.RightHand, UnityEngine.XR.CommonUsages.triggerButton)
                        || ReadXrBtn(UnityEngine.XR.XRNode.LeftHand, UnityEngine.XR.CommonUsages.triggerButton);
                    bool returnPressed = _returnVoyage.WasPressedThisFrame() || (xrReturnNow && !_prevXrReturn);
                    bool restartPressed = _restart.WasPressedThisFrame() || (xrRestartNow && !_prevXrRestart);
                    _prevXrReturn = xrReturnNow;
                    _prevXrRestart = xrRestartNow;

                    if (!justUnblocked && returnPressed)
                    {
                        BoatAudio.Instance?.PlayUiConfirm();
                        StartReturnVoyage();
                    }
                    else if (!justUnblocked && restartPressed)
                    {
                        BoatAudio.Instance?.PlayUiConfirm();
                        GameMenu.Reload(true);
                    }
                    else if (_finishCountdown <= 0f)
                    {
                        GameMenu.Reload(false);
                    }

                    break;
            }
        }

        private void BeginState(State next)
        {
            _state = next;
            _timer = 0f;
            _dockProgress = 0f;

            // switch / case при смене состояния: настраивает причалы, блокировку лодки, баланс и реплики пассажиров.
            switch (next)
            {
                case State.ToPickup:
                    boat.enabled = true;
                    boat.RefillMotor();
                    _running = true;
                    collision.ResetHits();
                    pickupDock?.SetTargeted(true);
                    midDock?.SetTargeted(false);
                    dropoffDock?.SetTargeted(false);
                    Ferry.Platform.HapticsBridge.Instance?.PlayVoyageStart();
                    break;
                case State.DockPickup:
                case State.DockMid:
                case State.DockDropoff:
                    LockBoat();
                    SetLantern(true);
                    balance.Active = false;
                    balance.IncidentWeight = 0f;
                    _incidentActive = false;
                    _toastUntil = 0f;
                    _dockFrom = boat.transform.position;
                    _dockYaw = _motion.Heading.eulerAngles.y;
                    Target?.SetTargeted(false);
                    break;
                case State.ToMid:
                    boat.enabled = true;
                    midDock?.SetTargeted(true);
                    dropoffDock?.SetTargeted(false);
                    if (balance != null) balance.ResetBalance();
                    _lastHits = collision.Hits;
                    _matchPlayed = false;
                    _seenVillage = _seenLighthouse = _seenRapids = _seenBasin = false;
                    _remarkSeed++;
                    if (GameSettings.Windy)
                    {
                        ShowRemark(_remarkSeed % 2 == 0
                            ? "«Сыро-то как… и ветер встречный.»"
                            : "«Задувает сегодня. Держи крепче.»", 1, 4.0f);
                    }
                    else
                    {
                        ShowRemark(_remarkSeed % 2 == 0
                            ? $"«Сначала к «{midDock.StopName}», потом дальше.»"
                            : $"«Ночь ясная. Держим курс на «{midDock.StopName}».»", 0, 4.0f);
                    }
                    _gangwayWantActive = false;
                    break;
                case State.MidExchange:
                    BoatAudio.Instance?.PlayDock(boat.transform.position);
                    Ferry.Platform.HapticsBridge.Instance?.PlayDock();
                    _gangwayDock = midDock;
                    _gangwayDeploy = 0f;
                    _gangwayWantActive = true;
                    if (gangway != null) gangway.gameObject.SetActive(true);
                    _midOutFrom = passengers[1].position;
                    _midInFrom = midPassenger.position;
                    passengers[1].SetParent(null, true);
                    _midOutDone = _midInDone = _midOutWeightDone = _midInWeightDone = false;
                    _midOutStepTimer = _midInStepTimer = 0f;
                    break;
                case State.ToDropoff:
                    boat.enabled = true;
                    midDock?.SetTargeted(false);
                    dropoffDock?.SetTargeted(true);
                    if (!HasMidStop)
                    {
                        if (balance != null) balance.ResetBalance();
                        _lastHits = collision.Hits;
                        _matchPlayed = false;
                        _seenVillage = _seenLighthouse = _seenRapids = _seenBasin = false;
                    }
                    else
                    {
                        boat.AddMotorCharge(0.35f);
                    }
                    _remarkSeed++;
                    if (HasMidStop)
                    {
                        ShowRemark(_remarkSeed % 2 == 0
                            ? $"«Дальше идём к «{dropoffDock.StopName}».»"
                            : $"«На борту все. Держи на «{dropoffDock.StopName}».»", 1, 4.0f);
                    }
                    else if (GameSettings.Windy)
                    {
                        ShowRemark(_remarkSeed % 2 == 0
                            ? "«Сыро-то как… и ветер встречный.»"
                            : "«Задувает сегодня. Держи крепче.»", 1, 4.0f);
                    }
                    else
                    {
                        ShowRemark(_remarkSeed % 2 == 0
                            ? $"«Тихо сегодня. Идём к «{dropoffDock.StopName}».»"
                            : $"«Ночь ясная. Держим на «{dropoffDock.StopName}».»", 0, 4.0f);
                    }
                    _gangwayWantActive = false;
                    break;
                case State.Boarding:
                case State.Unloading:
                    BoatAudio.Instance?.PlayDock(boat.transform.position);
                    Ferry.Platform.HapticsBridge.Instance?.PlayDock();
                    _gangwayDock = Target;
                    _gangwayDeploy = 0f;
                    _gangwayWantActive = true;
                    if (gangway != null) gangway.gameObject.SetActive(true);
                    for (int i = 0; i < passengers.Length; i++)
                    {
                        _from[i] = passengers[i].position;
                        passengers[i].SetParent(null, true);
                        _transferred[i] = false;
                        _weightShifted[i] = false;
                        _stepTimer[i] = 0f;
                    }

                    break;
                case State.Finished:
                    _running = false;
                    _finishCountdown = autoReturnDelay;
                    _gangwayWantActive = false;
                    _farewellIndex++;
                    _isNewRecord = GameSettings.RecordVoyage(_elapsed, VoyageComfort);
                    BoatAudio.Instance?.PlayChime();
                    Ferry.Platform.HapticsBridge.Instance?.PlayChime();
                    break;
            }
        }

        // Обратный рейс с текущего причала без перезагрузки сцены.
        public void StartReturnVoyage()
        {
            if (_state != State.Finished) return;
            var prevPickup = pickupDock;
            pickupDock = dropoffDock;
            dropoffDock = prevPickup;

            _isReturnLeg = !_isReturnLeg;
            _isNewRecord = false;
            _elapsed = 0f;
            _running = true;
            _loadedDistance = 0f;
            _incidentStarted = _incidentActive = false;
            _incidentTime = _steadyTime = _toastUntil = 0f;
            _steadyRelight = false;
            _seenVillage = _seenLighthouse = _seenRapids = _seenBasin = false;
            _remarkText = null;
            _remarkUntil = 0f;
            collision.ResetHits();
            balance.ResetBalance();
            boat?.RefillMotor();
            BeginState(State.Boarding);
        }

        private void LockBoat()
        {
            boat.Stop();
            boat.enabled = false;
        }

        private void LateUpdate()
        {
            if (!GameMenu.IsBlocking) UpdateGangway();
        }

        // Лодка в кольце швартовки и почти стоит - набираем прогресс; возвращает true, когда причалили.
        private bool UpdateDocking(DockStop dock, float dt)
        {
            Vector3 d = boat.transform.position - dock.BerthPosition;
            d.y = 0f;
            bool inside = d.magnitude < dock.BerthRadius && dock.IsWaterSide(boat.transform.position)
                && Mathf.Abs(boat.Speed) < dockSpeedMax;
            _dockProgress = Mathf.Clamp01(_dockProgress + (inside ? dt / dockTime : -dt * 1.5f));
            return _dockProgress >= 1f;
        }

        private void AlignToBerth(float dt)
        {
            _timer += dt;
            float t = Mathf.Clamp01(_timer / 2.2f);
            var target = Target;
            Vector3 position = Vector3.Lerp(_dockFrom, target.BerthPosition, Mathf.SmoothStep(0f, 1f, t));
            position.y = boat.transform.position.y;
            boat.transform.position = position;
            // Поворачиваем лодку кормой к торцу пирса (носом в реку) по мере выхода в точку швартовки.
            float yaw = Mathf.LerpAngle(_dockYaw, target.transform.eulerAngles.y,
                Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.10f, 0.95f, t)));
            _motion.AddYaw(Mathf.DeltaAngle(_motion.Heading.eulerAngles.y, yaw));
            if (t >= 1f)
            {
                State next = _state == State.DockPickup ? State.Boarding
                    : _state == State.DockMid ? State.MidExchange
                    : State.Unloading;
                BeginState(next);
            }
        }

        // Пассажиры перебираются на лодку (board) или с лодки на причал. True, когда все дошли.
        private bool Transfer(float dt, bool board)
        {
            _timer += dt;
            bool allDone = true;
            float t1 = board ? 0.42f : 0.18f;
            float t2 = board ? 0.82f : 0.58f;

            for (int i = 0; i < passengers.Length; i++)
            {
                if (_transferred[i]) continue;
                float t = Mathf.Clamp01((_timer - i * 1.3f) / Mathf.Max(1f, transferTime));
                if (t <= 0f)
                {
                    if (!board) passengers[i].position = seatAnchors[i].position;
                    allDone = false;
                    continue;
                }
                Vector3 to = board ? seatAnchors[i].position : dropoffDock.PierSpot(i);
                Vector3 edge = Target.DeckEdge;
                Vector3 entry = boat.transform.TransformPoint(Target.BoatEntryLocal);
                Vector3 first = board ? edge : entry;
                Vector3 second = board ? entry : edge;
                Vector3 from = t < t1 ? (board ? _from[i] : seatAnchors[i].position) : t < t2 ? first : second;
                Vector3 next = t < t1 ? first : t < t2 ? second : to;
                float localT = t < t1 ? t / t1 : t < t2 ? Mathf.InverseLerp(t1, t2, t) : Mathf.InverseLerp(t2, 1f, t);
                Vector3 dir = next - from;
                dir.y = 0f;
                if (dir.sqrMagnitude > 0.01f && t < 1f)
                {
                    passengers[i].rotation = Quaternion.Slerp(passengers[i].rotation, Quaternion.LookRotation(dir), 10f * dt);
                }

                passengers[i].position = Vector3.Lerp(from, next, localT);
                SetPassengerState(i, walking: t < 1f, seated: false);

                // Шаги по настилу и перенос веса при шаге на борт или на причал.
                if (t > 0f && t < 1f)
                {
                    _stepTimer[i] -= dt;
                    if (_stepTimer[i] <= 0f)
                    {
                        _stepTimer[i] = 0.42f;
                        Ferry.Audio.BoatAudio.Instance?.PlayFootstep(passengers[i].position);
                    }
                }

                if (!_weightShifted[i] && (board ? t >= 0.78f : t >= 0.22f))
                {
                    _weightShifted[i] = true;
                    float roll = i == 0 ? (board ? -3.4f : 2.2f) : (board ? 3.2f : -2.0f);
                    _motion?.Kick(board ? 1.6f : -1.0f, roll);
                    Ferry.Audio.BoatAudio.Instance?.PlayBoardCreak(passengers[i].position);
                    Ferry.Platform.HapticsBridge.Instance?.PlayPassengerStep(board, i == 0 ? -1f : 1f);
                }

                if (t < 1f)
                {
                    allDone = false;
                    continue;
                }

                _transferred[i] = true;
                if (board)
                {
                    // Садятся на место: становятся частью лодки и играют «Сидит».
                    passengers[i].SetParent(seatAnchors[i], false);
                    passengers[i].localPosition = Vector3.zero;
                    passengers[i].localRotation = Quaternion.identity;
                    SetPassengerState(i, walking: false, seated: true);
                }
                else
                {
                    // Вышли на причал: разворачиваются к воде и стоят.
                    passengers[i].SetParent(dropoffDock.transform, true);
                    passengers[i].rotation = dropoffDock.transform.rotation;
                    SetPassengerState(i, walking: false, seated: false);
                }
            }

            return allDone;
        }

        // Пересадка на промежуточном причале: второй пассажир сходит, ожидающий на причале садится на его место.
        private bool TransferMid(float dt)
        {
            _timer += dt;
            float dur = Mathf.Max(1f, transferTime);
            Vector3 edge = midDock.DeckEdge;
            Vector3 entry = boat.transform.TransformPoint(midDock.BoatEntryLocal);

            if (!_midOutDone)
            {
                float t = Mathf.Clamp01(_timer / dur);
                const float t1 = 0.18f;
                const float t2 = 0.58f;
                Vector3 to = midDock.PierSpot(0);
                Vector3 from = t < t1 ? seatAnchors[1].position : t < t2 ? entry : edge;
                Vector3 next = t < t1 ? entry : t < t2 ? edge : to;
                float localT = t < t1 ? t / t1 : t < t2 ? Mathf.InverseLerp(t1, t2, t) : Mathf.InverseLerp(t2, 1f, t);

                Vector3 dir = next - from;
                dir.y = 0f;
                if (dir.sqrMagnitude > 0.01f && t < 1f)
                {
                    passengers[1].rotation = Quaternion.Slerp(passengers[1].rotation, Quaternion.LookRotation(dir), 10f * dt);
                }

                passengers[1].position = Vector3.Lerp(from, next, localT);
                SetAnimatorState(_animators[1], walking: t < 1f, seated: false);

                if (t > 0f && t < 1f)
                {
                    _midOutStepTimer -= dt;
                    if (_midOutStepTimer <= 0f)
                    {
                        _midOutStepTimer = 0.42f;
                        BoatAudio.Instance?.PlayFootstep(passengers[1].position);
                    }
                }

                if (!_midOutWeightDone && t >= 0.22f)
                {
                    _midOutWeightDone = true;
                    _motion?.Kick(-1.0f, -2.0f);
                    BoatAudio.Instance?.PlayBoardCreak(passengers[1].position);
                    Ferry.Platform.HapticsBridge.Instance?.PlayPassengerStep(false, 1f);
                }

                if (t >= 1f)
                {
                    _midOutDone = true;
                    passengers[1].SetParent(midDock.transform, true);
                    passengers[1].rotation = midDock.transform.rotation;
                    SetAnimatorState(_animators[1], walking: false, seated: false);
                }
            }

            if (!_midInDone)
            {
                float delay = dur * 0.65f;
                float t = Mathf.Clamp01((_timer - delay) / dur);
                if (t > 0f)
                {
                    const float t1 = 0.42f;
                    const float t2 = 0.82f;
                    Vector3 to = seatAnchors[1].position;
                    Vector3 from = t < t1 ? _midInFrom : t < t2 ? edge : entry;
                    Vector3 next = t < t1 ? edge : t < t2 ? entry : to;
                    float localT = t < t1 ? t / t1 : t < t2 ? Mathf.InverseLerp(t1, t2, t) : Mathf.InverseLerp(t2, 1f, t);

                    Vector3 dir = next - from;
                    dir.y = 0f;
                    if (dir.sqrMagnitude > 0.01f && t < 1f)
                    {
                        midPassenger.rotation = Quaternion.Slerp(midPassenger.rotation, Quaternion.LookRotation(dir), 10f * dt);
                    }

                    midPassenger.position = Vector3.Lerp(from, next, localT);
                    SetAnimatorState(_midAnimator, walking: t < 1f, seated: false);

                    if (t < 1f)
                    {
                        _midInStepTimer -= dt;
                        if (_midInStepTimer <= 0f)
                        {
                            _midInStepTimer = 0.42f;
                            BoatAudio.Instance?.PlayFootstep(midPassenger.position);
                        }
                    }

                    if (!_midInWeightDone && t >= 0.78f)
                    {
                        _midInWeightDone = true;
                        _motion?.Kick(1.5f, 3.2f);
                        BoatAudio.Instance?.PlayBoardCreak(midPassenger.position);
                        Ferry.Platform.HapticsBridge.Instance?.PlayPassengerStep(true, 1f);
                    }

                    if (t >= 1f)
                    {
                        _midInDone = true;
                        midPassenger.SetParent(seatAnchors[1], false);
                        midPassenger.localPosition = Vector3.zero;
                        midPassenger.localRotation = Quaternion.identity;
                        SetAnimatorState(_midAnimator, walking: false, seated: true);
                    }
                }
            }

            if (_midOutDone && _midInDone)
            {
                Transform departed = passengers[1];
                passengers[1] = midPassenger;
                midPassenger = departed;

                Animator depAnim = _animators[1];
                _animators[1] = _midAnimator;
                _midAnimator = depAnim;
                return true;
            }

            return false;
        }

        private void UpdateGangway()
        {
            if (gangway == null || !gangway.gameObject.activeSelf || _gangwayDock == null) return;
            float dt = Mathf.Min(Time.deltaTime, 0.05f);
            float rate = _gangwayWantActive ? 2.4f : 3.2f;
            _gangwayDeploy = Mathf.MoveTowards(_gangwayDeploy, _gangwayWantActive ? 1f : 0f, rate * dt);
            if (!_gangwayWantActive && _gangwayDeploy <= 0.001f)
            {
                gangway.gameObject.SetActive(false);
                return;
            }

            float k = Mathf.SmoothStep(0f, 1f, _gangwayDeploy);
            Vector3 edge = _gangwayDock.DeckEdge;
            Vector3 entry = boat.transform.TransformPoint(_gangwayDock.BoatEntryLocal);
            Vector3 span = entry - edge;
            Vector3 pos = Vector3.Lerp(edge + Vector3.up * 0.28f, (edge + entry) * .5f - Vector3.up * .01f, k);
            Quaternion rot = Quaternion.LookRotation(span) * Quaternion.Euler((1f - k) * -28f, 0f, 0f);
            gangway.SetPositionAndRotation(pos, rot);
            gangway.localScale = new Vector3(.63f, .085f, Mathf.Max(0.05f, (span.magnitude + .18f) * k));
        }

        private void ShowRemark(string text, int speakerSlot = 0, float duration = 3.8f)
        {
            if (_incidentActive) return;
            _remarkText = text;
            _remarkUntil = Time.time + duration;
            Transform pax = passengers != null && speakerSlot >= 0 && speakerSlot < passengers.Length ? passengers[speakerSlot] : null;
            var life = pax != null ? pax.GetComponent<PassengerLife>() : null;
            LastSpeakerIndex = life != null ? life.PassengerIndex : speakerSlot;
            LastRemarkTime = Time.time;
            Vector3 speakerPos = pax != null ? pax.position : boat.transform.position;
            BoatAudio.Instance?.PlayVoiceMurmur(speakerPos, speakerSlot);
        }

        private void UpdateRemarks()
        {
            if (collision.Hits > _lastHits)
            {
                int hits = collision.Hits;
                _lastHits = hits;
                string line = (hits % 3) switch
                {
                    1 => "«Ой, тише!»",
                    2 => "«Дно задели…»",
                    _ => "«Крепче, тут камни!»"
                };
                ShowRemark(line, hits % 2 == 1 ? 1 : 0, 3.2f);
                return;
            }

            float z = boat.transform.position.z;
            if (_isReturnLeg)
            {
                if (_state == State.ToMid)
                {
                    if (!_seenRapids && z <= 452f)
                    {
                        _seenRapids = true;
                        ShowRemark(_remarkSeed % 2 == 0 ? "«Опять пороги гудят…»" : "«Обратно через бурун — держи.»", 1);
                    }
                    else if (!_seenLighthouse && z <= 368f)
                    {
                        _seenLighthouse = true;
                        ShowRemark("«Маяк впереди. Причаливаем.»", 0);
                    }
                }
                else
                {
                    if (!_seenVillage && z <= 282f)
                    {
                        _seenVillage = true;
                        ShowRemark("«Снова затопленная деревня… осторожнее с брёвнами.»", 0);
                    }
                    else if (!_seenBasin && z <= 145f)
                    {
                        _seenBasin = true;
                        ShowRemark($"«Вон огонь у «{dropoffDock.StopName}». Почти пришли.»", 0);
                    }
                }
                return;
            }

            if (_state == State.ToMid || !HasMidStop)
            {
                if (!_seenVillage && z >= 158f)
                {
                    _seenVillage = true;
                    ShowRemark(_remarkSeed % 2 == 0
                        ? "«Затопленная деревня… слева тише, но туманнее.»"
                        : "«Вода пошла живее. Обходи коряги у изб.»", 0);
                }
                else if (HasMidStop && !_seenLighthouse && z >= 302f)
                {
                    _seenLighthouse = true;
                    ShowRemark("«Вон огонёк маяка на скале. Скоро пересадка.»", 1);
                }
            }

            if (_state == State.ToDropoff)
            {
                if (!_seenRapids && z >= 378f)
                {
                    _seenRapids = true;
                    ShowRemark(_remarkSeed % 2 == 0 ? "«Вода шумит… это уже ущелье порогов?»" : "«Ох, закрутило на камнях…»", 1);
                }
                else if (!_seenBasin && z >= 478f)
                {
                    _seenBasin = true;
                    ShowRemark("«Вон огонь на пристани. Почти дома.»", 0);
                }
            }
        }

        private void UpdateIncident(float dt)
        {
            _loadedDistance += Mathf.Abs(boat.Speed) * dt;
            Vector3 lanternPos = lantern != null ? lantern.transform.position : boat.transform.position;
            Vector3 speakerPos = passengers != null && passengers.Length > 0 && passengers[0] != null
                ? passengers[0].position
                : boat.transform.position;

            bool farFromDocks = Vector3.Distance(boat.transform.position, pickupDock.BerthPosition) >= 24f
                && Vector3.Distance(boat.transform.position, dropoffDock.BerthPosition) >= 22f
                && (!HasMidStop || Vector3.Distance(boat.transform.position, midDock.BerthPosition) >= 22f);

            if (!_incidentStarted && _loadedDistance >= 42f && farFromDocks)
            {
                _incidentStarted = _incidentActive = true;
                _matchPlayed = false;
                LastSpeakerIndex = 0;
                LastRemarkTime = Time.time;
                SetLantern(false);
                BoatAudio.Instance?.PlayLanternSnuff(lanternPos);
                BoatAudio.Instance?.PlayVoiceMurmur(speakerPos, 0);
                Ferry.Platform.HapticsBridge.Instance?.PlayLanternOut();
            }
            if (!_incidentActive) return;

            _incidentTime += dt;
            bool slow = Mathf.Abs(boat.Speed) < 1.2f && _incidentTime >= 1.2f;
            _steadyTime = slow ? _steadyTime + dt : 0f;
            if (!_matchPlayed && (_steadyTime >= 0.55f || _incidentTime >= 4.8f))
            {
                _matchPlayed = true;
                BoatAudio.Instance?.PlayMatchStrike(lanternPos);
            }
            if (_steadyTime < 2.0f && _incidentTime < 6.0f) return;

            _steadyRelight = _steadyTime >= 2.0f;
            _incidentActive = false;
            LastSpeakerIndex = 0;
            LastRemarkTime = Time.time;
            if (balance != null) balance.IncidentWeight = 0f;
            _toastUntil = Time.time + 4f;
            SetLantern(true);
            BoatAudio.Instance?.PlayVoiceMurmur(speakerPos, 0);
            Ferry.Platform.HapticsBridge.Instance?.PlayLanternRelit();
        }

        private void SetLantern(bool lit)
        {
            if (lantern != null) lantern.SetActive(lit);
            if (_lanternGlass != null) _lanternGlass.SetPropertyBlock(lit ? null : _darkGlass);
        }

        private void SetPassengerState(int index, bool walking, bool seated)
        {
            if (_animators == null || index < 0 || index >= _animators.Length) return;
            SetAnimatorState(_animators[index], walking, seated);
        }

        private static void SetAnimatorState(Animator a, bool walking, bool seated)
        {
            if (a == null) return;
            a.SetBool(WalkingId, walking);
            a.SetBool(SeatedId, seated);
        }

        // ---------------------------------------------------------------- интерфейс

        private void BuildTextures()
        {
            _pixel = FerryUiArt.MakeSolid(Color.white);
            _vignetteTex = FerryUiArt.MakeVignette(64,
                new Color(0.015f, 0.032f, 0.055f, 0.42f),
                new Color(0.006f, 0.014f, 0.028f, 0.86f));
            _dividerTex = FerryUiArt.MakeDivider(64, 1, new Color(0.75f, 0.58f, 0.32f, 0.45f), FerryUiArt.GoldTitle);
            _trackTex = FerryUiArt.MakeSolid(new Color(0.18f, 0.24f, 0.32f, 0.72f));
            _fillTex = FerryUiArt.MakeSolid(FerryUiArt.GoldTitle);
            _dialTex = FerryUiArt.MakeCompassDial(24);
            _arrowTex = FerryUiArt.MakeCompassArrow(18);
            _btnClearTex = FerryUiArt.MakeSolid(Color.clear);
            _btnHoverTex = FerryUiArt.MakeSolid(new Color(0.12f, 0.19f, 0.25f, 0.42f));
            _btnActiveTex = FerryUiArt.MakeSolid(new Color(0.75f, 0.58f, 0.32f, 0.32f));
        }

        private void EnsureStyles()
        {
            bool smooth = GameSettings.Pixelation == 0;
            if (_stylesReady && _stylesSmooth == smooth && _title != null && _title.font != null && _dividerTex != null && _pixel != null) return;
            _stylesSmooth = smooth;
            if (_pixel == null) BuildTextures();
            FerryUiArt.DestroySafely(_dividerTex);
            _dividerTex = smooth
                ? FerryUiArt.MakeSmoothDivider(256, 4, new Color(0.75f, 0.58f, 0.32f, 0.45f), FerryUiArt.GoldTitle)
                : FerryUiArt.MakeDivider(64, 1, new Color(0.75f, 0.58f, 0.32f, 0.45f), FerryUiArt.GoldTitle);

            Font uiFont = FerryUiArt.GetUiFont();
            _title = new GUIStyle(GUI.skin.label) { font = uiFont, fontSize = 20, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter };
            _subtitle = new GUIStyle(GUI.skin.label) { font = uiFont, fontSize = 10, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter };
            _body = new GUIStyle(GUI.skin.label) { font = uiFont, fontSize = 11, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter, wordWrap = true };
            _hudLine = new GUIStyle(GUI.skin.label) { font = uiFont, fontSize = 11, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleLeft, wordWrap = false, clipping = TextClipping.Overflow };
            _small = new GUIStyle(GUI.skin.label) { font = uiFont, fontSize = 9, alignment = TextAnchor.MiddleCenter, wordWrap = true };
            _caption = new GUIStyle(GUI.skin.label) { font = uiFont, fontSize = 8, alignment = TextAnchor.MiddleCenter, wordWrap = true };

            _title.normal.textColor = Color.white;
            _subtitle.normal.textColor = Color.white;
            _body.normal.textColor = Color.white;
            _hudLine.normal.textColor = Color.white;
            _small.normal.textColor = Color.white;
            _caption.normal.textColor = Color.white;

            _trackStyle = new GUIStyle();
            _trackStyle.normal.background = _trackTex;
            _fillStyle = new GUIStyle();
            _fillStyle.normal.background = _fillTex;

            _btnStyle = new GUIStyle(GUI.skin.button)
            {
                font = uiFont,
                fontSize = 10,
                fontStyle = FontStyle.Bold,
                alignment = TextAnchor.MiddleCenter,
                border = new RectOffset(0, 0, 0, 0),
                padding = new RectOffset(6, 6, 4, 4)
            };
            _btnStyle.normal.background = _btnClearTex;
            _btnStyle.normal.textColor = FerryUiArt.CreamText;
            _btnStyle.hover.background = _btnHoverTex;
            _btnStyle.hover.textColor = FerryUiArt.GoldTitle;
            _btnStyle.focused.background = _btnHoverTex;
            _btnStyle.focused.textColor = FerryUiArt.GoldTitle;
            _btnStyle.active.background = _btnActiveTex;
            _btnStyle.active.textColor = FerryUiArt.GoldTitle;
            _stylesReady = true;
        }

        private void DrawProgressBar(Rect rect, float progress, Color tint)
        {
            if (Event.current.type != EventType.Repaint) return;
            _trackStyle?.Draw(rect, false, false, false, false);
            float p = Mathf.Clamp01(progress);
            if (p <= 0.005f) return;
            var old = GUI.color;
            GUI.color = new Color(tint.r, tint.g, tint.b, tint.a * old.a);
            _fillStyle?.Draw(new Rect(rect.x, rect.y, Mathf.Max(4f, rect.width * p), rect.height), false, false, false, false);
            GUI.color = old;
        }

        private void OnGUI()
        {
            if (GameMenu.IsBlocking || !DesktopLook.Active) return;
            EnsureStyles();
            if (_pixel == null) return;

            float s = Mathf.Clamp(Mathf.Min(Screen.height / 540f, Screen.width / 960f), 0.40f, 3.0f);
            GUI.matrix = Matrix4x4.Scale(new Vector3(s, s, 1f));
            float w = Screen.width / s;
            float h = Screen.height / s;

            // switch / case переключает логику кадра в зависимости от текущего этапа рейса (_state).
            switch (_state)
            {
                case State.Intro:
                    DrawIntro(w, h);
                    break;
                case State.Finished:
                    DrawFinish(w, h);
                    break;
                default:
                    DrawObjective(w, h);
                    break;
            }

            GUI.matrix = Matrix4x4.identity;
            GUI.color = Color.white;
        }

        private void DrawIntro(float w, float h)
        {
            float fadeIn = Mathf.Clamp01(_timer / 0.75f);
            float fadeOut = Mathf.Clamp01((introTime - _timer) / 1.0f);
            float fade = fadeIn * fadeOut;

            GUI.color = new Color(1f, 1f, 1f, fade);
            if (_vignetteTex != null) GUI.DrawTexture(new Rect(0, 0, w, h), _vignetteTex);

            FerryUiArt.DrawShadowedLabel(new Rect(0f, h * 0.5f - 46f, w, 36f), "ПАРОМЩИК", _title, FerryUiArt.GoldTitle);
            if (_dividerTex != null) GUI.DrawTexture(new Rect(w * 0.5f - 85f, h * 0.5f - 6f, 170f, 1f), _dividerTex);
            FerryUiArt.DrawShadowedLabel(new Rect(0f, h * 0.5f + 4f, w, 20f),
                $"{pickupDock.StopName}  ·  {dropoffDock.StopName}", _subtitle, FerryUiArt.CreamText);
            GUI.color = Color.white;
        }

        private void DrawObjective(float w, float h)
        {
            if (Approaching)
            {
                Vector3 d = Target.BerthPosition - boat.transform.position;
                d.y = 0f;
                int motorPct = boat != null ? Mathf.RoundToInt(boat.MotorBattery * 100f) : 100;
                string motorInfo = boat != null && (boat.MotorActive || boat.MotorBattery < 0.995f)
                    ? $"  ·  мотор {motorPct}%"
                    : string.Empty;
                string line = $"{Target.StopName} · {Mathf.RoundToInt(d.magnitude)} м{motorInfo}";
                Vector2 sz = _hudLine.CalcSize(new GUIContent(line));
                float textW = Mathf.Ceil(sz.x) + 4f;
                float textH = Mathf.Max(26f, Mathf.Ceil(sz.y) + 4f);
                const float dialSize = 24f;
                const float gap = 8f;
                float startX = w * 0.5f - (dialSize + gap + textW) * 0.5f;

                var center = new Vector2(startX + dialSize * 0.5f, 22f);
                if (_dialTex != null) GUI.DrawTexture(new Rect(center.x - 12f, center.y - 12f, dialSize, dialSize), _dialTex);
                var saved = GUI.matrix;
                GUI.matrix = saved
                    * Matrix4x4.TRS(center, Quaternion.Euler(0f, 0f, _displayAngle), Vector3.one)
                    * Matrix4x4.Translate(-center);
                if (_arrowTex != null) GUI.DrawTexture(new Rect(center.x - 9f, center.y - 9f, 18f, 18f), _arrowTex);
                GUI.matrix = saved;

                FerryUiArt.DrawShadowedLabel(new Rect(startX + dialSize + gap, 22f - textH * 0.5f, textW, textH), line, _hudLine, FerryUiArt.GoldTitle);

                if (_dockProgress > 0.01f)
                {
                    DrawProgressBar(new Rect(w * 0.5f - 90f, 40f, 180f, 4f), _dockProgress, FerryUiArt.GoldTitle);
                    FerryUiArt.DrawShadowedLabel(new Rect(0f, 46f, w, 14f), $"Швартовка {_dockProgress:P0}", _caption, FerryUiArt.CreamText);
                }
            }
            else
            {
                FerryUiArt.DrawShadowedLabel(new Rect(0f, 12f, w, 22f), Objective, _body, FerryUiArt.GoldTitle);
            }

            if (ShowIncident)
            {
                float textY = h - (_incidentActive ? 62f : 38f);
                FerryUiArt.DrawShadowedLabel(new Rect(w * 0.5f - 310f, textY, 620f, 20f), IncidentText, _small, FerryUiArt.GoldTitle);
                if (_incidentActive)
                {
                    FerryUiArt.DrawShadowedLabel(new Rect(w * 0.5f - 310f, h - 42f, 620f, 18f), BalanceHint, _body, FerryUiArt.CreamText);
                    DrawProgressBar(new Rect(w * 0.5f - 90f, h - 20f, 180f, 4f), IncidentProgress, FerryUiArt.GoldTitle);
                }
            }
            else if (HasRemark)
            {
                float remAlpha = Mathf.Clamp01((_remarkUntil - Time.time) * 1.4f);
                GUI.color = new Color(1f, 1f, 1f, remAlpha);
                FerryUiArt.DrawShadowedLabel(new Rect(w * 0.5f - 310f, h - 38f, 620f, 22f), _remarkText, _small, FerryUiArt.CreamText);
                GUI.color = Color.white;
            }
        }

        private void DrawFinish(float w, float h)
        {
            if (_vignetteTex != null) GUI.DrawTexture(new Rect(0, 0, w, h), _vignetteTex);

            string title = _isReturnLeg ? "ОБРАТНЫЙ РЕЙС ЗАВЕРШЁН" : "РЕЙС ЗАВЕРШЁН";
            FerryUiArt.DrawShadowedLabel(new Rect(0f, h * 0.5f - 84f, w, 34f), title, _title, FerryUiArt.GoldTitle);
            if (_dividerTex != null) GUI.DrawTexture(new Rect(w * 0.5f - 95f, h * 0.5f - 44f, 190f, 1f), _dividerTex);

            string stats = $"Время {FormatTime(_elapsed)}  ·  удары: {collision.Hits}  ·  аккуратность {VoyageComfort}%";
            FerryUiArt.DrawShadowedLabel(new Rect(0f, h * 0.5f - 32f, w, 22f), stats, _subtitle, FerryUiArt.GoldTitle);
            FerryUiArt.DrawShadowedLabel(new Rect(0f, h * 0.5f - 4f, w, 20f), Farewell, _small, FerryUiArt.CreamText);

            if (_isNewRecord)
            {
                FerryUiArt.DrawShadowedLabel(new Rect(0f, h * 0.5f + 18f, w, 16f), "Новый рекорд переправы", _caption, FerryUiArt.GoldTitle);
            }
            else if (GameSettings.BestTime > 0f)
            {
                FerryUiArt.DrawShadowedLabel(new Rect(0f, h * 0.5f + 18f, w, 16f),
                    $"Рекорд: {FormatTime(GameSettings.BestTime)}  ·  {GameSettings.BestComfort}%",
                    _caption, FerryUiArt.MutedText);
            }

            int sec = Mathf.Max(1, Mathf.CeilToInt(_finishCountdown));
            if (GUI.Button(new Rect(w * 0.5f - 246f, h * 0.5f + 48f, 156f, 26f), "Обратный рейс", _btnStyle))
            {
                BoatAudio.Instance?.PlayUiConfirm();
                StartReturnVoyage();
            }
            if (GUI.Button(new Rect(w * 0.5f - 78f, h * 0.5f + 48f, 156f, 26f), "Заново", _btnStyle))
            {
                BoatAudio.Instance?.PlayUiConfirm();
                GameMenu.Reload(true);
            }
            if (GUI.Button(new Rect(w * 0.5f + 90f, h * 0.5f + 48f, 156f, 26f), $"Меню ({sec} с)", _btnStyle))
            {
                BoatAudio.Instance?.PlayUiConfirm();
                GameMenu.Reload(false);
            }
        }

        private static bool ReadXrBtn(UnityEngine.XR.XRNode node, UnityEngine.XR.InputFeatureUsage<bool> usage)
        {
            var dev = UnityEngine.XR.InputDevices.GetDeviceAtXRNode(node);
            return dev.isValid && dev.TryGetFeatureValue(usage, out bool val) && val;
        }

        private static string FormatTime(float seconds)
        {
            int total = Mathf.FloorToInt(seconds);
            return $"{total / 60}:{total % 60:00}";
        }
    }
}
