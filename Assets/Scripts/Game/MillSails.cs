using UnityEngine;

namespace Ferry.Game
{
    public sealed class MillSails : MonoBehaviour
    {
        private void Update() => transform.Rotate(0f, 0f, 12f * Time.deltaTime, Space.Self);
    }
}
