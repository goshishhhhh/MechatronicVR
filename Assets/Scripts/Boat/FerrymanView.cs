using Ferry.XR;
using UnityEngine;

namespace Ferry.Boat
{
    // В виде от первого лица голова гребца скрыта (камера стоит на месте глаз), руки и плащ остаются.
    // В остальных видах видна вся фигура.
    public class FerrymanView : MonoBehaviour
    {
        [SerializeField] private Renderer[] headRenderers;

        private void Update()
        {
            bool visible = CameraViews.ObserverActive;
            foreach (var r in headRenderers)
            {
                if (r != null && r.enabled != visible)
                {
                    r.enabled = visible;
                }
            }
        }
    }
}
