using Ferry.Game;
using Ferry.Platform;
using UnityEngine;
using UnityEngine.UI;

namespace Ferry.XR
{
    // Screen-space GUI is visible on the PC mirror, but does not draw into the headset.
    public sealed class VoyageHeadsetHud : MonoBehaviour
    {
        [SerializeField] private Camera head;
        [SerializeField] private LevelDirector voyage;
        private RectTransform _panel;
        private Text _title, _body, _hint;
        private bool _large;
        private PlatformBridge _platform;

        private void Awake() => _platform = GetComponent<PlatformBridge>();

        private void MakePanel()
        {
            var root = new GameObject("Headset interface", typeof(RectTransform), typeof(Canvas), typeof(Image));
            _panel = (RectTransform)root.transform;
            _panel.SetParent(head.transform, false);
            _panel.localScale = Vector3.one * .0016f;
            var canvas = root.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.WorldSpace;
            canvas.worldCamera = head;
            var background = root.GetComponent<Image>();
            background.color = new Color(.025f, .045f, .069f, .96f);
            background.raycastTarget = false;

            Font font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            _title = Label("Title", font, 33, new Color(1f, .83f, .53f), .79f, .99f);
            _body = Label("Content", font, 29, Color.white, .17f, .79f);
            _hint = Label("Controls", font, 21, new Color(.83f, .88f, .94f), .02f, .16f);
        }

        private Text Label(string name, Font font, int size, Color color, float bottom, float top)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Text));
            var rect = (RectTransform)go.transform;
            rect.SetParent(_panel, false);
            rect.anchorMin = new Vector2(.03f, bottom);
            rect.anchorMax = new Vector2(.97f, top);
            rect.offsetMin = rect.offsetMax = Vector2.zero;
            var label = go.GetComponent<Text>();
            label.font = font;
            label.fontSize = size;
            label.color = color;
            label.alignment = TextAnchor.MiddleCenter;
            label.raycastTarget = false;
            return label;
        }

        private void LateUpdate()
        {
            if (DesktopLook.Active || GameMenu.Instance == null || head == null || voyage == null)
            {
                if (_panel != null) _panel.gameObject.SetActive(false);
                return;
            }

            if (_panel == null) MakePanel();
            _panel.gameObject.SetActive(true);
            var menu = GameMenu.Instance;
            bool large = menu.ShowInHeadset || voyage.IsFinished;
            if (large != _large || _panel.sizeDelta.x != 760f)
            {
                _large = large;
                _panel.sizeDelta = new Vector2(760f, large ? 470f : 200f);
                _panel.localPosition = new Vector3(0f, large ? -.04f : .42f, 1.65f);
                _title.fontSize = large ? 33 : 25;
                _body.fontSize = large ? 29 : 23;
                _hint.fontSize = large ? 21 : 19;
            }
            _title.text = menu.ShowInHeadset ? menu.ScreenTitle : voyage.Objective;
            _body.text = menu.ShowInHeadset ? menu.HeadsetOptions : voyage.HeadsetStatus;
            string hint = menu.ShowInHeadset ? menu.HeadsetControls : voyage.HeadsetHint;
            if (menu.ShowInHeadset && _platform != null && _platform.LabMode)
                hint += "\n" + _platform.LabStatus;
            _hint.text = hint;
        }
    }
}
