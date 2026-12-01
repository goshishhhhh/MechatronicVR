using System.Collections.Generic;
using Ferry.XR;
using UnityEngine;

namespace Ferry.Boat
{
    // В виде от первого лица голова гребца скрыта; в VR также скрываем статичное тело,
    // чтобы игрок видел собственные отслеживаемые руки.
    public class FerrymanView : MonoBehaviour
    {
        [SerializeField] private Renderer[] headRenderers;

        private Renderer[] _bodyRenderers;

        private void Awake()
        {
            var body = new List<Renderer>();
            Transform ferrymanRoot = transform.Find("FerrymanSeat/Ferryman");
            if (ferrymanRoot == null && headRenderers != null && headRenderers.Length > 0 && headRenderers[0] != null)
            {
                ferrymanRoot = headRenderers[0].transform.parent;
            }

            if (ferrymanRoot != null && ferrymanRoot != transform)
            {
                foreach (var r in ferrymanRoot.GetComponentsInChildren<Renderer>(true))
                {
                    bool isHead = false;
                    if (headRenderers != null)
                    {
                        foreach (var hr in headRenderers)
                        {
                            if (hr == r) { isHead = true; break; }
                        }
                    }
                    if (!isHead) body.Add(r);
                }
            }
            _bodyRenderers = body.ToArray();
        }

        private void Update()
        {
            bool observer = CameraViews.ObserverActive;
            if (headRenderers != null)
            {
                foreach (var r in headRenderers)
                {
                    if (r != null && r.enabled != observer) r.enabled = observer;
                }
            }

            bool showBody = DesktopLook.Active || observer;
            foreach (var r in _bodyRenderers)
            {
                if (r != null && r.enabled != showBody) r.enabled = showBody;
            }
        }
    }
}
