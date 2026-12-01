using UnityEngine;
using UnityEngine.InputSystem;

namespace Ferry.XR
{
    // Переключение полноэкранного режима окна по F11 или Alt+Enter.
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

        private void OnEnable() => _toggle.Enable();

        private void OnDisable() => _toggle.Disable();

        private void OnDestroy() => _toggle.Dispose();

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
    }
}
