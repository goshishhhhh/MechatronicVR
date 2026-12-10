using Ferry.Boat;
using Ferry.Game;
using Ferry.XR;
using UnityEngine;

namespace Ferry.Platform
{
    // Экранная панель отладки платформы (UDP/COM/2DOF), bHaptics и VR-рук (F1).
    public class PlatformDebugHud : MonoBehaviour
    {
        [SerializeField] private PlatformBridge bridge;
        [SerializeField] private HapticsBridge haptics;
        [SerializeField] private BoatMotion boat;
        [Tooltip("Камера игрока: локальный поворот показывает наклон шлема.")]
        [SerializeField] private Transform head;
        [SerializeField] private bool visible;

        private VRHandRig _hands;
        private string _ipEdit;
        private string _portEdit;
        private Texture2D _pixel, _cardTex, _dividerTex, _trackTex, _fillTex, _btnNormalTex, _btnHoverTex;
        private GUIStyle _cardStyle, _trackStyle, _fillStyle, _headerStyle, _labelStyle, _btnStyle, _fieldStyle;

        private void Awake()
        {
            _pixel = new Texture2D(1, 1);
            _pixel.SetPixel(0, 0, Color.white);
            _pixel.Apply();

            if (boat == null) boat = FindAnyObjectByType<BoatMotion>();
            if (haptics == null) haptics = FindAnyObjectByType<HapticsBridge>();
            _hands = FindAnyObjectByType<VRHandRig>();

            if (head == null)
            {
                var camera = Camera.main;
                head = camera != null ? camera.transform : null;
            }

            _ipEdit = GameSettings.PlatformIp;
            _portEdit = GameSettings.PlatformPort.ToString();
        }

        private void OnDestroy()
        {
            FerryUiArt.DestroySafely(_pixel);
            FerryUiArt.DestroySafely(_cardTex);
            FerryUiArt.DestroySafely(_dividerTex);
            FerryUiArt.DestroySafely(_trackTex);
            FerryUiArt.DestroySafely(_fillTex);
            FerryUiArt.DestroySafely(_btnNormalTex);
            FerryUiArt.DestroySafely(_btnHoverTex);
        }

        private void EnsureStyles()
        {
            if (_cardStyle != null && _cardTex != null) return;
            _cardTex = FerryUiArt.MakeRoundedRect(64, 14, FerryUiArt.CardTop, FerryUiArt.CardBottom, FerryUiArt.BrassSoft, 2, Color.clear);
            _dividerTex = FerryUiArt.MakeDivider(256, 6, FerryUiArt.BrassSoft, FerryUiArt.GoldTitle);
            _trackTex = FerryUiArt.MakeRoundedRect(32, 6, FerryUiArt.TrackDark, FerryUiArt.TrackDark, Color.clear, 0, Color.clear);
            _fillTex = FerryUiArt.MakeRoundedRect(32, 6, FerryUiArt.ButtonActiveTop, FerryUiArt.ButtonActiveBottom, Color.clear, 0, Color.clear);
            _btnNormalTex = FerryUiArt.MakeRoundedRect(32, 8, FerryUiArt.ButtonNormalTop, FerryUiArt.ButtonNormalBottom, FerryUiArt.BrassSoft, 1, Color.clear);
            _btnHoverTex = FerryUiArt.MakeRoundedRect(32, 8, FerryUiArt.ButtonHoverTop, FerryUiArt.ButtonHoverBottom, FerryUiArt.GoldTitle, 1, Color.clear);

            _cardStyle = new GUIStyle { border = new RectOffset(14, 14, 14, 14) };
            _cardStyle.normal.background = _cardTex;
            _trackStyle = new GUIStyle { border = new RectOffset(6, 6, 6, 6) };
            _trackStyle.normal.background = _trackTex;
            _fillStyle = new GUIStyle { border = new RectOffset(6, 6, 6, 6) };
            _fillStyle.normal.background = _fillTex;
            _headerStyle = new GUIStyle(GUI.skin.label) { fontSize = 13, fontStyle = FontStyle.Bold };
            _headerStyle.normal.textColor = FerryUiArt.GoldTitle;
            _labelStyle = new GUIStyle(GUI.skin.label) { fontSize = 12, wordWrap = true };
            _labelStyle.normal.textColor = FerryUiArt.CreamText;
            _btnStyle = new GUIStyle(GUI.skin.button)
            {
                fontSize = 12,
                fontStyle = FontStyle.Bold,
                alignment = TextAnchor.MiddleCenter,
                border = new RectOffset(8, 8, 8, 8),
                padding = new RectOffset(6, 6, 4, 4)
            };
            _btnStyle.normal.background = _btnNormalTex;
            _btnStyle.normal.textColor = FerryUiArt.CreamText;
            _btnStyle.hover.background = _btnHoverTex;
            _btnStyle.hover.textColor = FerryUiArt.GoldTitle;
            _btnStyle.active.background = _btnHoverTex;
            _btnStyle.active.textColor = FerryUiArt.GoldTitle;

            _fieldStyle = new GUIStyle(GUI.skin.textField) { fontSize = 12, alignment = TextAnchor.MiddleLeft };
        }

        private void Update()
        {
            if (UnityEngine.InputSystem.Keyboard.current != null &&
                UnityEngine.InputSystem.Keyboard.current.f1Key.wasPressedThisFrame)
            {
                visible = !visible;
            }
            if (visible && _hands == null)
            {
                _hands = FindAnyObjectByType<VRHandRig>();
            }
        }

        private void OnGUI()
        {
            if (!visible || bridge == null)
            {
                return;
            }

            EnsureStyles();
            var saved = GUI.matrix;
            float s = Mathf.Clamp(Mathf.Min(Screen.height / 1080f, Screen.width / 1920f), 0.40f, 1.5f);
            GUI.matrix = Matrix4x4.Scale(new Vector3(s, s, 1f));
            GUI.depth = -200;

            const float w = 368f;
            const float h = 668f;
            if (Event.current.type == EventType.Repaint)
            {
                _cardStyle.Draw(new Rect(14f, 14f, w, h), false, false, false, false);
                GUI.DrawTexture(new Rect(24f, 40f, w - 20f, 6f), _dividerTex);
            }

            string shmTag = bridge.ShmActive ? "+2DOF" : "";
            string mode = bridge.SendToHardware
                ? $"{bridge.TransportText} {shmTag} ({bridge.SendRateHz} Гц)"
                : bridge.LabMode ? $"Платформа выкл · F2 ({bridge.TransportText})" : "Симуляция платформы (редактор)";
            GUI.Label(new Rect(26, 18, w - 24, 22), mode, _headerStyle);

            Bar(new Rect(26, 68, w - 24, 12), "Pitch платформы", bridge.Pitch, bridge.PitchLimits.x, bridge.PitchLimits.y);
            Bar(new Rect(26, 108, w - 24, 12), "Roll платформы", bridge.Roll, -bridge.RollLimit, bridge.RollLimit);

            string angles = boat != null
                ? $"Лодка: P {boat.PitchDeg:0.0}° R {boat.RollDeg:0.0}°  |  Дин: P {bridge.DynamicPitch:+0.0;-0.0;0.0}° R {bridge.DynamicRoll:+0.0;-0.0;0.0}°"
                : "Лодка: не найдена";
            GUI.Label(new Rect(26, 130, w - 24, 18), angles, _labelStyle);

            string hmd = head != null
                ? $"Шлем: pitch {Axis(head.localEulerAngles.x):0.0}°  roll {Axis(head.localEulerAngles.z):0.0}°"
                : "Шлем: не найден";
            GUI.Label(new Rect(26, 148, w - 24, 18), hmd, _labelStyle);

            string handsText = _hands != null ? _hands.DiagnosticsText : "VR руки: компонент не найден";
            GUI.Label(new Rect(26, 168, w - 24, 38), handsText, _labelStyle);

            string shmLine = bridge.ShmActive ? "2DOF SharedMem: подключён (2DOFMemoryDataGrabber)"
                : !string.IsNullOrEmpty(bridge.ShmError) ? "2DOF SharedMem: " + bridge.ShmError : "2DOF SharedMem: выкл";
            GUI.Label(new Rect(26, 208, w - 24, 18), shmLine, _labelStyle);

            if (!string.IsNullOrEmpty(bridge.LastError))
            {
                GUI.color = FerryUiArt.DangerRed;
                GUI.Label(new Rect(26, 226, w - 24, 18), "Ошибка канала: " + bridge.LastError, _labelStyle);
                GUI.color = Color.white;
            }

            if (haptics != null)
            {
                GUI.Label(new Rect(26, 246, w - 24, 18), haptics.StatusText, _labelStyle);
                GUI.Label(new Rect(26, 264, w - 24, 18), $"Последний импульс: {haptics.LastEvent}", _labelStyle);
            }

            string chanBtn = $"Канал: {bridge.TransportText}  [сменить / COM]";
            if (GUI.Button(new Rect(26, 288, w - 24, 26), chanBtn, _btnStyle))
                bridge.CycleComPort();

            GUI.Label(new Rect(26, 320, 26, 22), "IP:", _labelStyle);
            _ipEdit = GUI.TextField(new Rect(52, 319, 138, 24), _ipEdit ?? "127.0.0.1", _fieldStyle);
            GUI.Label(new Rect(196, 320, 38, 22), "Порт:", _labelStyle);
            _portEdit = GUI.TextField(new Rect(236, 319, 64, 24), _portEdit ?? "6065", _fieldStyle);
            if (GUI.Button(new Rect(306, 319, 64, 24), "OK", _btnStyle))
            {
                if (int.TryParse(_portEdit, out int p)) bridge.SetUdp(_ipEdit, p);
            }

            string udpBtn = bridge.SendToHardware ? "Платформа: ВКЛ [F2]" : "Платформа: ВЫКЛ [F2]";
            if (GUI.Button(new Rect(26, 350, w - 24, 26), udpBtn, _btnStyle))
                bridge.SetHardware(!bridge.SendToHardware);

            if (GUI.Button(new Rect(26, 382, 166, 26), $"Pitch: {(bridge.InvertPitch ? "инверсия" : "обычно")}", _btnStyle))
                bridge.InvertPitch = !bridge.InvertPitch;
            if (GUI.Button(new Rect(202, 382, 168, 26), $"Roll: {(bridge.InvertRoll ? "инверсия" : "обычно")}", _btnStyle))
                bridge.InvertRoll = !bridge.InvertRoll;

            string testLabel = bridge.IsTestingAxes ? $"Стоп ({bridge.AxisTestLabel})" : "Тест осей ±5° [F4]";
            if (GUI.Button(new Rect(26, 414, w - 24, 26), testLabel, _btnStyle))
            {
                if (bridge.IsTestingAxes) bridge.StopAxisTest();
                else bridge.StartAxisTest();
            }

            if (GUI.Button(new Rect(26, 446, w - 24, 26), "Тест жилета bHaptics [F3]", _btnStyle))
            {
                haptics?.PlayTestPulse();
            }

            GUI.Label(new Rect(26, 480, w - 24, 190),
                "Ход: WASD, стрелки, стик\nВ VR: грести вёслами (с Grip/триггером)\nПКМ - обзор · C - смена вида · F11 - экран\nR / B - сброс посадки · M - звук · Esc - пауза\nF1 - скрыть · F2 - платформа · F3 - жилет · F4 - тест осей", _labelStyle);
            GUI.matrix = saved;
        }

        private static float Axis(float degrees) => Mathf.DeltaAngle(0f, degrees);

        private void Bar(Rect r, string label, float value, float min, float max)
        {
            GUI.Label(new Rect(r.x, r.y - 19, r.width, 18), $"{label}: {value:0.0}°", _labelStyle);
            if (Event.current.type != EventType.Repaint) return;
            _trackStyle.Draw(r, false, false, false, false);
            float zero = Mathf.InverseLerp(min, max, 0f);
            float pos = Mathf.InverseLerp(min, max, value);
            float x0 = r.x + r.width * Mathf.Min(zero, pos);
            float x1 = r.x + r.width * Mathf.Max(zero, pos);
            _fillStyle.Draw(new Rect(x0, r.y, Mathf.Max(4f, x1 - x0), r.height), false, false, false, false);
        }
    }
}
