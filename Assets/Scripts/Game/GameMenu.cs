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
        private GUIStyle _title, _text, _button, _small;
        public bool ShowInHeadset => _page != Page.Playing;
        public string ScreenTitle => _page == Page.Main ? "ПАРОМЩИК" : _page == Page.Settings ? "Настройки" : "Пауза";
        public string HeadsetOptions
        {
            get
            {
                var options = _page switch
                {
                    Page.Main => new[] { "Начать рейс", "Настройки", "Выйти из игры" },
                    Page.Pause => new[] { "Продолжить", "Настройки", "Начать рейс заново", "Главное меню", "Выйти из игры" },
                    _ => new[]
                    {
                        $"Общая громкость · {Percent(GameSettings.Master)}",
                        $"Музыка · {Percent(GameSettings.Music)}",
                        $"Звуки мира · {Percent(GameSettings.Effects)}",
                        $"Качка · {Percent(GameSettings.Rocking)}",
                        $"Вибрация (bHaptics) · {Percent(GameSettings.Haptics)}",
                        GameSettings.Muted ? "Включить звук" : "Выключить звук",
                        "По умолчанию",
                        "Назад"
                    }
                };
                options[_selected] = "<color=#FFD089>▶  " + options[_selected] + "</color>";
                return string.Join("\n", options);
            }
        }
        public string HeadsetControls => _page == Page.Settings
            ? "Стик ↑↓ — выбрать, ← → — изменить · Y — назад"
            : "Стик ↑↓ — выбрать · Триггер — подтвердить";

        private static string Percent(float value) => $"{Mathf.RoundToInt(value * 100)}%";
        private GUIStyle _slider, _thumb;
        private Texture2D _normal, _hover, _gold, _track;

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
            Destroy(_normal); Destroy(_hover); Destroy(_gold); Destroy(_track);
            _title = null;
            if (Instance != this) return;
            Instance = null;
            Time.timeScale = 1f;
            AudioListener.pause = false;
            AudioListener.volume = 1f;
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
                UpdateNavigation();
            }
        }

        /// <summary>Навигация меню без мыши: стик/стрелки — выбор, триггер/Enter — подтвердить, ← → — слайдеры.</summary>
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
                    case Page.Main: return 3;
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
                    else if (_selected == 1) OpenSettings();
                    else if (_selected == 2) QuitGame();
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
            if (_title != null && _gold != null && _normal != null) return;
            _title = new GUIStyle(GUI.skin.label) { fontSize = 42, alignment = TextAnchor.MiddleCenter };
            _title.normal.textColor = new Color(1f, .83f, .53f);
            _text = new GUIStyle(GUI.skin.label) { fontSize = 19, wordWrap = true, alignment = TextAnchor.MiddleCenter };
            _small = new GUIStyle(_text) { fontSize = 15 };
            _button = new GUIStyle(GUI.skin.button) { fontSize = 21, padding = new RectOffset(16, 16, 10, 10) };
            _normal = Pixel(new Color(.10f, .17f, .23f));
            _hover = Pixel(new Color(.19f, .29f, .36f));
            _gold = Pixel(new Color(1f, .73f, .37f));
            _track = Pixel(new Color(.28f, .38f, .45f));
            _button.normal.background = _normal;
            _button.hover.background = _hover;
            _button.active.background = _gold;
            _button.active.textColor = new Color(.04f, .07f, .10f);
            _button.focused.background = _hover;
            _slider = new GUIStyle(GUI.skin.horizontalSlider) { fixedHeight = 8, margin = new RectOffset(0, 0, 8, 8) };
            _slider.normal.background = _track;
            _thumb = new GUIStyle(GUI.skin.horizontalSliderThumb) { fixedWidth = 18, fixedHeight = 22 };
            _thumb.normal.background = _thumb.hover.background = _thumb.active.background = _gold;
        }
        private static Texture2D Pixel(Color color)
        {
            var texture = new Texture2D(1, 1);
            texture.SetPixel(0, 0, color); texture.Apply();
            return texture;
        }
        private void OnGUI()
        {
            if (!DesktopLook.Active) return;
            Styles();
            if (_page == Page.Playing)
            {
                string pause = DesktopLook.Active ? "Пауза [Esc]" : "Пауза [Y]";
                if (GUI.Button(new Rect(12, Screen.height - 46, 145, 34), pause)) Pause();
                return;
            }
            var oldMatrix = GUI.matrix;
            var oldColor = GUI.color;
            GUI.depth = -100;
            GUI.color = new Color(.015f, .035f, .065f, .93f);
            GUI.DrawTexture(new Rect(0, 0, Screen.width, Screen.height), Texture2D.whiteTexture);
            GUI.color = Color.white;
            float scale = Mathf.Min(Screen.width / 1280f, Screen.height / 720f);
            GUI.matrix = Matrix4x4.TRS(new Vector3((Screen.width - 1280f * scale) / 2f, (Screen.height - 720f * scale) / 2f), Quaternion.identity, Vector3.one * scale);
            GUILayout.BeginArea(new Rect(360, 25, 560, 675));
            GUILayout.Label(ScreenTitle, _title, GUILayout.Height(65));
            GUILayout.Label(_page == Page.Main ? "Ночная переправа" : "Рейс остановлен", _text);
            GUILayout.Space(16);
            if (_page == Page.Settings)
            {
                GameSettings.Master = Slider("Общая громкость", GameSettings.Master, 0);
                GameSettings.Music = Slider("Музыка", GameSettings.Music, 1);
                GameSettings.Effects = Slider("Звуки мира", GameSettings.Effects, 2);
                GameSettings.Rocking = Slider("Качка от волн и ударов", GameSettings.Rocking, 3);
                GameSettings.Haptics = Slider("Вибрация (bHaptics)", GameSettings.Haptics, 4);
                GUILayout.Label("Баланс пассажиров сохраняется при любой силе качки.", _small);
                if (Button(GameSettings.Muted ? "Звук выключен — включить [M]" : "Звук включён — выключить [M]", 5))
                    GameSettings.Muted = !GameSettings.Muted;
                if (Button("По умолчанию", 6)) GameSettings.Defaults();
                if (Button("Назад [Esc]", 7)) CloseSettings();
                GUILayout.Space(4);
                GUILayout.Label("Стик / ↑↓ — выбор · ← → — изменить", _small);
            }
            else
            {
                if (Button(_page == Page.Main ? "Начать рейс" : "Продолжить", 0)) StartVoyage();
                if (Button("Настройки", 1)) OpenSettings();
                if (_page == Page.Pause)
                {
                    if (Button("Начать рейс заново", 2)) Reload(true);
                    if (Button("Главное меню", 3)) Reload(false);
                }
                if (Button("Выйти из игры", _page == Page.Pause ? 4 : 2)) QuitGame();
                GUILayout.Space(18);
                if (DesktopLook.Active)
                {
                    GUILayout.Label("WASD / стрелки — движение • Q / E — баланс\nПКМ + мышь — осмотр • C / 1–5 — камера\nEsc — пауза • F11 — полный экран • M — звук", _small);
                }
                else
                {
                    GUILayout.Label("Стик — выбор • триггер — подтвердить\nY / меню — назад • M — звук", _small);
                }
                GUILayout.Space(14);
                GUILayout.Label("Доберись до Мельницы, забери пассажиров\nи доставь их на Старую пристань.", _text);
                if (_platform != null && _platform.LabMode)
                    GUILayout.Label(_platform.LabStatus, _small);
            }
            GUILayout.EndArea();
            GUI.matrix = oldMatrix;
            GUI.color = oldColor;
        }
        private bool Button(string label, int index)
        {
            bool clicked = GUILayout.Button(label, _button, GUILayout.Height(48));
            if (_selected == index) Highlight(GUILayoutUtility.GetLastRect());
            GUILayout.Space(8);
            return clicked;
        }
        private float Slider(string label, float value, int index)
        {
            bool selected = _selected == index;
            if (selected) GUI.color = new Color(1f, .83f, .53f);
            GUILayout.Label($"{(selected ? "▶" : "  ")} {label} — {Mathf.RoundToInt(value * 100)}%", _text);
            GUI.color = Color.white;
            value = GUILayout.HorizontalSlider(value, 0f, 1f, _slider, _thumb, GUILayout.Height(24));
            if (selected) Highlight(GUILayoutUtility.GetLastRect());
            GUILayout.Space(5);
            return value;
        }
        private void Highlight(Rect r)
        {
            if (_gold == null) return;
            var old = GUI.color;
            GUI.color = new Color(1f, .73f, .37f, .95f);
            GUI.DrawTexture(new Rect(r.x - 3, r.y - 3, r.width + 6, 3), _gold);
            GUI.DrawTexture(new Rect(r.x - 3, r.yMax, r.width + 6, 3), _gold);
            GUI.DrawTexture(new Rect(r.x - 3, r.y - 3, 3, r.height + 6), _gold);
            GUI.DrawTexture(new Rect(r.xMax, r.y - 3, 3, r.height + 6), _gold);
            GUI.color = old;
        }
    }
}
