using UnityEngine;

namespace Ferry.Platform
{
    /// <summary>Экранный индикатор углов платформы для отладки без железа (F1 — показать/скрыть).</summary>
    public class PlatformDebugHud : MonoBehaviour
    {
        [SerializeField] private PlatformBridge bridge;
        [SerializeField] private bool visible = true;

        private Texture2D _pixel;

        private void Awake()
        {
            _pixel = new Texture2D(1, 1);
            _pixel.SetPixel(0, 0, Color.white);
            _pixel.Apply();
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

            const float w = 300f;
            const float h = 242f;
            GUI.color = new Color(0f, 0f, 0f, 0.55f);
            GUI.DrawTexture(new Rect(12, 12, w, h), _pixel);
            GUI.color = Color.white;

            string mode = bridge.SendToHardware
                ? (bridge.HardwareConnected ? "платформа: связь есть" : "платформа: нет связи")
                : "симуляция (без железа)";
            GUI.Label(new Rect(22, 16, w - 20, 20), mode);

            Bar(new Rect(22, 62, w - 20, 14), "Pitch", bridge.Pitch, bridge.PitchLimits.x, bridge.PitchLimits.y);
            Bar(new Rect(22, 102, w - 20, 14), "Roll", bridge.Roll, -bridge.RollLimit, bridge.RollLimit);

            GUI.Label(new Rect(22, 126, w - 20, 118),
                "Ход: W/S/A/D, стрелки, стик\nНаклон корпуса (баланс): Q / E\nОбзор без шлема: ПКМ + мышь\nСмена вида: C или кнопка справа\nПолный экран: F11, Esc — пауза\nКалибровка позы: R или кнопка B\nЗвук вкл/выкл: M   ·   F1 — скрыть панель");
        }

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
