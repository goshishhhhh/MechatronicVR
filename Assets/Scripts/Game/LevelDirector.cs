using System.Linq;
using Ferry.Boat;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;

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

        private static readonly int WalkingId = Animator.StringToHash("Walking");
        private static readonly int SeatedId = Animator.StringToHash("Seated");

        private GUIStyle _title;
        private GUIStyle _body;
        private GUIStyle _small;
        private Texture2D _pixel;
        private Texture2D _arrow;

        private DockStop Target => _state <= State.Boarding ? pickupDock : dropoffDock;

        private void Start()
        {
            _from = new Vector3[passengers.Length];
            _stepTimer = new float[passengers.Length];
            _animators = passengers.Select(p => p.GetComponentInChildren<Animator>()).ToArray();

            pickupDock.SetTargeted(false);
            dropoffDock.SetTargeted(false);
            BuildTextures();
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
                        BeginState(State.Boarding);
                    }

                    break;
                case State.Boarding:
                    if (Transfer(dt, true))
                    {
                        BeginState(State.ToDropoff);
                    }

                    break;
                case State.ToDropoff:
                    if (UpdateDocking(dropoffDock, dt))
                    {
                        BeginState(State.Unloading);
                    }

                    break;
                case State.Unloading:
                    if (Transfer(dt, false))
                    {
                        BeginState(State.Finished);
                    }

                    break;
                case State.Finished:
                    if (Keyboard.current != null && Keyboard.current.enterKey.wasPressedThisFrame)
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
                    _running = true;
                    collision.ResetHits();
                    pickupDock.SetTargeted(true);
                    break;
                case State.Boarding:
                    LockBoat();
                    Ferry.Audio.BoatAudio.Instance?.PlayDock(boat.transform.position);
                    pickupDock.SetTargeted(false);
                    for (int i = 0; i < passengers.Length; i++)
                    {
                        _from[i] = passengers[i].position;
                        passengers[i].SetParent(null, true);
                        SetPassengerState(i, walking: true, seated: false);
                    }

                    break;
                case State.ToDropoff:
                    boat.enabled = true;
                    dropoffDock.SetTargeted(true);
                    // Пассажиры на борту: лодка становится валкой, начинается испытание баланса.
                    balance.ResetBalance();
                    balance.Load = 1f;
                    balance.Active = true;
                    break;
                case State.Unloading:
                    LockBoat();
                    Ferry.Audio.BoatAudio.Instance?.PlayDock(boat.transform.position);
                    balance.Active = false;
                    dropoffDock.SetTargeted(false);
                    for (int i = 0; i < passengers.Length; i++)
                    {
                        _from[i] = passengers[i].position;
                        passengers[i].SetParent(null, true);
                        SetPassengerState(i, walking: true, seated: false);
                    }

                    break;
                case State.Finished:
                    _running = false;
                    boat.enabled = true;
                    Ferry.Audio.BoatAudio.Instance?.PlayChime();
                    break;
            }
        }

        private void LockBoat()
        {
            boat.Stop();
            boat.enabled = false;
        }

        /// <summary>Лодка в кольце швартовки и почти стоит — набираем прогресс; возвращает true, когда причалили.</summary>
        private bool UpdateDocking(DockStop dock, float dt)
        {
            Vector3 d = boat.transform.position - dock.BerthPosition;
            d.y = 0f;
            bool inside = d.magnitude < dock.BerthRadius && Mathf.Abs(boat.Speed) < dockSpeedMax;
            _dockProgress = Mathf.Clamp01(_dockProgress + (inside ? dt / dockTime : -dt * 1.5f));
            return _dockProgress >= 1f;
        }

        /// <summary>Пассажиры перебираются на лодку (board) или с лодки на причал. True, когда все дошли.</summary>
        private bool Transfer(float dt, bool board)
        {
            _timer += dt;
            bool allDone = true;

            for (int i = 0; i < passengers.Length; i++)
            {
                float t = Mathf.Clamp01((_timer - i * 0.35f) / (transferTime - 0.7f));
                float eased = t * t * (3f - 2f * t);

                Vector3 to = board ? seatAnchors[i].position : dropoffDock.PierSpot(i);
                Vector3 pos = Vector3.Lerp(_from[i], to, eased) + Vector3.up * (Mathf.Sin(t * Mathf.PI) * 0.35f);
                Vector3 dir = to - _from[i];
                dir.y = 0f;
                if (dir.sqrMagnitude > 0.01f && t < 1f)
                {
                    passengers[i].rotation = Quaternion.Slerp(passengers[i].rotation, Quaternion.LookRotation(dir), 10f * dt);
                }

                passengers[i].position = pos;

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
                }
            }

            if (!allDone)
            {
                return false;
            }

            for (int i = 0; i < passengers.Length; i++)
            {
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

            return true;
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
            if (Ferry.Game.GameMenu.IsBlocking) return;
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

            string text = _state == State.ToPickup || _state == State.Boarding
                ? $"Плывите к причалу «{pickupDock.StopName}»"
                : $"Отвезите пассажиров: «{dropoffDock.StopName}»";
            if (_state == State.Boarding) text = "Пассажиры садятся в лодку…";
            if (_state == State.Unloading) text = "Пассажиры выходят…";
            GUI.Label(new Rect(x, 24, boxW, 50), text, _body);

            Vector3 d = Target.BerthPosition - boat.transform.position;
            d.y = 0f;
            bool transferring = _state == State.Boarding || _state == State.Unloading;
            string sub = transferring
                ? "Лодка у причала"
                : $"Расстояние: {Mathf.RoundToInt(d.magnitude)} м · {FormatTime(_elapsed)} · ударов: {collision.Hits}";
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
                GUI.Label(new Rect(x, 116, boxW, 40), "Войдите в светящееся кольцо и замедлитесь, чтобы причалить", _small);
                GUI.color = Color.white;
            }

            if (balance != null && balance.Active)
            {
                DrawBalance(w);
            }

            if (!transferring)
            {
                Vector3 fwd = boat.transform.forward;
                fwd.y = 0f;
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
            GUI.Label(new Rect(w / 2 - 700, h / 2 + 110, 1400, 40), "Enter — плыть заново", _small);
        }

        private static string FormatTime(float seconds)
        {
            int total = Mathf.FloorToInt(seconds);
            return $"{total / 60}:{total % 60:00}";
        }
    }
}
