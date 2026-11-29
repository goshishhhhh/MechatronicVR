using System.Linq;
using Ferry.Audio;
using Ferry.Boat;
using Ferry.Water;
using Ferry.XR;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Ferry.Game
{
    /// <summary>
    /// Ход первого уровня: доплыть до причала, швартовка, посадка двух пассажиров,
    /// рейс до второго причала, высадка и финиш. Экранный интерфейс: цель, расстояние, компас.
    /// </summary>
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
        private Renderer _lanternGlass;
        private MaterialPropertyBlock _darkGlass;
        private static readonly int BaseColor = Shader.PropertyToID("_BaseColor");

        private static readonly int WalkingId = Animator.StringToHash("Walking");
        private static readonly int SeatedId = Animator.StringToHash("Seated");

        private GUIStyle _title;
        private GUIStyle _body;
        private GUIStyle _small;
        private Texture2D _pixel;
        private Texture2D _arrow;
        private InputAction _restart;

        private DockStop Target => _state <= State.Boarding ? pickupDock : dropoffDock;
        private bool Approaching => _state == State.ToPickup || _state == State.ToDropoff;
        public bool IsFinished => _state == State.Finished;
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
        private string Results => $"Время: {FormatTime(_elapsed)}  ·  ударов: {collision.Hits}\n" +
            $"Комфорт: {Mathf.RoundToInt(balance.ComfortPercent)}%  ·  заливаний: {balance.Spills}\n{Farewell}";
        private string Farewell => balance.ComfortPercent >= 80f && balance.Spills == 0
            ? "«Вот это переправа. Спасибо, паромщик!»"
            : "«Спасибо, что довёз. На берегу передохнём»";
        private string IncidentText => _incidentActive
            ? "«Фонарь погас! Держи лодку ровно, я его зажгу»"
            : _steadyRelight ? "«Горит! Спасибо, что придержал лодку»" : "«Зажёг! Теперь видно берег»";
        private bool ShowIncident => _incidentActive || Time.time < _toastUntil;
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
                string direction = Mathf.Abs(angle) < 12f ? "↑ прямо" : angle < 0f ? "← левее" : "→ правее";
                string route = $"{Mathf.RoundToInt(offset.magnitude)} м · {direction} · {RiverReach.Name(boat.transform.position.z)}";
                if (ShowIncident) return IncidentText + "\n" + route;
                if (balance.SpillToast) return "Зачерпнули воду! Выровняйте лодку\n" + route;
                return balance.Active ? route + $"\nКрен {balance.RollBias:+0.0;-0.0;0.0}° · комфорт {balance.ComfortPercent:0}%" : route;
            }
        }
        public string HeadsetHint => IsFinished ? "Триггер — новый рейс · Y — меню паузы"
            : ShowIncident && _incidentActive ? BalanceHint
            : _dockProgress > 0f ? $"Швартовка · {_dockProgress:P0}"
            : _state == State.ToDropoff ? "Наклон корпуса — баланс · B — сброс посадки · Y — пауза"
            : Approaching ? "Сбавьте ход перед кольцом · B — сброс посадки · Y — пауза"
            : "Гребите руками с зажатыми Grip или используйте стик";
        private string BalanceHint => Mathf.Abs(balance.RollBias) < 3f ? "Держите ровно"
            : balance.RollBias > 0f ? "Сместитесь вправо" : "Сместитесь влево";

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
        }

        private void OnDestroy()
        {
            _restart?.Dispose();
            Destroy(_pixel);
            Destroy(_arrow);
        }

        private void Update()
        {
            if (Ferry.Game.GameMenu.IsBlocking) return;
            float dt = Time.deltaTime;
            if (_running)
            {
                _elapsed += dt;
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
                    if (_restart.WasPressedThisFrame())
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
                    // Пассажиры на борту: лодка становится валкой, начинается испытание баланса.
                    balance.ResetBalance();
                    balance.Load = 1f;
                    balance.Active = true;
                    if (gangway != null) gangway.gameObject.SetActive(false);
                    break;
                case State.Boarding:
                case State.Unloading:
                    BoatAudio.Instance?.PlayDock(boat.transform.position);
                    Ferry.Platform.HapticsBridge.Instance?.PlayDock();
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
                    BoatAudio.Instance?.PlayChime();
                    Ferry.Platform.HapticsBridge.Instance?.PlayChime();
                    break;
            }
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

        /// <summary>Лодка в кольце швартовки и почти стоит — набираем прогресс; возвращает true, когда причалили.</summary>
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
            // Move out to the berth center before turning the hull parallel to the pier.
            float yaw = Mathf.LerpAngle(_dockYaw, target.transform.eulerAngles.y,
                Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(.36f, 1f, t)));
            _motion.AddYaw(Mathf.DeltaAngle(_motion.Heading.eulerAngles.y, yaw));
            if (t >= 1f) BeginState(_state == State.DockPickup ? State.Boarding : State.Unloading);
        }

        /// <summary>Пассажиры перебираются на лодку (board) или с лодки на причал. True, когда все дошли.</summary>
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
            if (gangway == null || !gangway.gameObject.activeSelf) return;
            Vector3 edge = Target.DeckEdge;
            Vector3 entry = boat.transform.TransformPoint(Target.BoatEntryLocal);
            Vector3 span = entry - edge;
            gangway.SetPositionAndRotation((edge + entry) * .5f - Vector3.up * .042f,
                Quaternion.LookRotation(span));
            gangway.localScale = new Vector3(.63f, .085f, span.magnitude + .18f);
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
            balance.IncidentWeight = Mathf.SmoothStep(0f, 7f, _incidentTime / 1.2f);
            bool steady = Mathf.Abs(balance.RollBias) < 3f && _incidentTime >= 2f;
            _steadyTime = steady ? _steadyTime + dt : 0f;
            if (_steadyTime < 2.2f && _incidentTime < 15f) return;

            _steadyRelight = _steadyTime >= 2.2f;
            _incidentActive = false;
            balance.IncidentWeight = 0f;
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
            _pixel = new Texture2D(1, 1);
            _pixel.SetPixel(0, 0, Color.white);
            _pixel.Apply();

            const int size = 64;
            _arrow = new Texture2D(size, size, TextureFormat.RGBA32, false);
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float fy = y / (float)(size - 1);
                    float halfWidth = (1f - fy) * 0.5f * 0.95f;
                    float dx = Mathf.Abs(x / (float)(size - 1) - 0.5f);
                    float a = dx < halfWidth && fy > 0.05f ? 1f : 0f;
                    _arrow.SetPixel(x, y, new Color(1f, 0.78f, 0.35f, a));
                }
            }

            _arrow.Apply();
        }

        private void EnsureStyles()
        {
            if (_title != null)
            {
                return;
            }

            _title = new GUIStyle(GUI.skin.label) { fontSize = 54, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter };
            _body = new GUIStyle(GUI.skin.label) { fontSize = 30, alignment = TextAnchor.MiddleCenter, wordWrap = true };
            _small = new GUIStyle(GUI.skin.label) { fontSize = 22, alignment = TextAnchor.MiddleCenter, wordWrap = true };
            _title.normal.textColor = _body.normal.textColor = _small.normal.textColor = new Color(0.96f, 0.93f, 0.86f);
        }

        private void OnGUI()
        {
            if (GameMenu.IsBlocking || !DesktopLook.Active) return;
            if (_pixel == null)
            {
                return;
            }

            EnsureStyles();
            float s = Screen.height / 1080f;
            GUI.matrix = Matrix4x4.Scale(new Vector3(s, s, 1f));
            float w = Screen.width / s;
            float h = 1080f;

            switch (_state)
            {
                case State.Intro:
                    DrawIntro(w, h);
                    break;
                case State.Finished:
                    DrawFinish(w, h);
                    break;
                default:
                    DrawObjective(w);
                    break;
            }

            GUI.matrix = Matrix4x4.identity;
            GUI.color = Color.white;
        }

        private void DrawIntro(float w, float h)
        {
            float fade = Mathf.Clamp01((introTime - _timer) / 1.0f);
            GUI.color = new Color(0f, 0f, 0f, 0.55f * fade);
            GUI.DrawTexture(new Rect(0, 0, w, h), _pixel);
            GUI.color = new Color(1f, 1f, 1f, fade);
            GUI.Label(new Rect(w / 2 - 700, h / 2 - 190, 1400, 90), "ПАРОМЩИК", _title);
            GUI.Label(new Rect(w / 2 - 700, h / 2 - 90, 1400, 50), "Уровень 1 · Последний рейс", _body);
            GUI.Label(new Rect(w / 2 - 600, h / 2 - 10, 1200, 120),
                $"Заберите двух пассажиров на причале «{pickupDock.StopName}» и довезите их до «{dropoffDock.StopName}».",
                _small);
            GUI.color = Color.white;
        }

        private void DrawObjective(float w)
        {
            const float boxW = 820f;
            float x = w / 2 - boxW / 2;
            GUI.color = new Color(0f, 0f, 0f, 0.5f);
            GUI.DrawTexture(new Rect(x, 18, boxW, 150), _pixel);
            GUI.color = Color.white;

            GUI.Label(new Rect(x, 24, boxW, 50), Objective, _body);

            Vector3 d = Target.BerthPosition - boat.transform.position;
            d.y = 0f;
            bool transferring = !Approaching;
            string sub = transferring
                ? "Лодка у причала"
                : $"{RiverReach.Name(boat.transform.position.z)} · {Mathf.RoundToInt(d.magnitude)} м · {FormatTime(_elapsed)} · ударов: {collision.Hits}";
            GUI.Label(new Rect(x, 74, boxW, 36), sub, _small);

            if (_dockProgress > 0.01f && !transferring)
            {
                GUI.color = new Color(1f, 1f, 1f, 0.25f);
                GUI.DrawTexture(new Rect(x + 40, 124, boxW - 80, 14), _pixel);
                GUI.color = new Color(1f, 0.72f, 0.3f);
                GUI.DrawTexture(new Rect(x + 40, 124, (boxW - 80) * _dockProgress, 14), _pixel);
                GUI.color = Color.white;
            }
            else if (!transferring)
            {
                GUI.color = new Color(1f, 1f, 1f, 0.7f);
                string approach = d.magnitude < Target.BerthRadius && Target.IsWaterSide(boat.transform.position)
                    ? "Отпустите управление, чтобы остановиться у причала"
                    : d.magnitude < 12f ? "Сбавьте ход перед светящимся кольцом"
                    : "Подойдите к светящемуся кольцу со стороны воды";
                GUI.Label(new Rect(x, 116, boxW, 40), approach, _small);
                GUI.color = Color.white;
            }

            if (balance != null && balance.Active)
            {
                DrawBalance(w);
            }

            if (ShowIncident)
            {
                GUI.color = new Color(0.03f, 0.05f, 0.08f, .94f);
                GUI.DrawTexture(new Rect(x, 750, boxW, 102), _pixel);
                GUI.color = Color.white;
                GUI.Label(new Rect(x + 12, 756, boxW - 24, 48), IncidentText, _small);
                if (_incidentActive) GUI.Label(new Rect(x, 800, boxW, 42), BalanceHint + " · Q / E", _body);
            }

            if (!transferring)
            {
                Vector3 fwd = _motion.Heading * Vector3.forward;
                float angle = Vector3.SignedAngle(fwd, d, Vector3.up);
                Vector2 center = new Vector2(w / 2, 232f);
                var pivot = GUI.matrix;
                GUIUtility.RotateAroundPivot(angle, center);
                GUI.DrawTexture(new Rect(center.x - 28, center.y - 28, 56, 56), _arrow);
                GUI.matrix = pivot;
            }
        }

        /// <summary>Шкала баланса внизу экрана: зелёная зона — ровно, жёлтая — опасно, красная — зачерпнёте воду.</summary>
        private void DrawBalance(float w)
        {
            const float scale = 260f / 16f; // пикселей на градус
            const float barW = 520f;
            const float barH = 18f;
            float cx = w / 2f;
            float y = 1080f - 120f;

            GUI.color = new Color(0f, 0f, 0f, 0.5f);
            GUI.DrawTexture(new Rect(cx - barW / 2 - 24, y - 56, barW + 48, 112), _pixel);

            float warn = balance.WarnDegrees * scale;
            float spill = balance.SpillDegrees * scale;
            GUI.color = new Color(0.8f, 0.25f, 0.2f, 0.85f);
            GUI.DrawTexture(new Rect(cx - barW / 2, y, barW, barH), _pixel);
            GUI.color = new Color(0.95f, 0.7f, 0.25f, 0.9f);
            GUI.DrawTexture(new Rect(cx - spill, y, spill * 2f, barH), _pixel);
            GUI.color = new Color(0.35f, 0.75f, 0.45f, 0.95f);
            GUI.DrawTexture(new Rect(cx - warn, y, warn * 2f, barH), _pixel);

            // Центр и текущий крен
            GUI.color = new Color(1f, 1f, 1f, 0.7f);
            GUI.DrawTexture(new Rect(cx - 1, y - 6, 2, barH + 12), _pixel);
            float marker = Mathf.Clamp(balance.RollBias, -16f, 16f) * scale;
            GUI.color = Color.white;
            GUI.DrawTexture(new Rect(cx + marker - 5, y - 10, 10, barH + 20), _pixel);

            // Куда ваш наклон и куда сместились пассажиры
            float lean = BoatBalance.Lean * 120f;
            GUI.color = new Color(0.55f, 0.8f, 1f, 0.95f);
            GUI.DrawTexture(new Rect(cx + lean - 4, y + barH + 6, 8, 8), _pixel);
            GUI.color = new Color(1f, 0.72f, 0.4f, 0.95f);
            GUI.DrawTexture(new Rect(cx - balance.Shift * 120f - 4, y + barH + 6, 8, 8), _pixel);

            GUI.color = Color.white;
            GUI.Label(new Rect(cx - 400, y - 52, 800, 36), "Держите лодку ровно: наклон корпуса Q / E (в шлеме — смещением головы)", _small);
            GUI.Label(new Rect(cx - 400, y + barH + 14, 800, 30), $"Комфорт пассажиров: {Mathf.RoundToInt(balance.ComfortPercent)}%", _small);

            if (balance.SpillToast)
            {
                GUI.color = new Color(1f, 0.55f, 0.4f);
                GUI.Label(new Rect(cx - 500, 560, 1000, 70), "Зачерпнули воду! Выровняйте лодку", _body);
                GUI.color = Color.white;
            }
        }

        private void DrawFinish(float w, float h)
        {
            GUI.color = new Color(0f, 0f, 0f, 0.6f);
            GUI.DrawTexture(new Rect(0, 0, w, h), _pixel);
            GUI.color = Color.white;
            GUI.Label(new Rect(w / 2 - 700, h / 2 - 190, 1400, 90), "РЕЙС ЗАВЕРШЁН", _title);
            GUI.Label(new Rect(w / 2 - 700, h / 2 - 70, 1400, 50), $"Время: {FormatTime(_elapsed)}", _body);
            GUI.Label(new Rect(w / 2 - 700, h / 2 - 20, 1400, 50), $"Ударов о скалы: {collision.Hits}", _body);
            GUI.Label(new Rect(w / 2 - 700, h / 2 + 30, 1400, 50),
                $"Комфорт пассажиров: {Mathf.RoundToInt(balance.ComfortPercent)}%  ·  зачерпнули воду: {balance.Spills}", _body);
            GUI.Label(new Rect(w / 2 - 520, h / 2 + 92, 1040, 44), Farewell, _small);
            if (GUI.Button(new Rect(w / 2 - 240, h / 2 + 156, 230, 58), "Плыть заново [Enter]", _small))
                GameMenu.Reload(true);
            if (GUI.Button(new Rect(w / 2 + 10, h / 2 + 156, 230, 58), "Главное меню", _small))
                GameMenu.Reload(false);
        }

        private static string FormatTime(float seconds)
        {
            int total = Mathf.FloorToInt(seconds);
            return $"{total / 60}:{total % 60:00}";
        }
    }
}
