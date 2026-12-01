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

        private GUIStyle _title, _subtitle, _body, _small, _caption, _hudLine;
        private GUIStyle _trackStyle, _fillStyle, _btnStyle;
        private bool _stylesReady;
        private Texture2D _pixel, _vignetteTex, _dividerTex, _trackTex, _fillTex;
        private Texture2D _dialTex, _arrowTex, _btnClearTex, _btnHoverTex, _btnActiveTex;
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
        public bool HasHudAlert => _state == State.Intro || ShowIncident || HasRemark || _dockProgress > 0.01f || !Approaching
            || (boat != null && (boat.MotorActive || boat.MotorBattery <= 0.005f));
        public Vector3 CurrentTargetPosition => Target != null ? Target.BerthPosition : boat.transform.position;
        public bool HasActiveTarget => Approaching;
        public string Objective => _state switch
        {
            State.Intro => "ПОСЛЕДНИЙ РЕЙС",
            State.ToPickup => pickupDock.StopName,
            State.ToDropoff => dropoffDock.StopName,
            State.DockPickup or State.DockDropoff => "Швартовка",
            State.Boarding => "Посадка",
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
                if (_state == State.Intro) return $"{pickupDock.StopName} · {dropoffDock.StopName}";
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
        public string HeadsetHint => IsFinished ? "A: обратный рейс · Триггер: заново"
            : ShowIncident && _incidentActive ? BalanceHint
            : _dockProgress > 0.01f ? $"Швартовка {_dockProgress:P0}"
            : boat != null && boat.MotorActive ? $"Мотор {Mathf.RoundToInt(boat.MotorBattery * 100f)}%"
            : boat != null && boat.MotorBattery <= 0.005f ? "Мотор разряжен"
            : string.Empty;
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
            if (_stylesReady && _title != null && _title.font != null && _dividerTex != null && _pixel != null) return;
            if (_pixel == null) BuildTextures();

            Font uiFont = FerryUiArt.GetUiFont();
            _title = new GUIStyle(GUI.skin.label) { font = uiFont, fontSize = 26, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter };
            _subtitle = new GUIStyle(GUI.skin.label) { font = uiFont, fontSize = 12, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter };
            _body = new GUIStyle(GUI.skin.label) { font = uiFont, fontSize = 13, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter, wordWrap = true };
            _hudLine = new GUIStyle(GUI.skin.label) { font = uiFont, fontSize = 13, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleLeft, wordWrap = false, clipping = TextClipping.Overflow };
            _small = new GUIStyle(GUI.skin.label) { font = uiFont, fontSize = 11, alignment = TextAnchor.MiddleCenter, wordWrap = true };
            _caption = new GUIStyle(GUI.skin.label) { font = uiFont, fontSize = 9, alignment = TextAnchor.MiddleCenter, wordWrap = true };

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
                fontSize = 12,
                fontStyle = FontStyle.Bold,
                alignment = TextAnchor.MiddleCenter,
                border = new RectOffset(0, 0, 0, 0),
                padding = new RectOffset(8, 8, 4, 4)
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
                FerryUiArt.DrawShadowedLabel(new Rect(w * 0.5f - 230f, textY, 460f, 20f), IncidentText, _small, FerryUiArt.GoldTitle);
                if (_incidentActive)
                {
                    FerryUiArt.DrawShadowedLabel(new Rect(w * 0.5f - 230f, h - 42f, 460f, 18f), BalanceHint, _body, FerryUiArt.CreamText);
                    DrawProgressBar(new Rect(w * 0.5f - 90f, h - 20f, 180f, 4f), IncidentProgress, FerryUiArt.GoldTitle);
                }
            }
            else if (HasRemark)
            {
                float remAlpha = Mathf.Clamp01((_remarkUntil - Time.time) * 1.4f);
                GUI.color = new Color(1f, 1f, 1f, remAlpha);
                FerryUiArt.DrawShadowedLabel(new Rect(w * 0.5f - 230f, h - 38f, 460f, 22f), _remarkText, _small, FerryUiArt.CreamText);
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

            if (GUI.Button(new Rect(w * 0.5f - 195f, h * 0.5f + 48f, 126f, 26f), "Обратный рейс", _btnStyle))
                StartReturnVoyage();
            if (GUI.Button(new Rect(w * 0.5f - 63f, h * 0.5f + 48f, 126f, 26f), "Заново", _btnStyle))
                GameMenu.Reload(true);
            if (GUI.Button(new Rect(w * 0.5f + 69f, h * 0.5f + 48f, 126f, 26f), "Меню", _btnStyle))
                GameMenu.Reload(false);
        }

        private static string FormatTime(float seconds)
        {
            int total = Mathf.FloorToInt(seconds);
            return $"{total / 60}:{total % 60:00}";
        }
    }
}
