using Ferry.Boat;
using Ferry.Game;
using UnityEngine;

namespace Ferry.Platform
{
    // Экранный индикатор углов платформы для отладки без железа (F1 - показать/скрыть).
    // Показывает также наклон лодки и локальный наклон шлема: на реальной платформе
    // по этим числам видно, складываются ли наклоны (двойной крен).
    public class PlatformDebugHud : MonoBehaviour
    {
        [SerializeField] private PlatformBridge bridge;
        [SerializeField] private HapticsBridge haptics;
        [SerializeField] private BoatMotion boat;
        [Tooltip("Камера/голова игрока: её локальный поворот — это наклон, который отдаёт шлем.")]
        [SerializeField] private Transform head;
        [SerializeField] private bool visible;

        private Texture2D _pixel, _cardTex, _dividerTex, _trackTex, _fillTex, _btnNormalTex, _btnHoverTex;
        private GUIStyle _cardStyle, _trackStyle, _fillStyle, _headerStyle, _labelStyle, _btnStyle;

        private void Awake()
        {
            _pixel = new Texture2D(1, 1);
            _pixel.SetPixel(0, 0, Color.white);
            _pixel.Apply();

            if (boat == null)
            {
                boat = FindAnyObjectByType<BoatMotion>();
            }

            if (haptics == null)
            {
                haptics = FindAnyObjectByType<HapticsBridge>();
            }

            if (head == null)
            {
                var camera = Camera.main;
                head = camera != null ? camera.transform : null;
            }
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
            _labelStyle = new GUIStyle(GUI.skin.label) { fontSize = 12 };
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
        }

        private void Update()
        {
            if (UnityEngine.InputSystem.Keyboard.current != null &&
                UnityEngine.InputSystem.Keyboard.current.f1Key.wasPressedThisFrame)
            {
                visible = !visible;
            }
        }

        private void OnGUI()
        {
            if (Ferry.Game.GameMenu.IsBlocking) return;
            if (!visible || bridge == null)
            {
                return;
            }

            EnsureStyles();
            var saved = GUI.matrix;
            float s = Mathf.Clamp(Screen.height / 1080f, 0.45f, 1.5f);
            GUI.matrix = Matrix4x4.Scale(new Vector3(s, s, 1f));
            const float w = 356f;
            const float h = 512f;
            if (Event.current.type == EventType.Repaint)
            {
                _cardStyle.Draw(new Rect(14f, 14f, w, h), false, false, false, false);
                GUI.DrawTexture(new Rect(24f, 40f, w - 20f, 6f), _dividerTex);
            }

            string mode = bridge.SendToHardware
                ? $"Futurift UDP {bridge.SendRateHz} Гц"
                : bridge.LabMode ? "Режим стенда · F2 — разрешить UDP" : "Симуляция платформы (без железа)";
            GUI.Label(new Rect(26, 18, w - 24, 22), mode, _headerStyle);

            Bar(new Rect(26, 70, w - 24, 12), "Pitch платформы", bridge.Pitch, bridge.PitchLimits.x, bridge.PitchLimits.y);
            Bar(new Rect(26, 110, w - 24, 12), "Roll платформы", bridge.Roll, -bridge.RollLimit, bridge.RollLimit);

            string angles = boat != null
                ? $"Лодка: pitch {boat.PitchDeg:0.0}°  roll {boat.RollDeg:0.0}°"
                : "Лодка: не найдена";
            GUI.Label(new Rect(26, 134, w - 24, 20), angles, _labelStyle);

            string hmd = head != null
                ? $"Шлем (локально): pitch {Axis(head.localEulerAngles.x):0.0}°  roll {Axis(head.localEulerAngles.z):0.0}°"
                : "Шлем: не найден";
            GUI.Label(new Rect(26, 154, w - 24, 20), hmd, _labelStyle);

            if (boat != null && head != null)
            {
                GUI.Label(new Rect(26, 174, w - 24, 20),
                    $"Сумма: pitch {boat.PitchDeg + Axis(head.localEulerAngles.x):0.0}°  roll {boat.RollDeg + Axis(head.localEulerAngles.z):0.0}°", _labelStyle);
            }

            if (!string.IsNullOrEmpty(bridge.LastError))
            {
                GUI.color = FerryUiArt.DangerRed;
                GUI.Label(new Rect(26, 194, w - 24, 20), "Ошибка отправки: " + bridge.LastError, _labelStyle);
                GUI.color = Color.white;
            }

            if (haptics != null)
            {
                GUI.Label(new Rect(26, 214, w - 24, 20), haptics.StatusText, _labelStyle);
                GUI.Label(new Rect(26, 234, w - 24, 20), $"Последний импульс: {haptics.LastEvent}", _labelStyle);
            }

            if (GUI.Button(new Rect(26, 260, 158, 28), $"Pitch: {(bridge.InvertPitch ? "инверсия" : "обычно")}", _btnStyle))
                bridge.InvertPitch = !bridge.InvertPitch;
            if (GUI.Button(new Rect(194, 260, 158, 28), $"Roll: {(bridge.InvertRoll ? "инверсия" : "обычно")}", _btnStyle))
                bridge.InvertRoll = !bridge.InvertRoll;

            string testLabel = bridge.IsTestingAxes ? $"Стоп ({bridge.AxisTestLabel})" : "Тест осей ±3° [F4]";
            if (GUI.Button(new Rect(26, 294, 326, 28), testLabel, _btnStyle))
            {
                if (bridge.IsTestingAxes) bridge.StopAxisTest();
                else bridge.StartAxisTest();
            }

            GUI.Label(new Rect(26, 330, w - 24, 172),
                "Ход: WASD, стрелки, стик\nБаланс: Q / E или смещение в шлеме\nПКМ — обзор · C — смена вида\nF11 — полный экран · Esc — пауза\nR / B — калибровка посадки\nM — звук · F1 — скрыть панель\nF2 — Futurift · F3 — bHaptics · F4 — тест осей", _labelStyle);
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
