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
        private enum State { Intro, ToPickup, DockPickup, Boarding, ToDropoff, DockDropoff, Unloading, Finished }

        [Header("Лодка")]
        [SerializeField] private BoatController boat;
        [SerializeField] private BoatCollision collision;

        [Header("Причалы: старт, посадка, высадка")]
        [SerializeField] private DockStop pickupDock;
        [SerializeField] private DockStop dropoffDock;

        [Header("Баланс с грузом")]
        [SerializeField] private BoatBalance balance;

        [Header("Пассажиры (с аниматорами) и места в лодке")]
        [SerializeField] private Transform[] passengers;
        [SerializeField] private Transform[] seatAnchors;
        [SerializeField] private Transform gangway;
        [SerializeField] private GameObject lantern;

        [Header("Параметры")]
        [SerializeField] private float introTime = 4.5f;
        [SerializeField] private float dockSpeedMax = 1.2f;
        [SerializeField] private float dockTime = 1.6f;
        [SerializeField] private float transferTime = 2.8f;

        private State _state = State.Intro;
        private float _timer;
        private float _dockProgress;
        private float _elapsed;
        private bool _running;
        private Vector3[] _from;
        private Animator[] _animators;
        private float[] _stepTimer;
        private bool[] _transferred;
        private Vector3 _dockFrom;
        private BoatMotion _motion;
        private float _dockYaw;
        private float _loadedDistance;
        private float _incidentTime;
        private float _steadyTime;
        private bool _incidentStarted;
        private bool _incidentActive;
        private float _toastUntil;
        private bool _steadyRelight;
        private string _remarkText;
        private float _remarkUntil;
        private int _lastHits;
        private bool _seenCurrent;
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

        private static readonly int WalkingId = Animator.StringToHash("Walking");
        private static readonly int SeatedId = Animator.StringToHash("Seated");

        private GUIStyle _title, _subtitle, _body, _small, _caption, _statValue;
        private GUIStyle _cardStyle, _warnCardStyle, _trackStyle, _fillStyle, _btnStyle;
        private Texture2D _pixel, _cardTex, _warnCardTex, _vignetteTex, _dividerTex, _trackTex, _fillTex;
        private Texture2D _dialTex, _arrowTex, _pipTex, _btnNormalTex, _btnHoverTex, _btnActiveTex;
        private float _displayAngle;
        private InputAction _restart;
        private InputAction _returnVoyage;

        private DockStop Target => _state <= State.Boarding ? pickupDock : dropoffDock;
        private bool Approaching => _state == State.ToPickup || _state == State.ToDropoff;
        public bool IsFinished => _state == State.Finished;
        public float DockProgress => _dockProgress;
        public BoatBalance Balance => balance;
        public bool IsIncidentActive => _incidentActive;
        public float IncidentProgress => _incidentActive ? Mathf.Clamp01(_steadyTime / 2.2f) : 0f;
        public bool HasBanner => ShowIncident || (balance != null && balance.SpillToast) || HasRemark;
        public Vector3 CurrentTargetPosition => Target != null ? Target.BerthPosition : boat.transform.position;
        public bool HasActiveTarget => Approaching;
        public string Objective => _state switch
        {
            State.Intro => "Последний рейс",
            State.ToPickup => $"Плывите к причалу «{pickupDock.StopName}»",
            State.ToDropoff => $"Курс на «{dropoffDock.StopName}»",
            State.DockPickup or State.DockDropoff => "Швартуемся…",
            State.Boarding => "Пассажиры садятся",
            State.Unloading => "Пассажиры выходят",
            _ => "Рейс завершён"
        };
        private int VoyageComfort => Mathf.Clamp(100 - (collision != null ? collision.Hits * 15 : 0), 10, 100);
        private string Results
        {
            get
            {
                string rec = _isNewRecord ? "\nНовый рекорд переправы!"
                    : GameSettings.BestTime > 0f ? $"\nРекорд: {FormatTime(GameSettings.BestTime)} · точность {GameSettings.BestComfort}%"
                    : string.Empty;
                return $"Время: {FormatTime(_elapsed)}  ·  ударов: {collision.Hits}\n" +
                    $"Аккуратность: {VoyageComfort}%\n{Farewell}{rec}";
            }
        }
        private string Farewell => collision.Hits <= 1
            ? "«Вот это переправа. Спасибо, паромщик!»"
            : "«Спасибо, что довёз. На берегу передохнём»";
        private string IncidentText => _incidentActive
            ? "«Фонарь погас! Придержи ход, я его зажгу»"
            : _steadyRelight ? "«Горит! Спасибо, поплыли дальше»" : "«Зажёг! Теперь видно берег»";
        private bool ShowIncident => _incidentActive || Time.time < _toastUntil;
        private bool HasRemark => !string.IsNullOrEmpty(_remarkText) && Time.time < _remarkUntil;
        public string HeadsetStatus
        {
            get
            {
                if (IsFinished) return Results;
                if (_state == State.Intro) return "Заберите двух пассажиров у Мельницы";
                if (!Approaching) return "Лодка у причала";
                Vector3 offset = Target.BerthPosition - boat.transform.position;
                offset.y = 0f;
                float angle = Vector3.SignedAngle(_motion.Heading * Vector3.forward, offset, Vector3.up);
                string direction = Mathf.Abs(angle) < 12f ? "прямо" : angle < 0f ? "левее" : "правее";
                int motorPct = boat != null ? Mathf.RoundToInt(boat.MotorBattery * 100f) : 100;
                string route = $"{Mathf.RoundToInt(offset.magnitude)} м · {direction} · {RiverReach.Name(boat.transform.position.z)} · Мотор {motorPct}%";
                if (ShowIncident) return IncidentText + "\n" + route;
                if (HasRemark) return _remarkText + "\n" + route;
                return route;
            }
        }
        public string HeadsetHint => IsFinished ? "A: обратный рейс · Триггер: заново"
            : ShowIncident && _incidentActive ? BalanceHint
            : _dockProgress > 0f ? $"Швартовка: {_dockProgress:P0}"
            : boat != null && boat.MotorActive ? $"Электромотор: {Mathf.RoundToInt(boat.MotorBattery * 100f)}%"
            : boat != null && boat.MotorBattery <= 0.005f ? "Мотор разряжен — гребите вёслами"
            : Approaching ? "B: быстрая посадка · Y: пауза"
            : "Grip или триггер: взять весло";
        private string BalanceHint => "Сбавьте ход, пока зажигается фонарь";

        private void Start()
        {
            _from = new Vector3[passengers.Length];
            _transferred = new bool[passengers.Length];
            _motion = boat.GetComponent<BoatMotion>();
            var glass = boat.transform.Find("Model/Lantern_Glass");
            if (glass != null)
            {
                _lanternGlass = glass.GetComponent<Renderer>();
                _darkGlass = new MaterialPropertyBlock();
                _darkGlass.SetColor(BaseColor, new Color(.06f, .045f, .032f));
            }
            LockBoat();
            _stepTimer = new float[passengers.Length];
            _animators = passengers.Select(p => p.GetComponentInChildren<Animator>()).ToArray();

            pickupDock.SetTargeted(false);
            dropoffDock.SetTargeted(false);
            BuildTextures();

            // После финиша можно начать заново не только с клавиатуры: в шлеме Enter нет.
            _restart = new InputAction("FerryRestart", InputActionType.Button);
            _restart.AddBinding("<Keyboard>/enter");
            _restart.AddBinding("<Gamepad>/buttonSouth");
            _restart.AddBinding("<XRController>{RightHand}/triggerPressed");
            _restart.AddBinding("<XRController>{LeftHand}/triggerPressed");
            _restart.Enable();

            _returnVoyage = new InputAction("FerryReturnVoyage", InputActionType.Button);
            _returnVoyage.AddBinding("<Keyboard>/space");
            _returnVoyage.AddBinding("<Gamepad>/buttonWest");
            _returnVoyage.AddBinding("<XRController>{RightHand}/primaryButton");
            _returnVoyage.Enable();
        }

        private void OnDestroy()
        {
            _restart?.Dispose();
            _returnVoyage?.Dispose();
            FerryUiArt.DestroySafely(_pixel);
            FerryUiArt.DestroySafely(_cardTex);
            FerryUiArt.DestroySafely(_warnCardTex);
            FerryUiArt.DestroySafely(_vignetteTex);
            FerryUiArt.DestroySafely(_dividerTex);
            FerryUiArt.DestroySafely(_trackTex);
            FerryUiArt.DestroySafely(_fillTex);
            FerryUiArt.DestroySafely(_dialTex);
            FerryUiArt.DestroySafely(_arrowTex);
            FerryUiArt.DestroySafely(_pipTex);
            FerryUiArt.DestroySafely(_btnNormalTex);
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
                case State.DockDropoff:
                    AlignToBerth(dt);
                    break;
                case State.Boarding:
                    if (Transfer(dt, true))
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
                    if (!justUnblocked && _returnVoyage.WasPressedThisFrame())
                    {
                        StartReturnVoyage();
                    }
                    else if (!justUnblocked && _restart.WasPressedThisFrame())
                    {
                        GameMenu.Reload(true);
                    }

                    break;
            }
        }

        private void BeginState(State next)
        {
            _state = next;
            _timer = 0f;
            _dockProgress = 0f;

            switch (next)
            {
                case State.ToPickup:
                    boat.enabled = true;
                    boat.RefillMotor();
                    _running = true;
                    collision.ResetHits();
                    pickupDock.SetTargeted(true);
                    break;
                case State.DockPickup:
                case State.DockDropoff:
                    LockBoat();
                    SetLantern(true);
                    balance.Active = false;
                    balance.IncidentWeight = 0f;
                    _incidentActive = false;
                    _toastUntil = 0f;
                    _dockFrom = boat.transform.position;
                    _dockYaw = _motion.Heading.eulerAngles.y;
                    Target.SetTargeted(false);
                    break;
                case State.ToDropoff:
                    boat.enabled = true;
                    dropoffDock.SetTargeted(true);
                    if (balance != null) balance.ResetBalance();
                    _lastHits = collision.Hits;
                    _seenCurrent = _seenRapids = _seenBasin = false;
                    ShowRemark(GameSettings.Windy
                        ? "«Ну и ветер сегодня… держи вёсла крепче!»"
                        : $"«Тихая ночь, держим курс на {dropoffDock.StopName}»", 4.2f);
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
                        _stepTimer[i] = 0f;
                    }

                    break;
                case State.Finished:
                    _running = false;
                    _gangwayWantActive = false;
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
            // Сначала выходим к центру причала, затем разворачиваем корпус вдоль пирса.
            float yaw = Mathf.LerpAngle(_dockYaw, target.transform.eulerAngles.y,
                Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(.36f, 1f, t)));
            _motion.AddYaw(Mathf.DeltaAngle(_motion.Heading.eulerAngles.y, yaw));
            if (t >= 1f) BeginState(_state == State.DockPickup ? State.Boarding : State.Unloading);
        }

        // Пассажиры перебираются на лодку (board) или с лодки на причал. True, когда все дошли.
        private bool Transfer(float dt, bool board)
        {
            _timer += dt;
            bool allDone = true;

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
                Vector3 from = t < .29f ? (board ? _from[i] : seatAnchors[i].position) : t < .68f ? first : second;
                Vector3 next = t < .29f ? first : t < .68f ? second : to;
                float localT = t < .29f ? t / .29f : t < .68f ? Mathf.InverseLerp(.29f, .68f, t) : Mathf.InverseLerp(.68f, 1f, t);
                Vector3 dir = next - from;
                dir.y = 0f;
                if (dir.sqrMagnitude > 0.01f && t < 1f)
                {
                    passengers[i].rotation = Quaternion.Slerp(passengers[i].rotation, Quaternion.LookRotation(dir), 10f * dt);
                }

                passengers[i].position = Vector3.Lerp(from, next, localT);
                SetPassengerState(i, walking: t < 1f, seated: false);

                // Шаги по настилу, пока пассажир идёт
                if (t > 0f && t < 1f)
                {
                    _stepTimer[i] -= dt;
                    if (_stepTimer[i] <= 0f)
                    {
                        _stepTimer[i] = 0.42f;
                        Ferry.Audio.BoatAudio.Instance?.PlayFootstep(passengers[i].position);
                    }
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

        private void UpdateGangway()
        {
            if (gangway == null || !gangway.gameObject.activeSelf || _gangwayDock == null) return;
            float dt = Time.deltaTime;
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
            Vector3 pos = Vector3.Lerp(edge + Vector3.up * 0.28f, (edge + entry) * .5f - Vector3.up * .042f, k);
            Quaternion rot = Quaternion.LookRotation(span) * Quaternion.Euler((1f - k) * -28f, 0f, 0f);
            gangway.SetPositionAndRotation(pos, rot);
            gangway.localScale = new Vector3(.63f, .085f, Mathf.Max(0.05f, (span.magnitude + .18f) * k));
        }

        private void ShowRemark(string text, float duration = 3.8f)
        {
            if (_incidentActive) return;
            _remarkText = text;
            _remarkUntil = Time.time + duration;
        }

        private void UpdateRemarks()
        {
            if (collision.Hits > _lastHits)
            {
                int hits = collision.Hits;
                _lastHits = hits;
                ShowRemark(hits % 2 == 1 ? "«Осторожнее, чуть не вывалились!»" : "«Тряхнуло! Держимся за борт!»", 3.5f);
                return;
            }

            float z = boat.transform.position.z;
            if (_isReturnLeg)
            {
                if (!_seenRapids && z <= 202f)
                {
                    _seenRapids = true;
                    ShowRemark("«Обратно через пороги — держи курс!»");
                }
                else if (!_seenCurrent && z <= 152f)
                {
                    _seenCurrent = true;
                    ShowRemark("«Здесь течение и коряги, обходим осторожно»");
                }
                else if (!_seenBasin && z <= 128f)
                {
                    _seenBasin = true;
                    ShowRemark($"«Вон огни причала «{dropoffDock.StopName}», почти пришли!»");
                }
                return;
            }

            if (!_seenCurrent && z >= 124f)
            {
                _seenCurrent = true;
                ShowRemark("«Течение подхватывает — обходи коряги!»");
            }
            else if (!_seenRapids && z >= 170f)
            {
                _seenRapids = true;
                ShowRemark("«Пороги! Лодку сильно качает…»");
            }
            else if (!_seenBasin && z >= 218f)
            {
                _seenBasin = true;
                ShowRemark("«Вон огни Старой пристани, почти пришли!»");
            }
        }

        private void UpdateIncident(float dt)
        {
            _loadedDistance += Mathf.Abs(boat.Speed) * dt;
            if (!_incidentStarted && _loadedDistance >= 32f &&
                Vector3.Distance(boat.transform.position, pickupDock.BerthPosition) >= 24f &&
                Vector3.Distance(boat.transform.position, dropoffDock.BerthPosition) >= 22f)
            {
                _incidentStarted = _incidentActive = true;
                SetLantern(false);
                Ferry.Platform.HapticsBridge.Instance?.PlayLanternOut();
            }
            if (!_incidentActive) return;

            _incidentTime += dt;
            bool slow = Mathf.Abs(boat.Speed) < 1.2f && _incidentTime >= 1.2f;
            _steadyTime = slow ? _steadyTime + dt : 0f;
            if (_steadyTime < 2.0f && _incidentTime < 6.0f) return;

            _steadyRelight = _steadyTime >= 2.0f;
            _incidentActive = false;
            if (balance != null) balance.IncidentWeight = 0f;
            _toastUntil = Time.time + 4f;
            SetLantern(true);
            Ferry.Platform.HapticsBridge.Instance?.PlayLanternRelit();
        }

        private void SetLantern(bool lit)
        {
            if (lantern != null) lantern.SetActive(lit);
            if (_lanternGlass != null) _lanternGlass.SetPropertyBlock(lit ? null : _darkGlass);
        }

        private void SetPassengerState(int index, bool walking, bool seated)
        {
            Animator a = _animators[index];
            if (a == null)
            {
                return;
            }

            a.SetBool(WalkingId, walking);
            a.SetBool(SeatedId, seated);
        }

        // ---------------------------------------------------------------- интерфейс

        private void BuildTextures()
        {
            _pixel = FerryUiArt.MakeSolid(Color.white);
            _cardTex = FerryUiArt.MakeRoundedRect(24, 4,
                FerryUiArt.CardTop, FerryUiArt.CardBottom, FerryUiArt.BrassSoft, 1, new Color(1f, 0.9f, 0.72f, 0.14f));
            _warnCardTex = FerryUiArt.MakeRoundedRect(24, 4,
                new Color(0.12f, 0.06f, 0.07f, 0.94f), new Color(0.05f, 0.03f, 0.05f, 0.96f),
                FerryUiArt.DangerRed, 1, new Color(1f, 0.6f, 0.5f, 0.22f));
            _vignetteTex = FerryUiArt.MakeVignette(64,
                new Color(0.015f, 0.032f, 0.055f, 0.45f),
                new Color(0.006f, 0.014f, 0.028f, 0.88f));
            _dividerTex = FerryUiArt.MakeDivider(64, 3, FerryUiArt.Brass, FerryUiArt.GoldTitle);
            _trackTex = FerryUiArt.MakeRoundedRect(16, 2, FerryUiArt.TrackDark, FerryUiArt.TrackDark, FerryUiArt.BrassSoft, 1, Color.clear);
            _fillTex = FerryUiArt.MakeRoundedRect(16, 2, FerryUiArt.ButtonActiveTop, FerryUiArt.ButtonActiveBottom, Color.clear, 0, Color.clear);
            _dialTex = FerryUiArt.MakeCompassDial(32);
            _arrowTex = FerryUiArt.MakeCompassArrow(24);
            _pipTex = FerryUiArt.MakeCircle(10, Color.white, FerryUiArt.CardBottom);
            _btnNormalTex = FerryUiArt.MakeRoundedRect(20, 3, FerryUiArt.ButtonNormalTop, FerryUiArt.ButtonNormalBottom, FerryUiArt.BrassSoft, 1, Color.clear);
            _btnHoverTex = FerryUiArt.MakeRoundedRect(20, 3, FerryUiArt.ButtonHoverTop, FerryUiArt.ButtonHoverBottom, FerryUiArt.Brass, 1, Color.clear);
            _btnActiveTex = FerryUiArt.MakeRoundedRect(20, 3, FerryUiArt.ButtonActiveTop, FerryUiArt.ButtonActiveBottom, Color.white, 1, Color.clear);
        }

        private void EnsureStyles()
        {
            if (_title != null && _cardTex != null && _pixel != null) return;
            if (_pixel == null) BuildTextures();

            Font uiFont = FerryUiArt.GetUiFont();
            _title = new GUIStyle(GUI.skin.label) { font = uiFont, fontSize = 26, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter };
            _subtitle = new GUIStyle(GUI.skin.label) { font = uiFont, fontSize = 12, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter };
            _body = new GUIStyle(GUI.skin.label) { font = uiFont, fontSize = 14, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter, wordWrap = true };
            _small = new GUIStyle(GUI.skin.label) { font = uiFont, fontSize = 10, alignment = TextAnchor.MiddleCenter, wordWrap = true };
            _caption = new GUIStyle(GUI.skin.label) { font = uiFont, fontSize = 9, alignment = TextAnchor.MiddleCenter, wordWrap = true };
            _statValue = new GUIStyle(GUI.skin.label) { font = uiFont, fontSize = 17, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter };

            _title.normal.textColor = FerryUiArt.GoldTitle;
            _subtitle.normal.textColor = FerryUiArt.MutedText;
            _body.normal.textColor = FerryUiArt.CreamText;
            _small.normal.textColor = FerryUiArt.CreamText;
            _caption.normal.textColor = FerryUiArt.MutedText;
            _statValue.normal.textColor = FerryUiArt.GoldTitle;

            _cardStyle = new GUIStyle { border = new RectOffset(6, 6, 6, 6) };
            _cardStyle.normal.background = _cardTex;
            _warnCardStyle = new GUIStyle { border = new RectOffset(6, 6, 6, 6) };
            _warnCardStyle.normal.background = _warnCardTex;
            _trackStyle = new GUIStyle { border = new RectOffset(3, 3, 3, 3) };
            _trackStyle.normal.background = _trackTex;
            _fillStyle = new GUIStyle { border = new RectOffset(3, 3, 3, 3) };
            _fillStyle.normal.background = _fillTex;

            _btnStyle = new GUIStyle(GUI.skin.button)
            {
                font = uiFont,
                fontSize = 11,
                fontStyle = FontStyle.Bold,
                alignment = TextAnchor.MiddleCenter,
                border = new RectOffset(5, 5, 5, 5),
                padding = new RectOffset(8, 8, 4, 4)
            };
            _btnStyle.normal.background = _btnNormalTex;
            _btnStyle.normal.textColor = FerryUiArt.CreamText;
            _btnStyle.hover.background = _btnHoverTex;
            _btnStyle.hover.textColor = FerryUiArt.GoldTitle;
            _btnStyle.active.background = _btnActiveTex;
            _btnStyle.active.textColor = new Color(0.05f, 0.08f, 0.11f);
        }

        private void DrawCard(Rect rect, bool danger = false)
        {
            if (Event.current.type != EventType.Repaint) return;
            GUIStyle s = danger ? _warnCardStyle : _cardStyle;
            if (s != null && s.normal.background != null) s.Draw(rect, false, false, false, false);
        }

        private void DrawProgressBar(Rect rect, float progress, Color tint)
        {
            if (Event.current.type != EventType.Repaint) return;
            _trackStyle?.Draw(rect, false, false, false, false);
            float p = Mathf.Clamp01(progress);
            if (p <= 0.005f) return;
            var old = GUI.color;
            GUI.color = new Color(tint.r, tint.g, tint.b, tint.a * old.a);
            _fillStyle?.Draw(new Rect(rect.x, rect.y, Mathf.Max(6f, rect.width * p), rect.height), false, false, false, false);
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

            var card = new Rect(w * 0.5f - 230f, h * 0.5f - 88f, 460f, 170f);
            DrawCard(card);

            FerryUiArt.DrawShadowedLabel(new Rect(card.x, card.y + 14f, card.width, 36f), "ПАРОМЩИК", _title, FerryUiArt.GoldTitle);
            if (_dividerTex != null) GUI.DrawTexture(new Rect(w * 0.5f - 120f, card.y + 54f, 240f, 4f), _dividerTex);

            GUI.Label(new Rect(card.x + 20f, card.y + 64f, card.width - 40f, 21f), "УРОВЕНЬ I · ПОСЛЕДНИЙ РЕЙС", _subtitle);
            GUI.Label(new Rect(card.x + 30f, card.y + 93f, card.width - 60f, 38f),
                $"Заберите двух пассажиров на причале «{pickupDock.StopName}»\nи доставьте их на «{dropoffDock.StopName}».",
                _small);

            string weather = GameSettings.Windy ? "Погода: Ветреная переправа" : "Погода: Тихая ночь";
            GUI.Label(new Rect(card.x + 30f, card.y + 138f, card.width - 60f, 17f), weather, _caption);
            GUI.color = Color.white;
        }

        private void DrawObjective(float w, float h)
        {
            const float boxW = 380f;
            float x = w * 0.5f - boxW * 0.5f;
            var card = new Rect(x, 10f, boxW, 74f);
            DrawCard(card);

            bool transferring = !Approaching;
            float textX = transferring ? x + 12f : x + 59f;
            float textW = transferring ? boxW - 24f : boxW - 71f;

            FerryUiArt.DrawShadowedLabel(new Rect(textX, 14f, textW, 22f), Objective, _body, FerryUiArt.GoldTitle);

            Vector3 d = Target.BerthPosition - boat.transform.position;
            d.y = 0f;
            int motorPct = boat != null ? Mathf.RoundToInt(boat.MotorBattery * 100f) : 100;
            string motorInfo = boat != null && (boat.MotorActive || boat.MotorBattery < 0.995f)
                ? $"  ·  мотор {motorPct}%"
                : string.Empty;
            string sub = transferring
                ? "Лодка ошвартована у причала"
                : $"{RiverReach.Name(boat.transform.position.z)}  ·  {Mathf.RoundToInt(d.magnitude)} м  ·  {FormatTime(_elapsed)}  ·  ударов: {collision.Hits}{motorInfo}";
            GUI.Label(new Rect(textX, 36f, textW, 16f), sub, _small);

            if (_dockProgress > 0.01f && !transferring)
            {
                DrawProgressBar(new Rect(textX + 10f, 57f, textW - 20f, 8f), _dockProgress, FerryUiArt.GoldTitle);
                GUI.Label(new Rect(textX, 66f, textW, 12f), $"Швартовка {_dockProgress:P0}", _caption);
            }
            else if (!transferring)
            {
                string approach = d.magnitude < Target.BerthRadius && Target.IsWaterSide(boat.transform.position)
                    ? "Отпустите управление — швартовка начнётся автоматически"
                    : d.magnitude < 12f ? "Сбавьте ход перед светящимся кольцом"
                    : "Подойдите к светящемуся кольцу со стороны воды";
                GUI.Label(new Rect(textX, 56f, textW, 17f), approach, _caption);
            }

            if (!transferring)
            {
                var center = new Vector2(x + 32f, 47f);
                if (_dialTex != null) GUI.DrawTexture(new Rect(center.x - 21f, center.y - 21f, 42f, 42f), _dialTex);
                var saved = GUI.matrix;
                GUI.matrix = saved
                    * Matrix4x4.TRS(center, Quaternion.Euler(0f, 0f, _displayAngle), Vector3.one)
                    * Matrix4x4.Translate(-center);
                if (_arrowTex != null) GUI.DrawTexture(new Rect(center.x - 13f, center.y - 13f, 26f, 26f), _arrowTex);
                GUI.matrix = saved;
            }

            if (ShowIncident)
            {
                float bannerY = Mathf.Max(95f, h - (_incidentActive ? 85f : 59f));
                var banner = new Rect(x, bannerY, boxW, _incidentActive ? 62f : 36f);
                DrawCard(banner, _incidentActive);
                FerryUiArt.DrawShadowedLabel(new Rect(banner.x + 12f, banner.y + 6f, banner.width - 24f, 19f),
                    IncidentText, _small, FerryUiArt.GoldTitle);
                if (_incidentActive)
                {
                    GUI.Label(new Rect(banner.x + 12f, banner.y + 24f, banner.width - 24f, 16f), BalanceHint, _body);
                    DrawProgressBar(new Rect(banner.x + 60f, banner.y + 44f, banner.width - 120f, 8f),
                        IncidentProgress, FerryUiArt.GoldTitle);
                }
            }
            else if (HasRemark)
            {
                float remAlpha = Mathf.Clamp01((_remarkUntil - Time.time) * 1.4f);
                GUI.color = new Color(1f, 1f, 1f, remAlpha);
                var remarkRect = new Rect(x + 15f, Mathf.Max(95f, h - 55f), boxW - 30f, 32f);
                DrawCard(remarkRect);
                GUI.Label(new Rect(remarkRect.x + 10f, remarkRect.y + 6f, remarkRect.width - 20f, 20f), _remarkText, _small);
                GUI.color = Color.white;
            }
        }

        private void DrawFinish(float w, float h)
        {
            if (_vignetteTex != null) GUI.DrawTexture(new Rect(0, 0, w, h), _vignetteTex);

            var card = new Rect(w * 0.5f - 230f, h * 0.5f - 149f, 460f, 298f);
            DrawCard(card);

            string title = _isReturnLeg ? "ОБРАТНЫЙ РЕЙС ЗАВЕРШЁН" : "РЕЙС ЗАВЕРШЁН";
            FerryUiArt.DrawShadowedLabel(new Rect(card.x, card.y + 16f, card.width, 37f), title, _title, FerryUiArt.GoldTitle);
            if (_dividerTex != null) GUI.DrawTexture(new Rect(w * 0.5f - 130f, card.y + 57f, 260f, 4f), _dividerTex);

            string grade = collision.Hits <= 1
                ? "Безупречная переправа"
                : collision.Hits <= 3
                ? "Уверенный рейс"
                : "Непростая переправа";
            GUI.Label(new Rect(card.x + 20f, card.y + 67f, card.width - 40f, 20f), grade, _subtitle);

            float tileW = 130f;
            float gap = 11f;
            float startX = w * 0.5f - (tileW * 3f + gap * 2f) * 0.5f;
            float tileY = card.y + 98f;
            DrawStatTile(new Rect(startX, tileY, tileW, 62f), "ВРЕМЯ В ПУТИ", FormatTime(_elapsed));
            DrawStatTile(new Rect(startX + tileW + gap, tileY, tileW, 62f), "УДАРЫ О СКАЛЫ", collision.Hits.ToString());
            DrawStatTile(new Rect(startX + (tileW + gap) * 2f, tileY, tileW, 62f),
                "АККУРАТНОСТЬ", $"{VoyageComfort}%");

            var quoteRect = new Rect(card.x + 35f, card.y + 170f, card.width - 70f, 32f);
            DrawCard(quoteRect);
            GUI.Label(quoteRect, Farewell, _small);

            if (_isNewRecord)
            {
                FerryUiArt.DrawShadowedLabel(new Rect(card.x + 20f, card.y + 208f, card.width - 40f, 17f),
                    "Новый рекорд переправы", _small, FerryUiArt.GoldTitle);
            }
            else if (GameSettings.BestTime > 0f)
            {
                GUI.Label(new Rect(card.x + 20f, card.y + 208f, card.width - 40f, 17f),
                    $"Лучший рейс: {FormatTime(GameSettings.BestTime)}  ·  аккуратность: {GameSettings.BestComfort}%  ·  рейсов: {GameSettings.VoyagesCompleted}",
                    _caption);
            }

            if (GUI.Button(new Rect(w * 0.5f - 213f, card.y + 234f, 136f, 32f), "Обратный рейс", _btnStyle))
                StartReturnVoyage();
            if (GUI.Button(new Rect(w * 0.5f - 68f, card.y + 234f, 136f, 32f), "Заново", _btnStyle))
                GameMenu.Reload(true);
            if (GUI.Button(new Rect(w * 0.5f + 77f, card.y + 234f, 136f, 32f), "Главное меню", _btnStyle))
                GameMenu.Reload(false);
        }

        private void DrawStatTile(Rect rect, string caption, string value)
        {
            DrawCard(rect);
            FerryUiArt.DrawShadowedLabel(new Rect(rect.x, rect.y + 10f, rect.width, 26f), value, _statValue, FerryUiArt.GoldTitle);
            GUI.Label(new Rect(rect.x + 4f, rect.y + 38f, rect.width - 8f, 17f), caption, _caption);
        }

        private static string FormatTime(float seconds)
        {
            int total = Mathf.FloorToInt(seconds);
            return $"{total / 60}:{total % 60:00}";
        }
    }
}
