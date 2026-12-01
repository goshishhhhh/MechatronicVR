using Ferry.Boat;
using Ferry.Game;
using Ferry.Platform;
using UnityEngine;
using UnityEngine.UI;

namespace Ferry.XR
{
    // Мировой интерфейс в VR: меню выровнено по горизонту перед игроком, а HUD закреплён над носом лодки.
    public sealed class VoyageHeadsetHud : MonoBehaviour
    {
        [SerializeField] private Camera head;
        [SerializeField] private LevelDirector voyage;
        private RectTransform _panel, _dividerRect;
        private RectTransform _progressBar, _progressFill;
        private Image _bgImage;
        private Text _title, _body, _hint;
        private bool _large;
        private bool _layoutReady;
        private bool _menuActive;
        private Vector3 _menuAnchorLocal;
        private Vector3 _menuForwardLocal = Vector3.forward;
        private Transform _boat;
        private PlatformBridge _platform;

        private Texture2D _bgTex, _dividerTex, _trackTex, _fillTex;
        private Sprite _bgSprite, _dividerSprite, _trackSprite, _fillSprite;
        private Font _uiFont;

        private void Awake()
        {
            _platform = GetComponent<PlatformBridge>();
            var motion = FindAnyObjectByType<BoatMotion>();
            _boat = motion != null ? motion.transform : null;
        }

        private void OnDestroy()
        {
            FerryUiArt.DestroySafely(_bgSprite);
            FerryUiArt.DestroySafely(_dividerSprite);
            FerryUiArt.DestroySafely(_trackSprite);
            FerryUiArt.DestroySafely(_fillSprite);
            FerryUiArt.DestroySafely(_bgTex);
            FerryUiArt.DestroySafely(_dividerTex);
            FerryUiArt.DestroySafely(_trackTex);
            FerryUiArt.DestroySafely(_fillTex);
            if (_uiFont != null && _uiFont.hideFlags == HideFlags.DontSave)
            {
                Destroy(_uiFont);
            }
        }

        private void MakePanel()
        {
            BuildSprites();

            var root = new GameObject("Headset interface", typeof(RectTransform), typeof(Canvas), typeof(Image));
            _panel = (RectTransform)root.transform;
            Transform parent = _boat != null ? _boat : head.transform;
            _panel.SetParent(parent, false);
            var canvas = root.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.WorldSpace;
            canvas.worldCamera = head;
            _bgImage = root.GetComponent<Image>();
            _bgImage.sprite = _bgSprite;
            _bgImage.type = Image.Type.Sliced;
            _bgImage.color = Color.white;
            _bgImage.raycastTarget = false;

            _uiFont = FerryUiArt.CreateSerifFont(32);
            _title = Label("Title", _uiFont, 34, FerryUiArt.GoldTitle, .80f, .96f, FontStyle.Bold);
            MakeDivider();
            _body = Label("Content", _uiFont, 26, FerryUiArt.CreamText, .26f, .76f, FontStyle.Normal);
            MakeProgressBar();
            _hint = Label("Controls", _uiFont, 19, FerryUiArt.MutedText, .03f, .16f, FontStyle.Normal);
        }

        private void BuildSprites()
        {
            _bgTex = FerryUiArt.MakeRoundedRect(64, 16,
                new Color(0.035f, 0.064f, 0.092f, 0.82f),
                new Color(0.016f, 0.032f, 0.052f, 0.88f),
                FerryUiArt.BrassSoft, 2, new Color(0.95f, 0.88f, 0.72f, 0.10f));
            _dividerTex = FerryUiArt.MakeDivider(256, 8, FerryUiArt.BrassSoft, FerryUiArt.GoldTitle);
            _trackTex = FerryUiArt.MakeRoundedRect(32, 8, FerryUiArt.TrackDark, FerryUiArt.TrackDark, FerryUiArt.BrassSoft, 1, Color.clear);
            _fillTex = FerryUiArt.MakeRoundedRect(32, 8, FerryUiArt.ButtonActiveTop, FerryUiArt.ButtonActiveBottom, Color.clear, 0, Color.clear);

            _bgSprite = FerryUiArt.MakeSlicedSprite(_bgTex, 16);
            _dividerSprite = FerryUiArt.MakeSlicedSprite(_dividerTex, 0);
            _trackSprite = FerryUiArt.MakeSlicedSprite(_trackTex, 8);
            _fillSprite = FerryUiArt.MakeSlicedSprite(_fillTex, 8);
        }

        private void MakeDivider()
        {
            var go = new GameObject("Divider", typeof(RectTransform), typeof(Image));
            _dividerRect = (RectTransform)go.transform;
            _dividerRect.SetParent(_panel, false);
            _dividerRect.anchorMin = new Vector2(0.08f, 0.775f);
            _dividerRect.anchorMax = new Vector2(0.92f, 0.795f);
            _dividerRect.offsetMin = _dividerRect.offsetMax = Vector2.zero;
            var img = go.GetComponent<Image>();
            img.sprite = _dividerSprite;
            img.color = Color.white;
            img.raycastTarget = false;
        }

        private void MakeProgressBar()
        {
            var go = new GameObject("ProgressBar", typeof(RectTransform), typeof(Image));
            _progressBar = (RectTransform)go.transform;
            _progressBar.SetParent(_panel, false);
            _progressBar.anchorMin = new Vector2(0.10f, 0.18f);
            _progressBar.anchorMax = new Vector2(0.90f, 0.23f);
            _progressBar.offsetMin = _progressBar.offsetMax = Vector2.zero;
            var track = go.GetComponent<Image>();
            track.sprite = _trackSprite;
            track.type = Image.Type.Sliced;
            track.raycastTarget = false;

            var fillGo = new GameObject("Fill", typeof(RectTransform), typeof(Image));
            _progressFill = (RectTransform)fillGo.transform;
            _progressFill.SetParent(_progressBar, false);
            _progressFill.anchorMin = Vector2.zero;
            _progressFill.anchorMax = new Vector2(0f, 1f);
            _progressFill.offsetMin = _progressFill.offsetMax = Vector2.zero;
            var fill = fillGo.GetComponent<Image>();
            fill.sprite = _fillSprite;
            fill.type = Image.Type.Sliced;
            fill.raycastTarget = false;
            _progressBar.gameObject.SetActive(false);
        }

        private Text Label(string name, Font font, int size, Color color, float bottom, float top, FontStyle style)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Text));
            var rect = (RectTransform)go.transform;
            rect.SetParent(_panel, false);
            rect.anchorMin = new Vector2(.04f, bottom);
            rect.anchorMax = new Vector2(.96f, top);
            rect.offsetMin = rect.offsetMax = Vector2.zero;
            var label = go.GetComponent<Text>();
            label.font = font;
            label.fontSize = size;
            label.fontStyle = style;
            label.color = color;
            label.alignment = TextAnchor.MiddleCenter;
            label.horizontalOverflow = HorizontalWrapMode.Wrap;
            label.verticalOverflow = VerticalWrapMode.Truncate;
            label.resizeTextForBestFit = true;
            label.resizeTextMinSize = 12;
            label.resizeTextMaxSize = size;
            label.raycastTarget = false;
            return label;
        }

        private static void SetAnchors(RectTransform r, float x0, float y0, float x1, float y1)
        {
            if (r == null) return;
            r.anchorMin = new Vector2(x0, y0);
            r.anchorMax = new Vector2(x1, y1);
            r.offsetMin = r.offsetMax = Vector2.zero;
        }

        private void LateUpdate()
        {
            if (DesktopLook.Active || GameMenu.Instance == null || head == null || voyage == null)
            {
                if (_panel != null) _panel.gameObject.SetActive(false);
                _menuActive = false;
                return;
            }

            if (_boat == null)
            {
                var motion = FindAnyObjectByType<BoatMotion>();
                _boat = motion != null ? motion.transform : head.transform;
            }

            if (_panel == null) MakePanel();
            _panel.gameObject.SetActive(true);
            var menu = GameMenu.Instance;
            bool large = menu.ShowInHeadset || voyage.IsFinished;

            if (!_layoutReady || large != _large)
            {
                _layoutReady = true;
                _large = large;
                if (large)
                {
                    _panel.sizeDelta = new Vector2(880f, 600f);
                    _panel.localScale = Vector3.one * 0.00105f;
                    SetAnchors(_title.rectTransform, 0.04f, 0.85f, 0.96f, 0.96f);
                    SetAnchors(_dividerRect, 0.08f, 0.825f, 0.92f, 0.84f);
                    SetAnchors(_body.rectTransform, 0.05f, 0.23f, 0.95f, 0.80f);
                    SetAnchors(_hint.rectTransform, 0.05f, 0.04f, 0.95f, 0.19f);
                    _title.resizeTextMinSize = 22; _title.resizeTextMaxSize = 36;
                    _body.resizeTextMinSize = 15; _body.resizeTextMaxSize = 26;
                    _hint.resizeTextMinSize = 13; _hint.resizeTextMaxSize = 19;
                }
                else
                {
                    _panel.sizeDelta = new Vector2(680f, 185f);
                    _panel.localScale = Vector3.one * 0.00088f;
                    SetAnchors(_title.rectTransform, 0.05f, 0.74f, 0.95f, 0.94f);
                    SetAnchors(_dividerRect, 0.10f, 0.70f, 0.90f, 0.72f);
                    SetAnchors(_body.rectTransform, 0.05f, 0.34f, 0.95f, 0.68f);
                    SetAnchors(_progressBar, 0.12f, 0.22f, 0.88f, 0.28f);
                    SetAnchors(_hint.rectTransform, 0.05f, 0.05f, 0.95f, 0.19f);
                    _title.resizeTextMinSize = 16; _title.resizeTextMaxSize = 24;
                    _body.resizeTextMinSize = 14; _body.resizeTextMaxSize = 21;
                    _hint.resizeTextMinSize = 12; _hint.resizeTextMaxSize = 17;
                }
            }

            if (large)
            {
                UpdateHorizonMenuPose();
            }
            else
            {
                _menuActive = false;
                _panel.localPosition = new Vector3(0f, 1.36f, 1.50f);
                _panel.localRotation = Quaternion.Euler(10f, 0f, 0f);
            }

            _bgImage.sprite = _bgSprite;
            _bgImage.color = large ? Color.white : new Color(1f, 1f, 1f, 0.82f);
            float progress = !menu.ShowInHeadset
                ? (voyage.IsIncidentActive ? voyage.IncidentProgress : voyage.DockProgress)
                : 0f;
            bool showProgress = progress > 0.01f;
            _progressBar.gameObject.SetActive(showProgress);
            if (showProgress)
            {
                _progressFill.anchorMax = new Vector2(Mathf.Clamp01(progress), 1f);
            }

            _title.text = menu.ShowInHeadset ? menu.ScreenTitle : voyage.Objective;
            _body.text = menu.ShowInHeadset ? menu.HeadsetOptions : voyage.HeadsetStatus;
            string hint = menu.ShowInHeadset ? menu.HeadsetControls : voyage.HeadsetHint;
            if (menu.ShowInHeadset && _platform != null && _platform.LabMode)
                hint += "\n" + _platform.LabStatus;
            _hint.text = hint;
        }

        private void UpdateHorizonMenuPose()
        {
            Vector3 eyeLocal = _boat.InverseTransformPoint(head.transform.position);
            Vector3 fwdLocal = _boat.InverseTransformDirection(head.transform.forward);
            fwdLocal.y = 0f;
            if (fwdLocal.sqrMagnitude < 0.001f) fwdLocal = Vector3.forward;
            else fwdLocal.Normalize();

            if (!_menuActive)
            {
                _menuActive = true;
                _menuAnchorLocal = eyeLocal;
                _menuForwardLocal = fwdLocal;
            }
            else if (Vector3.Angle(_menuForwardLocal, fwdLocal) > 55f)
            {
                _menuAnchorLocal = eyeLocal;
                _menuForwardLocal = Vector3.Slerp(_menuForwardLocal, fwdLocal, 0.35f).normalized;
            }
            else
            {
                _menuAnchorLocal = Vector3.Lerp(_menuAnchorLocal, eyeLocal, 0.15f);
            }

            _panel.localPosition = _menuAnchorLocal + _menuForwardLocal * 1.35f + Vector3.down * 0.04f;
            _panel.localRotation = Quaternion.LookRotation(_menuForwardLocal, Vector3.up);
        }
    }
}
