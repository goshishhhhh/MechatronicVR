using Ferry.XR;
using Ferry.Platform;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;

namespace Ferry.Game
{
    [DefaultExecutionOrder(-1000)]
    public class GameMenu : MonoBehaviour
    {
        private enum Page { Playing, Main, Pause, Settings }
        private Page _page, _returnPage;
        private static bool _startAfterReload;
        public static GameMenu Instance { get; private set; }
        public static bool IsBlocking => Instance != null && Instance._page != Page.Playing;
        private GUIStyle _title, _subtitle, _text, _small, _rightPct, _missionStyle;
        private GUIStyle _button, _buttonSelected, _pauseBtn, _cardStyle, _hintStyle, _badgeStyle, _trackStyle, _fillStyle;
        private GUIStyle _sliderNormalStyle, _sliderSelectedStyle, _sliderLabelStyle, _sliderLabelSelectedStyle, _sliderTrackHit, _sliderThumbHit;
        public bool ShowInHeadset => _page != Page.Playing;
        public string ScreenTitle => _page == Page.Main ? "ПАРОМЩИК" : _page == Page.Settings ? "НАСТРОЙКИ" : "ПАУЗА";
        private static string WeatherLabel => GameSettings.Windy ? "Погода: Ветреная переправа" : "Погода: Тихая ночь";
        public string HeadsetOptions
        {
            get
            {
                var options = _page switch
                {
                    Page.Main => new[] { "Начать рейс", WeatherLabel, "Настройки", "Выйти из игры" },
                    Page.Pause => new[] { "Продолжить", "Настройки", "Начать рейс заново", "Главное меню", "Выйти из игры" },
                    _ => new[]
                    {
                        $"Общая громкость  {GaugeText(GameSettings.Master)}  {Percent(GameSettings.Master)}",
                        $"Музыка  {GaugeText(GameSettings.Music)}  {Percent(GameSettings.Music)}",
                        $"Звуки мира  {GaugeText(GameSettings.Effects)}  {Percent(GameSettings.Effects)}",
                        $"Качка  {GaugeText(GameSettings.Rocking)}  {Percent(GameSettings.Rocking)}",
                        $"Вибрация (bHaptics)  {GaugeText(GameSettings.Haptics)}  {Percent(GameSettings.Haptics)}",
                        GameSettings.Muted ? "Включить звук" : "Выключить звук",
                        "По умолчанию",
                        "Назад"
                    }
                };
                options[_selected] = "<color=#FFD58E>▶  " + options[_selected] + "</color>";
                return string.Join("\n", options);
            }
        }
        public string HeadsetControls
        {
            get
            {
                if (_page == Page.Settings)
                    return "Стик ↑↓ — выбрать · ← → — изменить · Y — назад";
                string controls = "Стик ↑↓ — выбрать · Триггер — подтвердить";
                string rec = FormatRecord();
                return _page == Page.Main && !string.IsNullOrEmpty(rec) ? controls + "\n" + rec : controls;
            }
        }

        private static string FormatRecord()
        {
            if (GameSettings.BestTime < 0f) return string.Empty;
            int total = Mathf.FloorToInt(GameSettings.BestTime);
            return $"Рекорд: {total / 60}:{total % 60:00} · комфорт {GameSettings.BestComfort}% · рейсов: {GameSettings.VoyagesCompleted}";
        }

        private static string Percent(float value) => $"{Mathf.RoundToInt(value * 100)}%";
        private static string GaugeText(float value)
        {
            int filled = Mathf.RoundToInt(Mathf.Clamp01(value) * 6f);
            return new string('●', filled) + new string('○', 6 - filled);
        }

        private Texture2D _vignetteTex, _cardTex, _hintTex, _badgeCalmTex, _badgeWindTex;
        private Texture2D _normalTex, _hoverTex, _activeTex, _selectedTex, _dividerTex, _trackTex, _fillTex, _thumbTex;
        private float _fadeAlpha = 1f;

        private InputAction _navigate, _accept, _back;
        private int _selected;
        private bool _navReady = true;
        private PlatformBridge _platform;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics() { Instance = null; _startAfterReload = false; }
        private void Awake()
        {
            Instance = this;
            _platform = GetComponent<PlatformBridge>();
            GameSettings.Load();
            CreateInput();
            SetPage(_startAfterReload ? Page.Playing : Page.Main);
            _startAfterReload = false;
        }

        private void CreateInput()
        {
            _navigate = new InputAction("MenuNavigate", InputActionType.Value);
            _navigate.AddCompositeBinding("2DVector")
                .With("Up", "<Keyboard>/w")
                .With("Down", "<Keyboard>/s")
                .With("Left", "<Keyboard>/a")
                .With("Right", "<Keyboard>/d");
            _navigate.AddCompositeBinding("2DVector")
                .With("Up", "<Keyboard>/upArrow")
                .With("Down", "<Keyboard>/downArrow")
                .With("Left", "<Keyboard>/leftArrow")
                .With("Right", "<Keyboard>/rightArrow");
            _navigate.AddBinding("<Gamepad>/leftStick");
            _navigate.AddBinding("<XRController>{LeftHand}/primary2DAxis");
            _navigate.AddBinding("<XRController>{RightHand}/primary2DAxis");

            _accept = new InputAction("MenuAccept", InputActionType.Button);
            _accept.AddBinding("<Keyboard>/enter");
            _accept.AddBinding("<Keyboard>/numpadEnter");
            _accept.AddBinding("<Keyboard>/space");
            _accept.AddBinding("<Gamepad>/buttonSouth");
            _accept.AddBinding("<XRController>{RightHand}/triggerPressed");
            _accept.AddBinding("<XRController>{LeftHand}/triggerPressed");

            _back = new InputAction("MenuBack", InputActionType.Button);
            _back.AddBinding("<Keyboard>/escape");
            _back.AddBinding("<Gamepad>/start");
            _back.AddBinding("<XRController>{LeftHand}/menuButton");
            _back.AddBinding("<XRController>{RightHand}/menuButton");
            _back.AddBinding("<XRController>{LeftHand}/secondaryButton");
        }

        private void OnEnable()
        {
            _navigate.Enable();
            _accept.Enable();
            _back.Enable();
        }

        private void OnDisable()
        {
            _navigate.Disable();
            _accept.Disable();
            _back.Disable();
        }

        private void OnDestroy()
        {
            _navigate.Dispose();
            _accept.Dispose();
            _back.Dispose();
            DestroyTextures();
            _title = null;
            if (Instance != this) return;
            Instance = null;
            Time.timeScale = 1f;
            AudioListener.pause = false;
            AudioListener.volume = 1f;
        }

        private void DestroyTextures()
        {
            FerryUiArt.DestroySafely(_vignetteTex);
            FerryUiArt.DestroySafely(_cardTex);
            FerryUiArt.DestroySafely(_hintTex);
            FerryUiArt.DestroySafely(_badgeCalmTex);
            FerryUiArt.DestroySafely(_badgeWindTex);
            FerryUiArt.DestroySafely(_normalTex);
            FerryUiArt.DestroySafely(_hoverTex);
            FerryUiArt.DestroySafely(_activeTex);
            FerryUiArt.DestroySafely(_selectedTex);
            FerryUiArt.DestroySafely(_dividerTex);
            FerryUiArt.DestroySafely(_trackTex);
            FerryUiArt.DestroySafely(_fillTex);
            FerryUiArt.DestroySafely(_thumbTex);
        }

        private void Update()
        {
            if (_back.WasPressedThisFrame())
            {
                if (_page == Page.Settings) CloseSettings();
                else if (_page == Page.Playing) Pause();
                else if (_page == Page.Pause) Resume();
            }
            if (Keyboard.current != null && Keyboard.current.mKey.wasPressedThisFrame)
            {
                GameSettings.Muted = !GameSettings.Muted;
                GameSettings.Save();
            }
            AudioListener.volume = GameSettings.Muted ? 0f : GameSettings.Master;

            if (_page != Page.Playing)
            {
                _fadeAlpha = Mathf.MoveTowards(_fadeAlpha, 1f, Time.unscaledDeltaTime * 5.5f);
                UpdateNavigation();
            }
        }

        // Навигация меню без мыши: стик/стрелки - выбор, триггер/Enter - подтвердить, <- -> - слайдеры.
        private void UpdateNavigation()
        {
            Vector2 nav = _navigate.ReadValue<Vector2>();
            if (nav.magnitude < 0.5f)
            {
                _navReady = true;
            }
            else if (_navReady)
            {
                _navReady = false;
                if (Mathf.Abs(nav.y) >= Mathf.Abs(nav.x))
                {
                    MoveSelection(nav.y > 0f ? -1 : 1);
                }
                else if (_page == Page.Settings && _selected < 5)
                {
                    AdjustSetting(nav.x > 0f ? 1 : -1);
                }
            }

            if (_accept.WasPressedThisFrame())
            {
                ActivateSelected();
            }
        }

        private int SelectionCount
        {
            get
            {
                switch (_page)
                {
                    case Page.Main: return 4;
                    case Page.Pause: return 5;
                    case Page.Settings: return 8;
                    default: return 0;
                }
            }
        }

        private void MoveSelection(int delta)
        {
            int count = SelectionCount;
            if (count == 0) return;
            _selected = (_selected + delta + count) % count;
        }

        private void AdjustSetting(int direction)
        {
            const float step = 0.05f;
            switch (_selected)
            {
                case 0: GameSettings.Master = Step(GameSettings.Master, direction * step); break;
                case 1: GameSettings.Music = Step(GameSettings.Music, direction * step); break;
                case 2: GameSettings.Effects = Step(GameSettings.Effects, direction * step); break;
                case 3: GameSettings.Rocking = Step(GameSettings.Rocking, direction * step); break;
                case 4: GameSettings.Haptics = Step(GameSettings.Haptics, direction * step); break;
            }
        }

        private static float Step(float value, float delta) =>
            Mathf.Clamp01(Mathf.Round((value + delta) * 100f) / 100f);

        private void ActivateSelected()
        {
            switch (_page)
            {
                case Page.Main:
                    if (_selected == 0) StartVoyage();
                    else if (_selected == 1) { GameSettings.Windy = !GameSettings.Windy; GameSettings.Save(); }
                    else if (_selected == 2) OpenSettings();
                    else if (_selected == 3) QuitGame();
                    break;
                case Page.Pause:
                    if (_selected == 0) Resume();
                    else if (_selected == 1) OpenSettings();
                    else if (_selected == 2) Reload(true);
                    else if (_selected == 3) Reload(false);
                    else if (_selected == 4) QuitGame();
                    break;
                case Page.Settings:
                    if (_selected == 5)
                    {
                        GameSettings.Muted = !GameSettings.Muted;
                        GameSettings.Save();
                    }
                    else if (_selected == 6)
                    {
                        GameSettings.Defaults();
                        GameSettings.Save();
                    }
                    else if (_selected == 7)
                    {
                        CloseSettings();
                    }
                    break;
            }
        }

        private void SetPage(Page page)
        {
            _page = page;
            _selected = 0;
            _navReady = true;
            _fadeAlpha = 0.15f;
            Time.timeScale = page == Page.Playing ? 1f : 0f;
            AudioListener.pause = page != Page.Playing;
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
        }

        private void OpenSettings()
        {
            _returnPage = _page;
            SetPage(Page.Settings);
        }

        public void StartVoyage() => SetPage(Page.Playing);
        public void Pause() { if (_page == Page.Playing) SetPage(Page.Pause); }
        public void Resume() { if (_page == Page.Pause) SetPage(Page.Playing); }
        public static void Reload(bool startImmediately)
        {
            GameSettings.Save();
            _startAfterReload = startImmediately;
            SceneManager.LoadScene(SceneManager.GetActiveScene().buildIndex);
        }
        private void CloseSettings() { GameSettings.Save(); SetPage(_returnPage); }
        private void QuitGame() { GameSettings.Save(); Application.Quit(); }
        private void OnApplicationFocus(bool focused) { if (!focused) Pause(); }
        private void OnApplicationPause(bool paused) { if (paused) Pause(); }
        private void OnApplicationQuit() => GameSettings.Save();

        private void Styles()
        {
            if (_title != null && _cardTex != null && _normalTex != null && _dividerTex != null) return;

            _vignetteTex = FerryUiArt.MakeVignette(128,
                new Color(0.015f, 0.032f, 0.058f, 0.58f),
                new Color(0.008f, 0.016f, 0.032f, 0.92f));
            _cardTex = FerryUiArt.MakeRoundedRect(64, 16,
                FerryUiArt.CardTop, FerryUiArt.CardBottom, FerryUiArt.BrassSoft, 2, new Color(1f, 0.9f, 0.72f, 0.16f));
            _hintTex = FerryUiArt.MakeRoundedRect(48, 12,
                new Color(0.04f, 0.08f, 0.12f, 0.85f), new Color(0.025f, 0.055f, 0.09f, 0.90f),
                new Color(0.75f, 0.58f, 0.32f, 0.35f), 1, Color.clear);
            _badgeCalmTex = FerryUiArt.MakeRoundedRect(48, 12,
                new Color(0.07f, 0.14f, 0.21f, 0.92f), new Color(0.05f, 0.10f, 0.16f, 0.94f),
                new Color(0.45f, 0.68f, 0.88f, 0.65f), 1, Color.clear);
            _badgeWindTex = FerryUiArt.MakeRoundedRect(48, 12,
                new Color(0.15f, 0.12f, 0.09f, 0.92f), new Color(0.10f, 0.08f, 0.06f, 0.94f),
                FerryUiArt.Brass, 1, Color.clear);
            _normalTex = FerryUiArt.MakeRoundedRect(48, 12,
                FerryUiArt.ButtonNormalTop, FerryUiArt.ButtonNormalBottom,
                FerryUiArt.BrassSoft, 1, new Color(1f, 0.92f, 0.75f, 0.12f));
            _hoverTex = FerryUiArt.MakeRoundedRect(48, 12,
                FerryUiArt.ButtonHoverTop, FerryUiArt.ButtonHoverBottom,
                FerryUiArt.Brass, 2, new Color(1f, 0.92f, 0.75f, 0.2f));
            _activeTex = FerryUiArt.MakeRoundedRect(48, 12,
                FerryUiArt.ButtonActiveTop, FerryUiArt.ButtonActiveBottom,
                Color.white, 1, new Color(1f, 1f, 1f, 0.25f));
            _selectedTex = FerryUiArt.MakeRoundedRect(48, 12,
                new Color(0.18f, 0.26f, 0.32f, 0.98f), new Color(0.10f, 0.16f, 0.22f, 0.98f),
                FerryUiArt.GoldTitle, 2, new Color(1f, 0.92f, 0.75f, 0.24f));
            _dividerTex = FerryUiArt.MakeDivider(256, 8, FerryUiArt.Brass, FerryUiArt.GoldTitle);
            _trackTex = FerryUiArt.MakeRoundedRect(32, 8,
                FerryUiArt.TrackDark, FerryUiArt.TrackDark, FerryUiArt.BrassSoft, 1, Color.clear);
            _fillTex = FerryUiArt.MakeRoundedRect(32, 8,
                FerryUiArt.ButtonActiveTop, FerryUiArt.ButtonActiveBottom, Color.clear, 0, Color.clear);
            _thumbTex = FerryUiArt.MakeCircle(24, FerryUiArt.GoldTitle, new Color(0.12f, 0.08f, 0.03f, 1f));

            _title = new GUIStyle(GUI.skin.label) { fontSize = 42, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter };
            _title.normal.textColor = FerryUiArt.GoldTitle;

            _subtitle = new GUIStyle(GUI.skin.label) { fontSize = 15, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter };
            _subtitle.normal.textColor = new Color(0.78f, 0.85f, 0.92f, 0.9f);

            _text = new GUIStyle(GUI.skin.label) { fontSize = 18, wordWrap = true, alignment = TextAnchor.MiddleLeft };
            _text.normal.textColor = FerryUiArt.CreamText;

            _rightPct = new GUIStyle(_text) { alignment = TextAnchor.MiddleRight, fontStyle = FontStyle.Bold };
            _rightPct.normal.textColor = FerryUiArt.GoldTitle;

            _small = new GUIStyle(GUI.skin.label) { fontSize = 14, wordWrap = true, alignment = TextAnchor.MiddleCenter };
            _small.normal.textColor = FerryUiArt.MutedText;

            _cardStyle = new GUIStyle { border = new RectOffset(16, 16, 16, 16) };
            _cardStyle.normal.background = _cardTex;

            _hintStyle = new GUIStyle { border = new RectOffset(12, 12, 12, 12), padding = new RectOffset(14, 14, 10, 10) };
            _hintStyle.normal.background = _hintTex;

            _badgeStyle = new GUIStyle(GUI.skin.label)
            {
                fontSize = 14,
                fontStyle = FontStyle.Bold,
                alignment = TextAnchor.MiddleCenter,
                border = new RectOffset(12, 12, 12, 12),
                padding = new RectOffset(14, 14, 5, 5)
            };
            _badgeStyle.normal.textColor = FerryUiArt.CreamText;

            _button = new GUIStyle(GUI.skin.button)
            {
                fontSize = 20,
                fontStyle = FontStyle.Bold,
                alignment = TextAnchor.MiddleCenter,
                border = new RectOffset(12, 12, 12, 12),
                padding = new RectOffset(18, 18, 9, 9)
            };
            _button.normal.background = _normalTex;
            _button.normal.textColor = FerryUiArt.CreamText;
            _button.hover.background = _hoverTex;
            _button.hover.textColor = FerryUiArt.GoldTitle;
            _button.focused.background = _hoverTex;
            _button.focused.textColor = FerryUiArt.GoldTitle;
            _button.active.background = _activeTex;
            _button.active.textColor = new Color(0.05f, 0.08f, 0.11f, 1f);

            _buttonSelected = new GUIStyle(_button);
            _buttonSelected.normal.background = _selectedTex;
            _buttonSelected.normal.textColor = FerryUiArt.GoldTitle;

            _pauseBtn = new GUIStyle(_button) { fontSize = 20, padding = new RectOffset(14, 14, 6, 6) };

            _trackStyle = new GUIStyle { border = new RectOffset(8, 8, 8, 8) };
            _trackStyle.normal.background = _trackTex;
            _fillStyle = new GUIStyle { border = new RectOffset(8, 8, 8, 8) };
            _fillStyle.normal.background = _fillTex;

            _sliderNormalStyle = new GUIStyle { padding = new RectOffset(8, 8, 3, 3) };
            _sliderSelectedStyle = new GUIStyle { border = new RectOffset(12, 12, 12, 12), padding = new RectOffset(8, 8, 3, 3) };
            _sliderSelectedStyle.normal.background = _selectedTex;

            _sliderLabelStyle = new GUIStyle(_text) { fontSize = 17 };
            _sliderLabelStyle.normal.textColor = FerryUiArt.CreamText;
            _sliderLabelSelectedStyle = new GUIStyle(_text) { fontSize = 17 };
            _sliderLabelSelectedStyle.normal.textColor = FerryUiArt.GoldTitle;

            _missionStyle = new GUIStyle(_small) { fontSize = 16 };
            _missionStyle.normal.textColor = FerryUiArt.CreamText;

            _sliderTrackHit = new GUIStyle { fixedHeight = 22f };
            _sliderThumbHit = new GUIStyle { fixedWidth = 22f, fixedHeight = 22f };
        }

        private void OnGUI()
        {
            if (!DesktopLook.Active) return;
            Styles();
            if (_page == Page.Playing)
            {
                var playingMatrix = GUI.matrix;
                float ps = Mathf.Clamp(Mathf.Min(Screen.height / 1080f, Screen.width / 1920f), 0.40f, 1.5f);
                GUI.matrix = Matrix4x4.Scale(new Vector3(ps, ps, 1f));
                float vh = Screen.height / ps;
                if (GUI.Button(new Rect(20f, vh - 72f, 200f, 50f), "Пауза [Esc]", _pauseBtn)) Pause();
                GUI.matrix = playingMatrix;
                return;
            }

            if (Event.current.type == EventType.KeyDown &&
                (Event.current.keyCode == KeyCode.Space || Event.current.keyCode == KeyCode.Return || Event.current.keyCode == KeyCode.KeypadEnter))
            {
                Event.current.Use();
            }

            float pulse = 0.85f + 0.15f * Mathf.Sin(Time.unscaledTime * 3.8f);

            var oldMatrix = GUI.matrix;
            var oldColor = GUI.color;
            GUI.depth = -100;
            GUI.color = new Color(1f, 1f, 1f, _fadeAlpha);
            if (_vignetteTex != null)
            {
                GUI.DrawTexture(new Rect(0, 0, Screen.width, Screen.height), _vignetteTex);
            }

            float scale = Mathf.Min(Screen.width / 1280f, Screen.height / 720f);
            GUI.matrix = Matrix4x4.TRS(
                new Vector3((Screen.width - 1280f * scale) / 2f, (Screen.height - 720f * scale) / 2f),
                Quaternion.identity,
                Vector3.one * scale);

            var cardRect = new Rect(335f, 20f, 610f, 680f);
            if (Event.current.type == EventType.Repaint && _cardTex != null)
            {
                _cardStyle.Draw(cardRect, false, false, false, false);
            }

            GUILayout.BeginArea(new Rect(365f, 36f, 550f, 648f));

            Rect titleRect = GUILayoutUtility.GetRect(550f, 52f);
            FerryUiArt.DrawShadowedLabel(titleRect, ScreenTitle, _title, FerryUiArt.GoldTitle);
            GUILayout.Label(_page == Page.Main ? "НОЧНАЯ ПЕРЕПРАВА" : _page == Page.Settings ? "ЗВУК · КАЧКА · ТАКТИЛЬНОСТЬ" : "РЕЙС ОСТАНОВЛЕН", _subtitle);

            GUILayout.Space(6);
            Rect divRect = GUILayoutUtility.GetRect(550f, 8f);
            if (_dividerTex != null) GUI.DrawTexture(divRect, _dividerTex, ScaleMode.StretchToFill);
            GUILayout.Space(8);

            if (_page == Page.Settings)
            {
                GameSettings.Master = Slider("Общая громкость", GameSettings.Master, 0, pulse);
                GameSettings.Music = Slider("Музыка", GameSettings.Music, 1, pulse);
                GameSettings.Effects = Slider("Звуки мира", GameSettings.Effects, 2, pulse);
                GameSettings.Rocking = Slider("Качка от волн и ударов", GameSettings.Rocking, 3, pulse);
                GameSettings.Haptics = Slider("Вибрация (bHaptics)", GameSettings.Haptics, 4, pulse);
                GUILayout.Space(2);
                GUILayout.Label("Волны и удары о скалы плавно передаются на платформу.", _small);
                GUILayout.Space(6);
                if (Button(GameSettings.Muted ? "Звук выключен — включить [M]" : "Звук включён — выключить [M]", 5, 42f, pulse))
                {
                    GameSettings.Muted = !GameSettings.Muted;
                    GameSettings.Save();
                }
                GUILayout.BeginHorizontal();
                if (Button("По умолчанию", 6, 42f, pulse, addSpace: false, GUILayout.Width(258f)))
                {
                    GameSettings.Defaults();
                    GameSettings.Save();
                }
                GUILayout.FlexibleSpace();
                if (Button("Назад [Esc]", 7, 42f, pulse, addSpace: false, GUILayout.Width(258f))) CloseSettings();
                GUILayout.EndHorizontal();
                GUILayout.Space(7);
                GUILayout.Label("Стик / ↑↓ — выбор · ← → — изменить значение", _small);
            }
            else
            {
                if (_page == Page.Main)
                {
                    _badgeStyle.normal.background = GameSettings.Windy ? _badgeWindTex : _badgeCalmTex;
                    string badgeText = GameSettings.Windy
                        ? "≋  Ветреная переправа · усиленные волны и морось"
                        : "☾  Тихая ночь · спокойная река и светлячки";
                    GUILayout.Label(badgeText, _badgeStyle, GUILayout.Height(30));
                    GUILayout.Space(10);
                }
                else
                {
                    GUILayout.Space(6);
                }

                if (Button(_page == Page.Main ? "Начать рейс" : "Продолжить", 0, 48f, pulse)) StartVoyage();
                if (_page == Page.Main && Button(WeatherLabel, 1, 46f, pulse))
                {
                    GameSettings.Windy = !GameSettings.Windy;
                    GameSettings.Save();
                }
                if (Button("Настройки", _page == Page.Main ? 2 : 1, 46f, pulse)) OpenSettings();
                if (_page == Page.Pause)
                {
                    if (Button("Начать рейс заново", 2, 46f, pulse)) Reload(true);
                    if (Button("Главное меню", 3, 46f, pulse)) Reload(false);
                }
                if (Button("Выйти из игры", _page == Page.Pause ? 4 : 3, 46f, pulse)) QuitGame();

                GUILayout.Space(10);
                GUILayout.BeginVertical(_hintStyle);
                if (DesktopLook.Active)
                {
                    GUILayout.Label("WASD / стрелки — гребля · ПКМ + мышь — обзор\nC / 1–5 — камера · F11 — экран · M — звук", _small);
                }
                else
                {
                    GUILayout.Label("Grip / стик — гребля · триггер — выбор · B — посадка · Y — назад", _small);
                }
                GUILayout.EndVertical();

                GUILayout.Space(10);
                GUILayout.Label("Доберись до Мельницы, забери пассажиров и доставь их на Старую пристань.", _missionStyle);
                string record = _page == Page.Main ? FormatRecord() : string.Empty;
                if (!string.IsNullOrEmpty(record))
                {
                    GUILayout.Space(6);
                    GUILayout.Label(record, _small);
                }
                if (_platform != null && _platform.LabMode)
                {
                    GUILayout.Space(4);
                    GUILayout.Label(_platform.LabStatus, _small);
                }
            }
            GUILayout.EndArea();
            GUI.matrix = oldMatrix;
            GUI.color = oldColor;
        }

        private bool Button(string label, int index, float height, float pulse, bool addSpace = true, params GUILayoutOption[] options)
        {
            bool selected = _selected == index;
            GUIStyle style = selected ? _buttonSelected : _button;
            var allOptions = new GUILayoutOption[options.Length + 1];
            allOptions[0] = GUILayout.Height(height);
            for (int i = 0; i < options.Length; i++) allOptions[i + 1] = options[i];

            var prev = GUI.color;
            if (selected) GUI.color = new Color(1f, 1f, 1f, _fadeAlpha * pulse);
            string display = selected ? $"▶  {label}" : label;
            bool clicked = GUILayout.Button(display, style, allOptions);
            GUI.color = prev;
            if (addSpace) GUILayout.Space(7);
            return clicked;
        }

        private float Slider(string label, float value, int index, float pulse)
        {
            bool selected = _selected == index;
            if (selected)
            {
                GUI.color = new Color(1f, 1f, 1f, _fadeAlpha * pulse);
                GUILayout.BeginVertical(_sliderSelectedStyle);
                GUI.color = new Color(1f, 1f, 1f, _fadeAlpha);
            }
            else
            {
                GUILayout.BeginVertical(_sliderNormalStyle);
            }

            Rect topRect = GUILayoutUtility.GetRect(100f, 22f, GUILayout.ExpandWidth(true));
            GUI.Label(topRect, (selected ? "▶ " : "  ") + label, selected ? _sliderLabelSelectedStyle : _sliderLabelStyle);
            GUI.Label(topRect, Percent(value), _rightPct);

            Rect sliderRect = GUILayoutUtility.GetRect(100f, 22f, GUILayout.ExpandWidth(true));
            if (Event.current.type == EventType.Repaint && _trackTex != null && _fillTex != null && _thumbTex != null)
            {
                var trackRect = new Rect(sliderRect.x + 10f, sliderRect.y + 6f, sliderRect.width - 20f, 10f);
                _trackStyle.Draw(trackRect, false, false, false, false);
                float t = Mathf.Clamp01(value);
                if (t > 0.005f)
                {
                    float fillW = Mathf.Max(8f, trackRect.width * t);
                    _fillStyle.Draw(new Rect(trackRect.x, trackRect.y, fillW, trackRect.height), false, false, false, false);
                }
                float thumbX = trackRect.x + trackRect.width * t - 10f;
                GUI.DrawTexture(new Rect(thumbX, sliderRect.y + 1f, 20f, 20f), _thumbTex);
            }
            float newValue = GUI.HorizontalSlider(sliderRect, value, 0f, 1f, _sliderTrackHit, _sliderThumbHit);
            if (!Mathf.Approximately(newValue, value)) _selected = index;
            GUILayout.EndVertical();
            GUILayout.Space(2);
            return newValue;
        }
    }
}
