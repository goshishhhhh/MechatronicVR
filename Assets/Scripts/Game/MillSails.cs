using UnityEngine;

namespace Ferry.Game
{
    public sealed class MillSails : MonoBehaviour
    {
        private void Update()
        {
            if (GameMenu.IsBlocking) return;
            float speed = GameSettings.Windy ? 25f + Mathf.Sin(Time.time * 0.9f) * 5f : 12f;
            transform.Rotate(0f, 0f, speed * Time.deltaTime, Space.Self);
        }
    }
}
