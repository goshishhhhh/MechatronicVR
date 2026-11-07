using UnityEngine;
using UnityEngine.InputSystem;

namespace Ferry.XR
{
    /// <summary>
    /// Полноэкранный режим окна игры: F11, Alt+Enter или кнопка на экране.
    /// </summary>
    public class FullscreenToggle : MonoBehaviour
    {
        [SerializeField] private Vector2Int windowedSize = new Vector2Int(1280, 720);

        private InputAction _toggle;

        private bool IsFullscreen => Screen.fullScreenMode != FullScreenMode.Windowed;

        private void Awake()
        {
            _toggle = new InputAction("ToggleFullscreen", InputActionType.Button);
            _toggle.AddBinding("<Keyboard>/f11");
            _toggle.AddCompositeBinding("OneModifier")
                .With("Modifier", "<Keyboard>/leftAlt")
                .With("Binding", "<Keyboard>/enter");

        }

        private void OnEnable()
        {
            _toggle.Enable();
        }

        private void OnDisable()
        {
            _toggle.Disable();
        }

        private void OnDestroy()
        {
            _toggle.Dispose();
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
            if (Ferry.Game.GameMenu.IsBlocking) return;
            const float w = 230f;
            const float h = 30f;
            var rect = new Rect(Screen.width - w - 12f, 54f, w, h);
            string label = IsFullscreen ? "Окно  [F11]" : "Полный экран  [F11]";
            if (GUI.Button(rect, label))
            {
                Toggle();
            }
        }
    }
}
