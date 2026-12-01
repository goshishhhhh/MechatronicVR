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
        private GUIStyle _title, _subtitle, _text, _small, _rightPct;
        private GUIStyle _button, _buttonSelected, _cardStyle;
        private GUIStyle _sliderNormalStyle, _sliderSelectedStyle, _sliderLabelStyle, _sliderLabelSelectedStyle, _sliderTrackHit, _sliderThumbHit;
        private bool _stylesReady;
        public bool ShowInHeadset => _page != Page.Playing;
        public string ScreenTitle => _page == Page.Main ? "ПАРОМЩИК" : _page == Page.Settings ? "НАСТРОЙКИ" : "ПАУЗА";
        private static string WeatherLabel => GameSettings.Windy ? "Погода: Ветер" : "Погода: Штиль";
        private static string PixelationLabel => GameSettings.Pixelation switch
        {
            0 => "Выкл",
            1 => "Мягкая",
            3 => "Сильная",
            _ => "Ретро"
        };

        public string HeadsetOptions
        {
            get
            {
                var options = _page switch
                {
                    Page.Main => new[] { "Начать рейс", WeatherLabel, "Настройки", "Выйти" },
                    Page.Pause => new[] { "Продолжить", "Настройки", "Заново", "Меню", "Выйти" },
                    _ => new[]
                    {
                        $"Громкость: {Percent(GameSettings.Master)}",
                        $"Музыка: {Percent(GameSettings.Music)}",
                        $"Звуки: {Percent(GameSettings.Effects)}",
                        $"Качка: {Percent(GameSettings.Rocking)}",
                        $"Вибрация: {Percent(GameSettings.Haptics)}",
                        $"Пикселизация: {PixelationLabel}",
                        GameSettings.Muted ? "Звук: Выкл" : "Звук: Вкл",
                        "Сброс",
                        "Назад"
                    }
                };
                options[_selected] = "<color=#EED4A2><b>|  " + options[_selected] + "</b></color>";
                return string.Join("\n", options);
            }
        }
        public string HeadsetControls
        {
            get
            {
                if (_page == Page.Settings)
                    return "Стик · Y: назад";
                string controls = "Стик · Триггер";
                string rec = FormatRecord();
                return _page == Page.Main && !string.IsNullOrEmpty(rec) ? controls + "\n" + rec : controls;
            }
        }

        private static string FormatRecord()
        {
            if (GameSettings.BestTime < 0f) return string.Empty;
            int total = Mathf.FloorToInt(GameSettings.BestTime);
            return $"Рекорд: {total / 60}:{total % 60:00} · {GameSettings.BestComfort}% · рейсов: {GameSettings.VoyagesCompleted}";
        }

        private static string Percent(float value) => $"{Mathf.RoundToInt(value * 100)}%";

        private Texture2D _vignetteTex, _scrimTex, _clearTex, _hoverTex, _activeTex, _dividerTex, _trackTex, _fillTex, _thumbTex;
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
            _stylesReady = false;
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
            FerryUiArt.DestroySafely(_scrimTex);
            FerryUiArt.DestroySafely(_clearTex);
            FerryUiArt.DestroySafely(_hoverTex);
            FerryUiArt.DestroySafely(_activeTex);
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
                else if (_page == Page.Settings && _selected <= 5)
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
                    case Page.Settings: return 9;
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
                case 5:
                    GameSettings.Pixelation = (GameSettings.Pixelation + (direction >= 0 ? 1 : 3)) % 4;
                    GameSettings.Save();
                    break;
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
                        GameSettings.Pixelation = (GameSettings.Pixelation + 1) % 4;
                        GameSettings.Save();
                    }
                    else if (_selected == 6)
                    {
                        GameSettings.Muted = !GameSettings.Muted;
                        GameSettings.Save();
                    }
                    else if (_selected == 7)
                    {
                        GameSettings.Defaults();
                        GameSettings.Save();
                    }
                    else if (_selected == 8)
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
            if (_stylesReady && _title != null && _title.font != null && _scrimTex != null && _clearTex != null && _dividerTex != null) return;

            _vignetteTex = FerryUiArt.MakeVignette(64,
                new Color(0.015f, 0.032f, 0.058f, 0.48f),
                new Color(0.008f, 0.016f, 0.032f, 0.88f));
            _scrimTex = FerryUiArt.MakeRoundedRect(16, 2,
                new Color(0.02f, 0.04f, 0.07f, 0.56f), new Color(0.015f, 0.03f, 0.055f, 0.62f),
                new Color(0.75f, 0.58f, 0.32f, 0.24f), 1, Color.clear);
            _clearTex = FerryUiArt.MakeSolid(Color.clear);
            _hoverTex = FerryUiArt.MakeSolid(new Color(0.12f, 0.19f, 0.25f, 0.42f));
            _activeTex = FerryUiArt.MakeSolid(new Color(0.75f, 0.58f, 0.32f, 0.32f));
            _dividerTex = FerryUiArt.MakeDivider(64, 1, new Color(0.75f, 0.58f, 0.32f, 0.45f), FerryUiArt.GoldTitle);
            _trackTex = FerryUiArt.MakeSolid(new Color(0.18f, 0.24f, 0.32f, 0.72f));
            _fillTex = FerryUiArt.MakeSolid(FerryUiArt.GoldTitle);
            _thumbTex = FerryUiArt.MakeSolid(FerryUiArt.GoldTitle);

            Font uiFont = FerryUiArt.GetUiFont();
            _title = new GUIStyle(GUI.skin.label) { font = uiFont, fontSize = 20, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter };
            _title.normal.textColor = Color.white;

            _subtitle = new GUIStyle(GUI.skin.label) { font = uiFont, fontSize = 8, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter };
            _subtitle.normal.textColor = new Color(0.74f, 0.80f, 0.86f, 0.85f);

            _text = new GUIStyle(GUI.skin.label) { font = uiFont, fontSize = 10, wordWrap = true, alignment = TextAnchor.MiddleLeft };
            _text.normal.textColor = FerryUiArt.CreamText;

            _rightPct = new GUIStyle(_text) { alignment = TextAnchor.MiddleRight, fontStyle = FontStyle.Bold, fontSize = 9 };
            _rightPct.normal.textColor = FerryUiArt.GoldTitle;

            _small = new GUIStyle(GUI.skin.label) { font = uiFont, fontSize = 8, wordWrap = true, alignment = TextAnchor.MiddleCenter };
            _small.normal.textColor = FerryUiArt.MutedText;

            _cardStyle = new GUIStyle { border = new RectOffset(4, 4, 4, 4) };
            _cardStyle.normal.background = _scrimTex;

            _button = new GUIStyle(GUI.skin.button)
            {
                font = uiFont,
                fontSize = 11,
                fontStyle = FontStyle.Bold,
                alignment = TextAnchor.MiddleCenter,
                border = new RectOffset(0, 0, 0, 0),
                padding = new RectOffset(6, 6, 3, 3)
            };
            _button.normal.background = _clearTex;
            _button.normal.textColor = FerryUiArt.CreamText;
            _button.hover.background = _hoverTex;
            _button.hover.textColor = FerryUiArt.GoldTitle;
            _button.focused.background = _hoverTex;
            _button.focused.textColor = FerryUiArt.GoldTitle;
            _button.active.background = _activeTex;
            _button.active.textColor = FerryUiArt.GoldTitle;

            _buttonSelected = new GUIStyle(_button);
            _buttonSelected.normal.background = _hoverTex;
            _buttonSelected.normal.textColor = FerryUiArt.GoldTitle;

            _sliderNormalStyle = new GUIStyle { padding = new RectOffset(4, 4, 1, 1) };
            _sliderSelectedStyle = new GUIStyle { padding = new RectOffset(4, 4, 1, 1) };
            _sliderSelectedStyle.normal.background = _hoverTex;

            _sliderLabelStyle = new GUIStyle(_text) { fontSize = 9 };
            _sliderLabelStyle.normal.textColor = FerryUiArt.CreamText;
            _sliderLabelSelectedStyle = new GUIStyle(_text) { fontSize = 9, fontStyle = FontStyle.Bold };
            _sliderLabelSelectedStyle.normal.textColor = FerryUiArt.GoldTitle;

            _sliderTrackHit = new GUIStyle { fixedHeight = 11f };
            _sliderThumbHit = new GUIStyle { fixedWidth = 8f, fixedHeight = 8f };
            _stylesReady = true;
        }

        private void OnGUI()
        {
            if (!DesktopLook.Active || _page == Page.Playing) return;
            Styles();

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

            // Virtual 640x360 retro canvas scaled uniformly to screen.
            float scale = Mathf.Min(Screen.width / 640f, Screen.height / 360f);
            GUI.matrix = Matrix4x4.TRS(
                new Vector3((Screen.width - 640f * scale) * 0.5f, (Screen.height - 360f * scale) * 0.5f),
                Quaternion.identity,
                Vector3.one * scale);

            if (_page == Page.Settings)
            {
                var scrimRect = new Rect(185f, 16f, 270f, 328f);
                if (Event.current.type == EventType.Repaint && _scrimTex != null)
                {
                    _cardStyle.Draw(scrimRect, false, false, false, false);
                }
                GUILayout.BeginArea(new Rect(200f, 24f, 240f, 312f));
            }
            else
            {
                GUILayout.BeginArea(new Rect(195f, 68f, 250f, 232f));
            }

            float areaW = _page == Page.Settings ? 240f : 250f;
            Rect titleRect = GUILayoutUtility.GetRect(areaW, 25f);
            FerryUiArt.DrawShadowedLabel(titleRect, ScreenTitle, _title, FerryUiArt.GoldTitle);
            GUILayout.Label(_page == Page.Main ? "НОЧНАЯ ПЕРЕПРАВА" : _page == Page.Settings ? "ЗВУК · КАЧКА · ПИКСЕЛИ" : "РЕЙС ОСТАНОВЛЕН", _subtitle);

            GUILayout.Space(4);
            Rect divRect = GUILayoutUtility.GetRect(areaW, 1f);
            if (_dividerTex != null) GUI.DrawTexture(divRect, _dividerTex, ScaleMode.StretchToFill);
            GUILayout.Space(10);

            if (_page == Page.Settings)
            {
                GameSettings.Master = Slider("Громкость", GameSettings.Master, 0, pulse);
                GameSettings.Music = Slider("Музыка", GameSettings.Music, 1, pulse);
                GameSettings.Effects = Slider("Звуки", GameSettings.Effects, 2, pulse);
                GameSettings.Rocking = Slider("Качка", GameSettings.Rocking, 3, pulse);
                GameSettings.Haptics = Slider("Вибрация", GameSettings.Haptics, 4, pulse);
                GUILayout.Space(3);
                if (Button($"Пикселизация: {PixelationLabel}", 5, 20f, pulse, addSpace: true))
                {
                    GameSettings.Pixelation = (GameSettings.Pixelation + 1) % 4;
                    GameSettings.Save();
                }
                if (Button(GameSettings.Muted ? "Звук: Выкл" : "Звук: Вкл", 6, 20f, pulse))
                {
                    GameSettings.Muted = !GameSettings.Muted;
                    GameSettings.Save();
                }
                GUILayout.BeginHorizontal();
                if (Button("Сброс", 7, 20f, pulse, addSpace: false, GUILayout.Width(116f)))
                {
                    GameSettings.Defaults();
                    GameSettings.Save();
                }
                GUILayout.FlexibleSpace();
                if (Button("Назад", 8, 20f, pulse, addSpace: false, GUILayout.Width(116f))) CloseSettings();
                GUILayout.EndHorizontal();
            }
            else
            {
                if (Button(_page == Page.Main ? "Начать рейс" : "Продолжить", 0, 22f, pulse)) StartVoyage();
                if (_page == Page.Main && Button(WeatherLabel, 1, 21f, pulse))
                {
                    GameSettings.Windy = !GameSettings.Windy;
                    GameSettings.Save();
                }
                if (Button("Настройки", _page == Page.Main ? 2 : 1, 21f, pulse)) OpenSettings();
                if (_page == Page.Pause)
                {
                    if (Button("Заново", 2, 21f, pulse)) Reload(true);
                    if (Button("Меню", 3, 21f, pulse)) Reload(false);
                }
                if (Button("Выйти", _page == Page.Pause ? 4 : 3, 21f, pulse)) QuitGame();

                string record = _page == Page.Main ? FormatRecord() : string.Empty;
                if (!string.IsNullOrEmpty(record))
                {
                    GUILayout.Space(8);
                    GUILayout.Label(record, _small);
                }
                if (_platform != null && _platform.LabMode)
                {
                    GUILayout.Space(2);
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

            string text = selected ? "|  " + label : label;
            var prev = GUI.color;
            if (selected) GUI.color = new Color(1f, 1f, 1f, _fadeAlpha * pulse);
            bool clicked = GUILayout.Button(text, style, allOptions);
            GUI.color = prev;
            if (addSpace) GUILayout.Space(3);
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

            Rect topRect = GUILayoutUtility.GetRect(50f, 11f, GUILayout.ExpandWidth(true));
            GUI.Label(topRect, selected ? "|  " + label : label, selected ? _sliderLabelSelectedStyle : _sliderLabelStyle);
            GUI.Label(topRect, Percent(value), _rightPct);

            Rect sliderRect = GUILayoutUtility.GetRect(50f, 11f, GUILayout.ExpandWidth(true));
            if (Event.current.type == EventType.Repaint && _trackTex != null && _fillTex != null && _thumbTex != null)
            {
                var trackRect = new Rect(sliderRect.x + 3f, sliderRect.y + 4.5f, sliderRect.width - 6f, 2f);
                GUI.DrawTexture(trackRect, _trackTex);
                float t = Mathf.Clamp01(value);
                if (t > 0.005f)
                {
                    float fillW = Mathf.Max(2f, trackRect.width * t);
                    GUI.DrawTexture(new Rect(trackRect.x, trackRect.y, fillW, trackRect.height), _fillTex);
                }
                float thumbX = trackRect.x + trackRect.width * t - 3f;
                GUI.DrawTexture(new Rect(thumbX, sliderRect.y + 2.5f, 6f, 6f), _thumbTex);
            }
            float newValue = GUI.HorizontalSlider(sliderRect, value, 0f, 1f, _sliderTrackHit, _sliderThumbHit);
            if (!Mathf.Approximately(newValue, value)) _selected = index;
            GUILayout.EndVertical();
            GUILayout.Space(2);
            return newValue;
        }
    }
}
