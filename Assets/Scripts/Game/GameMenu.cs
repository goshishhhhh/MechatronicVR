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
        private GUIStyle _slider, _thumb;
        private Texture2D _normal, _hover, _gold, _track;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics() { Instance = null; _startAfterReload = false; }
        private void Awake()
        {
            Instance = this;
            GameSettings.Load();
            SetPage(_startAfterReload ? Page.Playing : Page.Main);
            _startAfterReload = false;
        }
        private void Update()
        {
            var keyboard = Keyboard.current;
            if ((keyboard != null && keyboard.escapeKey.wasPressedThisFrame) ||
                (Gamepad.current != null && Gamepad.current.startButton.wasPressedThisFrame))
            {
                if (_page == Page.Settings) CloseSettings();
                else if (_page == Page.Playing) Pause();
                else if (_page == Page.Pause) Resume();
            }
            if (keyboard != null && keyboard.mKey.wasPressedThisFrame)
            {
                GameSettings.Muted = !GameSettings.Muted;
                GameSettings.Save();
            }
            AudioListener.volume = GameSettings.Muted ? 0f : GameSettings.Master;
        }
        private void SetPage(Page page)
        {
            _page = page;
            Time.timeScale = page == Page.Playing ? 1f : 0f;
            AudioListener.pause = page != Page.Playing;
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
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
        private void OnApplicationFocus(bool focused) { if (!focused) Pause(); }
        private void OnApplicationQuit() => GameSettings.Save();
        private void OnDestroy()
        {
            Destroy(_normal); Destroy(_hover); Destroy(_gold); Destroy(_track);
            if (Instance != this) return;
            Instance = null;
            Time.timeScale = 1f;
            AudioListener.pause = false;
            AudioListener.volume = 1f;
        }
        private void Styles()
        {
            if (_title != null) return;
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
            Styles();
            if (_page == Page.Playing)
            {
                if (GUI.Button(new Rect(12, Screen.height - 46, 145, 34), "Пауза [Esc]")) Pause();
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
            GUILayout.BeginArea(new Rect(360, 35, 560, 660));
            GUILayout.Label(_page == Page.Main ? "ПАРОМЩИК" : _page == Page.Settings ? "Настройки" : "Пауза", _title, GUILayout.Height(65));
            GUILayout.Label(_page == Page.Main ? "Ночная переправа" : "Рейс остановлен", _text);
            GUILayout.Space(25);
            if (_page == Page.Settings)
            {
                GameSettings.Master = Slider("Общая громкость", GameSettings.Master);
                GameSettings.Music = Slider("Музыка", GameSettings.Music);
                GameSettings.Effects = Slider("Звуки мира", GameSettings.Effects);
                GameSettings.Rocking = Slider("Качка от волн и ударов", GameSettings.Rocking);
                GUILayout.Label("Баланс пассажиров сохраняется при любой силе качки.", _small);
                if (Button(GameSettings.Muted ? "Звук выключен — включить [M]" : "Звук включён — выключить [M]"))
                    GameSettings.Muted = !GameSettings.Muted;
                if (Button("По умолчанию")) GameSettings.Defaults();
                if (Button("Назад [Esc]")) CloseSettings();
            }
            else
            {
                if (Button(_page == Page.Main ? "Начать рейс" : "Продолжить")) StartVoyage();
                if (Button("Настройки")) { _returnPage = _page; SetPage(Page.Settings); }
                if (_page == Page.Pause)
                {
                    if (Button("Начать рейс заново")) Reload(true);
                    if (Button("Главное меню")) Reload(false);
                }
                if (Button("Выйти из игры")) { GameSettings.Save(); Application.Quit(); }
                GUILayout.Space(25);
                GUILayout.Label("WASD / стрелки — движение • Q / E — баланс\nПКМ + мышь — осмотр • C / 1–5 — камера\nEsc — пауза • F11 — полный экран • M — звук", _small);
                GUILayout.Space(14);
                GUILayout.Label("Доберись до Мельницы, забери пассажиров\nи доставь их на Старую пристань.", _text);
            }
            GUILayout.EndArea();
            GUI.matrix = oldMatrix;
            GUI.color = oldColor;
        }
        private bool Button(string label)
        {
            bool clicked = GUILayout.Button(label, _button, GUILayout.Height(48));
            GUILayout.Space(8);
            return clicked;
        }
        private float Slider(string label, float value)
        {
            GUILayout.Label($"{label} — {Mathf.RoundToInt(value * 100)}%", _text);
            value = GUILayout.HorizontalSlider(value, 0f, 1f, _slider, _thumb, GUILayout.Height(24));
            GUILayout.Space(5);
            return value;
        }
    }
}
