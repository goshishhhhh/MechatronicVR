using Ferry.Boat;
using UnityEngine;

namespace Ferry.Platform
{
    /// <summary>
    /// Экранный индикатор углов платформы для отладки без железа (F1 — показать/скрыть).
    /// Показывает также наклон лодки и локальный наклон шлема: на реальной платформе
    /// по этим числам видно, складываются ли наклоны (двойной крен).
    /// </summary>
    public class PlatformDebugHud : MonoBehaviour
    {
        [SerializeField] private PlatformBridge bridge;
        [SerializeField] private HapticsBridge haptics;
        [SerializeField] private BoatMotion boat;
        [Tooltip("Камера/голова игрока: её локальный поворот — это наклон, который отдаёт шлем.")]
        [SerializeField] private Transform head;
        [SerializeField] private bool visible;

        private Texture2D _pixel;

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

            const float w = 340f;
            const float h = 418f;
            GUI.color = new Color(0f, 0f, 0f, 0.55f);
            GUI.DrawTexture(new Rect(12, 12, w, h), _pixel);
            GUI.color = Color.white;

            string mode = bridge.SendToHardware
                ? $"UDP {bridge.SendRateHz} Гц (подтверждения нет)"
                : bridge.LabMode ? "Режим стенда · F2 — разрешить UDP" : "симуляция (без железа)";
            GUI.Label(new Rect(22, 16, w - 20, 20), mode);

            Bar(new Rect(22, 62, w - 20, 14), "Pitch платформы", bridge.Pitch, bridge.PitchLimits.x, bridge.PitchLimits.y);
            Bar(new Rect(22, 102, w - 20, 14), "Roll платформы", bridge.Roll, -bridge.RollLimit, bridge.RollLimit);

            string angles = boat != null
                ? $"Лодка: pitch {boat.PitchDeg:0.0}°  roll {boat.RollDeg:0.0}°"
                : "Лодка: не найдена";
            GUI.Label(new Rect(22, 126, w - 20, 20), angles);

            string hmd = head != null
                ? $"Шлем (локально): pitch {Axis(head.localEulerAngles.x):0.0}°  roll {Axis(head.localEulerAngles.z):0.0}°"
                : "Шлем: не найден";
            GUI.Label(new Rect(22, 146, w - 20, 20), hmd);

            if (boat != null && head != null)
            {
                GUI.Label(new Rect(22, 166, w - 20, 20),
                    $"Сумма: pitch {boat.PitchDeg + Axis(head.localEulerAngles.x):0.0}°  roll {boat.RollDeg + Axis(head.localEulerAngles.z):0.0}°");
            }

            if (!string.IsNullOrEmpty(bridge.LastError))
            {
                GUI.color = new Color(1f, 0.55f, 0.4f);
                GUI.Label(new Rect(22, 186, w - 20, 20), "Ошибка отправки: " + bridge.LastError);
                GUI.color = Color.white;
            }

            if (haptics != null)
            {
                GUI.Label(new Rect(22, 206, w - 20, 20), haptics.StatusText);
                GUI.Label(new Rect(22, 226, w - 20, 20), $"Последний импульс: {haptics.LastEvent}");
            }

            GUI.Label(new Rect(22, 252, w - 20, 150),
                "Ход: WASD, стрелки, стик\nБаланс: Q / E или смещение в шлеме\nПКМ — обзор · C — смена вида\nF11 — полный экран · Esc — пауза\nR / B — калибровка посадки\nM — звук · F1 — скрыть панель\nF2 — Futurift · F3 — тест bHaptics");
        }

        private static float Axis(float degrees) => Mathf.DeltaAngle(0f, degrees);

        private void Bar(Rect r, string label, float value, float min, float max)
        {
            GUI.Label(new Rect(r.x, r.y - 18, r.width, 18), $"{label}: {value:0.0}°");
            GUI.color = new Color(1f, 1f, 1f, 0.25f);
            GUI.DrawTexture(r, _pixel);
            float zero = Mathf.InverseLerp(min, max, 0f);
            float pos = Mathf.InverseLerp(min, max, value);
            GUI.color = new Color(1f, 0.7f, 0.3f, 1f);
            float x0 = r.x + r.width * Mathf.Min(zero, pos);
            float x1 = r.x + r.width * Mathf.Max(zero, pos);
            GUI.DrawTexture(new Rect(x0, r.y, Mathf.Max(2f, x1 - x0), r.height), _pixel);
            GUI.color = Color.white;
        }
    }
}
