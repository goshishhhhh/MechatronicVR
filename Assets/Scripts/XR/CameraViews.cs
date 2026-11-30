using Ferry.Boat;
using Ferry.Game;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering.Universal;

namespace Ferry.XR
{
    /// <summary>
    /// Смена ракурсов для теста без шлема: от первого лица, сзади, сбоку, сверху и свободный облёт.
    /// Переключение: кнопка на экране, клавиша C, цифры 1–5, кнопка Y геймпада.
    /// В шлеме компонент отключается: чужой ракурс в VR вызывает укачивание.
    /// </summary>
    public class CameraViews : MonoBehaviour
    {
        private enum View { Seat, Chase, Side, Top, Orbit }

        /// <summary>True, когда активна не камера гребца, а внешний ракурс.</summary>
        public static bool ObserverActive { get; private set; }

        private static readonly string[] Names =
        {
            "От первого лица", "Сзади", "Сбоку", "Сверху", "Свободный"
        };

        [SerializeField] private BoatMotion boat;
        [SerializeField] private Camera seatCamera;
        [SerializeField, Min(0.1f)] private float followSharpness = 5f;

        private Camera _observer;
        private AudioListener _seatListener;
        private AudioListener _observerListener;
        private View _view = View.Seat;
        private InputAction _cycle;
        private InputAction _orbitDelta;
        private InputAction _orbitHold;
        private InputAction _zoom;
        private InputAction[] _direct;

        private float _orbitYaw = 200f;
        private float _orbitPitch = 22f;
        private float _orbitDistance = 7f;
        private float _heading;

        private GUIStyle _pillBtn, _hintStyle;
        private Texture2D _btnNormal, _btnHover, _btnActive, _hintTex;

        private void Start()
        {
            ObserverActive = false;
            if (!DesktopLook.Active || boat == null || seatCamera == null)
            {
                enabled = false;
                return;
            }

            _seatListener = seatCamera.GetComponent<AudioListener>();

            var go = new GameObject("ObserverCamera");
            _observer = go.AddComponent<Camera>();
            _observer.fieldOfView = 60f;
            _observer.nearClipPlane = 0.1f;
            _observer.farClipPlane = 400f;
            _observer.clearFlags = CameraClearFlags.Skybox;
            var camData = go.AddComponent<UniversalAdditionalCameraData>();
            camData.renderPostProcessing = true;
            camData.antialiasing = AntialiasingMode.None;
            _observerListener = go.AddComponent<AudioListener>();
            _observerListener.enabled = false;
            _observer.enabled = false;

            _heading = boat.Heading.eulerAngles.y;

            _cycle = new InputAction("CycleView", InputActionType.Button);
            _cycle.AddBinding("<Keyboard>/c");
            _cycle.AddBinding("<Gamepad>/buttonNorth");
            _cycle.Enable();

            _orbitDelta = new InputAction("OrbitDelta", InputActionType.Value, "<Mouse>/delta");
            _orbitHold = new InputAction("OrbitHold", InputActionType.Button, "<Mouse>/rightButton");
            _zoom = new InputAction("Zoom", InputActionType.Value, "<Mouse>/scroll/y");
            _orbitDelta.Enable();
            _orbitHold.Enable();
            _zoom.Enable();

            var keys = new[] { "1", "2", "3", "4", "5" };
            _direct = new InputAction[keys.Length];
            for (int i = 0; i < keys.Length; i++)
            {
                _direct[i] = new InputAction("View" + keys[i], InputActionType.Button, "<Keyboard>/" + keys[i]);
                _direct[i].Enable();
            }
        }

        private void OnDestroy()
        {
            _cycle?.Dispose();
            _orbitDelta?.Dispose();
            _orbitHold?.Dispose();
            _zoom?.Dispose();
            if (_direct != null)
            {
                foreach (var a in _direct)
                {
                    a.Dispose();
                }
            }
            FerryUiArt.DestroySafely(_btnNormal);
            FerryUiArt.DestroySafely(_btnHover);
            FerryUiArt.DestroySafely(_btnActive);
            FerryUiArt.DestroySafely(_hintTex);
        }

        private void Update()
        {
            if (Ferry.Game.GameMenu.IsBlocking) return;
            if (_cycle.WasPressedThisFrame())
            {
                SetView((View)(((int)_view + 1) % Names.Length));
            }

            for (int i = 0; i < _direct.Length; i++)
            {
                if (_direct[i].WasPressedThisFrame())
                {
                    SetView((View)i);
                }
            }

            if (_view == View.Orbit)
            {
                if (_orbitHold.IsPressed())
                {
                    Vector2 d = _orbitDelta.ReadValue<Vector2>() * 0.2f;
                    _orbitYaw += d.x;
                    _orbitPitch = Mathf.Clamp(_orbitPitch - d.y, -5f, 85f);
                }

                float scroll = _zoom.ReadValue<float>();
                if (Mathf.Abs(scroll) > 0.01f)
                {
                    _orbitDistance = Mathf.Clamp(_orbitDistance - Mathf.Sign(scroll) * 0.8f, 2.5f, 30f);
                }
            }
        }

        private void LateUpdate()
        {
            if (_view == View.Seat)
            {
                return;
            }

            float targetHeading = boat.Heading.eulerAngles.y;
            _heading = Mathf.LerpAngle(_heading, targetHeading, 1f - Mathf.Exp(-followSharpness * 0.4f * Time.deltaTime));
            Quaternion heading = Quaternion.Euler(0f, _heading, 0f);

            Vector3 focus = boat.transform.position + Vector3.up * 0.6f;
            Vector3 position;
            switch (_view)
            {
                case View.Chase:
                    position = focus + heading * new Vector3(0f, 2.2f, -6.5f);
                    break;
                case View.Side:
                    position = focus + heading * new Vector3(7f, 1.6f, 0f);
                    break;
                case View.Top:
                    position = focus + new Vector3(0f, 16f, 0f);
                    break;
                default:
                    position = focus + Quaternion.Euler(_orbitPitch, _orbitYaw, 0f) * new Vector3(0f, 0f, -_orbitDistance);
                    break;
            }

            position.y = Mathf.Max(position.y, 0.6f);
            Transform t = _observer.transform;
            t.position = Vector3.Lerp(t.position, position, 1f - Mathf.Exp(-followSharpness * Time.deltaTime));

            Vector3 up = _view == View.Top ? heading * Vector3.forward : Vector3.up;
            t.rotation = Quaternion.LookRotation(focus - t.position, up);
        }

        private void SetView(View view)
        {
            _view = view;
            bool seat = view == View.Seat;
            ObserverActive = !seat;
            seatCamera.enabled = seat;
            if (_seatListener != null)
            {
                _seatListener.enabled = seat;
            }

            _observer.enabled = !seat;
            _observerListener.enabled = !seat;

            if (!seat)
            {
                // Камера сразу встаёт на место, без пролёта через всю сцену.
                _heading = boat.Heading.eulerAngles.y;
                _observer.transform.position = boat.transform.position + Vector3.up * 3f;
            }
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
            _hintTex = FerryUiArt.MakeRoundedRect(48, 10,
                FerryUiArt.CardTop, FerryUiArt.CardBottom, FerryUiArt.BrassSoft, 1, Color.clear);

            _pillBtn = new GUIStyle(GUI.skin.button)
            {
                fontSize = 18,
                fontStyle = FontStyle.Bold,
                alignment = TextAnchor.MiddleCenter,
                border = new RectOffset(12, 12, 12, 12),
                padding = new RectOffset(14, 14, 6, 6)
            };
            _pillBtn.normal.background = _btnNormal;
            _pillBtn.normal.textColor = FerryUiArt.CreamText;
            _pillBtn.hover.background = _btnHover;
            _pillBtn.hover.textColor = FerryUiArt.GoldTitle;
            _pillBtn.active.background = _btnActive;
            _pillBtn.active.textColor = new Color(0.05f, 0.08f, 0.11f);

            _hintStyle = new GUIStyle(GUI.skin.label)
            {
                fontSize = 16,
                alignment = TextAnchor.MiddleCenter,
                wordWrap = true,
                border = new RectOffset(10, 10, 10, 10),
                padding = new RectOffset(12, 12, 8, 8)
            };
            _hintStyle.normal.background = _hintTex;
            _hintStyle.normal.textColor = FerryUiArt.MutedText;
        }

        private void OnGUI()
        {
            if (Ferry.Game.GameMenu.IsBlocking) return;
            if (!enabled || _observer == null)
            {
                return;
            }

            EnsureStyles();
            var saved = GUI.matrix;
            float s = Mathf.Clamp(Screen.height / 1080f, 0.45f, 1.5f);
            GUI.matrix = Matrix4x4.Scale(new Vector3(s, s, 1f));
            float vw = Screen.width / s;

            const float w = 320f;
            const float h = 46f;
            var rect = new Rect(vw - w - 20f, 20f, w, h);
            string label = $"Вид: {Names[(int)_view]}  [C]";
            if (GUI.Button(rect, label, _pillBtn))
            {
                SetView((View)(((int)_view + 1) % Names.Length));
            }

            if (_view == View.Orbit)
            {
                GUI.Label(new Rect(rect.x, rect.yMax + 64f, w, 58f), "ПКМ + мышь — вращать\nКолесо мыши — приблизить", _hintStyle);
            }

            GUI.matrix = saved;
        }
    }
}
