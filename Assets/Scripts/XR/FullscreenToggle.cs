using Ferry.Game;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Ferry.XR
{
    // Полноэкранный режим окна игры: F11, Alt+Enter или кнопка на экране.
    public class FullscreenToggle : MonoBehaviour
    {
        [SerializeField] private Vector2Int windowedSize = new Vector2Int(1280, 720);

        private InputAction _toggle;
        private GUIStyle _pillBtn;
        private Texture2D _btnNormal, _btnHover, _btnActive;

        private bool IsFullscreen => Screen.fullScreenMode != FullScreenMode.Windowed;

        private void Awake()
        {
            _toggle = new InputAction("ToggleFullscreen", InputActionType.Button);
            _toggle.AddBinding("<Keyboard>/f11");
            _toggle.AddCompositeBinding("OneModifier")
                .With("Modifier", "<Keyboard>/leftAlt")
                .With("Binding", "<Keyboard>/enter");
        }

        private void OnEnable() => _toggle.Enable();

        private void OnDisable() => _toggle.Disable();

        private void OnDestroy()
        {
            _toggle.Dispose();
            FerryUiArt.DestroySafely(_btnNormal);
            FerryUiArt.DestroySafely(_btnHover);
            FerryUiArt.DestroySafely(_btnActive);
        }

        private void EnsureStyles()
        {
            if (_pillBtn != null && _btnNormal != null) return;
            _btnNormal = FerryUiArt.MakeRoundedRect(48, 12,
                FerryUiArt.CardTop, FerryUiArt.CardBottom, FerryUiArt.BrassSoft, 1, Color.clear);
            _btnHover = FerryUiArt.MakeRoundedRect(48, 12,
                FerryUiArt.ButtonHoverTop, FerryUiArt.ButtonHoverBottom, FerryUiArt.Brass, 2, Color.clear);
            _btnActive = FerryUiArt.MakeRoundedRect(48, 12,
                FerryUiArt.ButtonActiveTop, FerryUiArt.ButtonActiveBottom, Color.white, 1, Color.clear);

            _pillBtn = new GUIStyle(GUI.skin.button)
            {
                fontSize = 18,
                fontStyle = FontStyle.Bold,
                alignment = TextAnchor.MiddleCenter,
                border = new RectOffset(12, 12, 12, 12),
                padding = new RectOffset(12, 12, 5, 5)
            };
            _pillBtn.normal.background = _btnNormal;
            _pillBtn.normal.textColor = FerryUiArt.CreamText;
            _pillBtn.hover.background = _btnHover;
            _pillBtn.hover.textColor = FerryUiArt.GoldTitle;
            _pillBtn.active.background = _btnActive;
            _pillBtn.active.textColor = new Color(0.05f, 0.08f, 0.11f);
        }

        private void Update()
        {
            if (_toggle.WasPressedThisFrame())
            {
                Toggle();
            }
        }

        public void Toggle() => SetFullscreen(!IsFullscreen);

        private void SetFullscreen(bool fullscreen)
        {
            if (fullscreen)
            {
                Resolution native = Screen.currentResolution;
                Screen.SetResolution(native.width, native.height, FullScreenMode.FullScreenWindow);
            }
            else
            {
                Screen.SetResolution(windowedSize.x, windowedSize.y, FullScreenMode.Windowed);
            }
        }

        private void OnGUI()
        {
            if (GameMenu.IsBlocking || !DesktopLook.Active) return;
            EnsureStyles();
            var saved = GUI.matrix;
            float s = Mathf.Clamp(Mathf.Min(Screen.height / 1080f, Screen.width / 1920f), 0.40f, 1.5f);
            GUI.matrix = Matrix4x4.Scale(new Vector3(s, s, 1f));
            float vw = Screen.width / s;

            const float w = 320f;
            const float h = 42f;
            var rect = new Rect(vw - w - 20f, 74f, w, h);
            string label = IsFullscreen ? "Окно  [F11]" : "Полный экран  [F11]";
            if (GUI.Button(rect, label, _pillBtn))
            {
                Toggle();
            }

            GUI.matrix = saved;
        }
    }
}
