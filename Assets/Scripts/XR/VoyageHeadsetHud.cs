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
        private bool _appliedSmooth;
        private bool _menuActive;
        private int _lastRecenterCount = -1;
        private Vector3 _menuAnchorLocal;
        private Vector3 _menuForwardLocal = Vector3.forward;
        private Transform _boat;
        private PlatformBridge _platform;

        private Texture2D _bgTex, _dividerTex, _trackTex, _fillTex;
        private Sprite _bgSprite, _dividerSprite, _trackSprite, _fillSprite;
        private Font _uiFont;
        private Material _overlayMat;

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
            if (_overlayMat != null)
            {
                Destroy(_overlayMat);
                _overlayMat = null;
            }
        }

        private void MakePanel()
        {
            _appliedSmooth = GameSettings.Pixelation == 0;
            BuildSprites(_appliedSmooth);

            if (_overlayMat == null)
            {
                Material src = Resources.Load<Material>("UIWorldOverlay");
                if (src != null)
                {
                    _overlayMat = new Material(src);
                }
                else
                {
                    Shader sh = Shader.Find("Ferry/UIWorldOverlay");
                    if (sh != null) _overlayMat = new Material(sh);
                }
            }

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
            if (_overlayMat != null) _bgImage.material = _overlayMat;

            _uiFont = FerryUiArt.CreatePixelFont(24);
            _title = Label("Title", _uiFont, _appliedSmooth ? 44 : 36, FerryUiArt.GoldTitle, .80f, .96f, FontStyle.Bold);
            MakeDivider();
            _body = Label("Content", _uiFont, _appliedSmooth ? 30 : 24, FerryUiArt.CreamText, .26f, .76f, FontStyle.Normal);
            MakeProgressBar();
            _hint = Label("Controls", _uiFont, _appliedSmooth ? 22 : 18, FerryUiArt.MutedText, .03f, .16f, FontStyle.Normal);
        }

        private void BuildSprites(bool smooth)
        {
            FerryUiArt.DestroySafely(_bgSprite);
            FerryUiArt.DestroySafely(_dividerSprite);
            FerryUiArt.DestroySafely(_trackSprite);
            FerryUiArt.DestroySafely(_fillSprite);
            FerryUiArt.DestroySafely(_bgTex);
            FerryUiArt.DestroySafely(_dividerTex);
            FerryUiArt.DestroySafely(_trackTex);
            FerryUiArt.DestroySafely(_fillTex);

            if (smooth)
            {
                _bgTex = FerryUiArt.MakeSmoothRoundedRect(128, 12f,
                    new Color(0.025f, 0.045f, 0.070f, 1.0f),
                    new Color(0.015f, 0.028f, 0.048f, 1.0f),
                    new Color(0.80f, 0.65f, 0.40f, 0.85f), 2f);
                _dividerTex = FerryUiArt.MakeSmoothDivider(256, 4, new Color(0.75f, 0.58f, 0.32f, 0.50f), FerryUiArt.GoldTitle);
                _bgSprite = FerryUiArt.MakeSlicedSprite(_bgTex, 18);
            }
            else
            {
                _bgTex = FerryUiArt.MakeRoundedRect(16, 2,
                    new Color(0.025f, 0.045f, 0.070f, 1.0f),
                    new Color(0.015f, 0.028f, 0.048f, 1.0f),
                    new Color(0.80f, 0.65f, 0.40f, 0.85f), 1, Color.clear);
                _dividerTex = FerryUiArt.MakeDivider(64, 1, new Color(0.75f, 0.58f, 0.32f, 0.45f), FerryUiArt.GoldTitle);
                _bgSprite = FerryUiArt.MakeSlicedSprite(_bgTex, 4);
            }
            _trackTex = FerryUiArt.MakeSolid(new Color(0.18f, 0.24f, 0.32f, 0.72f));
            _fillTex = FerryUiArt.MakeSolid(FerryUiArt.GoldTitle);

            _dividerSprite = FerryUiArt.MakeSlicedSprite(_dividerTex, 0);
            _trackSprite = FerryUiArt.MakeSlicedSprite(_trackTex, 0);
            _fillSprite = FerryUiArt.MakeSlicedSprite(_fillTex, 0);
        }

        private void ApplyVisualMode(bool smooth)
        {
            _appliedSmooth = smooth;
            BuildSprites(smooth);
            if (_uiFont != null && _uiFont.hideFlags == HideFlags.DontSave)
            {
                Destroy(_uiFont);
            }
            _uiFont = FerryUiArt.CreatePixelFont(24);
            if (_title != null) _title.font = _uiFont;
            if (_body != null) _body.font = _uiFont;
            if (_hint != null) _hint.font = _uiFont;
            if (_dividerRect != null)
            {
                var divImg = _dividerRect.GetComponent<Image>();
                if (divImg != null) divImg.sprite = _dividerSprite;
            }
            _layoutReady = false;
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
            if (_overlayMat != null) img.material = _overlayMat;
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
            if (_overlayMat != null) track.material = _overlayMat;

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
            if (_overlayMat != null) fill.material = _overlayMat;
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
            label.lineSpacing = 1.18f;
            label.resizeTextForBestFit = true;
            label.resizeTextMinSize = 12;
            label.resizeTextMaxSize = size;
            label.raycastTarget = false;
            if (_overlayMat != null) label.material = _overlayMat;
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

            var menu = GameMenu.Instance;
            bool large = menu.ShowInHeadset || voyage.IsFinished;
            if (!large && !voyage.HasHudAlert)
            {
                if (_panel != null) _panel.gameObject.SetActive(false);
                _menuActive = false;
                return;
            }

            if (_panel == null) MakePanel();
            _panel.gameObject.SetActive(true);

            bool wantSmooth = GameSettings.Pixelation == 0;
            if (wantSmooth != _appliedSmooth)
            {
                ApplyVisualMode(wantSmooth);
            }

            if (!_layoutReady || large != _large)
            {
                _layoutReady = true;
                _large = large;
                _dividerRect.gameObject.SetActive(large);
                if (large)
                {
                    if (_appliedSmooth)
                    {
                        _panel.sizeDelta = new Vector2(1280f, 840f);
                        _panel.localScale = Vector3.one * 0.00068f;
                        SetAnchors(_title.rectTransform, 0.05f, 0.84f, 0.95f, 0.96f);
                        SetAnchors(_dividerRect, 0.12f, 0.815f, 0.88f, 0.823f);
                        SetAnchors(_body.rectTransform, 0.06f, 0.19f, 0.94f, 0.79f);
                        SetAnchors(_hint.rectTransform, 0.05f, 0.04f, 0.95f, 0.16f);
                        _title.fontSize = 44;
                        _title.resizeTextMaxSize = 44;
                        _body.fontSize = 30;
                        _body.resizeTextMaxSize = 30;
                        _body.lineSpacing = 1.28f;
                        _hint.fontSize = 22;
                        _hint.resizeTextMaxSize = 22;
                    }
                    else
                    {
                        _panel.sizeDelta = new Vector2(1040f, 680f);
                        _panel.localScale = Vector3.one * 0.00082f;
                        SetAnchors(_title.rectTransform, 0.05f, 0.84f, 0.95f, 0.96f);
                        SetAnchors(_dividerRect, 0.12f, 0.815f, 0.88f, 0.823f);
                        SetAnchors(_body.rectTransform, 0.06f, 0.19f, 0.94f, 0.79f);
                        SetAnchors(_hint.rectTransform, 0.05f, 0.04f, 0.95f, 0.16f);
                        _title.fontSize = 36;
                        _title.resizeTextMaxSize = 36;
                        _body.fontSize = 24;
                        _body.resizeTextMaxSize = 24;
                        _body.lineSpacing = 1.25f;
                        _hint.fontSize = 18;
                        _hint.resizeTextMaxSize = 18;
                    }
                }
                else
                {
                    if (_appliedSmooth)
                    {
                        _panel.sizeDelta = new Vector2(1120f, 260f);
                        _panel.localScale = Vector3.one * 0.00064f;
                        SetAnchors(_title.rectTransform, 0.05f, 0.64f, 0.95f, 0.95f);
                        SetAnchors(_body.rectTransform, 0.05f, 0.30f, 0.95f, 0.63f);
                        SetAnchors(_progressBar, 0.14f, 0.18f, 0.86f, 0.25f);
                        SetAnchors(_hint.rectTransform, 0.05f, 0.03f, 0.95f, 0.17f);
                        _title.fontSize = 32;
                        _title.resizeTextMaxSize = 32;
                        _body.fontSize = 26;
                        _body.resizeTextMaxSize = 26;
                        _body.lineSpacing = 1.12f;
                        _hint.fontSize = 20;
                        _hint.resizeTextMaxSize = 20;
                    }
                    else
                    {
                        _panel.sizeDelta = new Vector2(920f, 220f);
                        _panel.localScale = Vector3.one * 0.00078f;
                        SetAnchors(_title.rectTransform, 0.05f, 0.64f, 0.95f, 0.95f);
                        SetAnchors(_body.rectTransform, 0.05f, 0.30f, 0.95f, 0.63f);
                        SetAnchors(_progressBar, 0.14f, 0.18f, 0.86f, 0.25f);
                        SetAnchors(_hint.rectTransform, 0.05f, 0.03f, 0.95f, 0.17f);
                        _title.fontSize = 26;
                        _title.resizeTextMaxSize = 26;
                        _body.fontSize = 22;
                        _body.resizeTextMaxSize = 22;
                        _body.lineSpacing = 1.10f;
                        _hint.fontSize = 18;
                        _hint.resizeTextMaxSize = 18;
                    }
                }
            }

            if (large)
            {
                UpdateHorizonMenuPose();
            }
            else
            {
                _menuActive = false;
                _panel.localPosition = new Vector3(0f, 1.40f, 0.98f);
                _panel.localRotation = Quaternion.Euler(6f, 0f, 0f);
            }

            _bgImage.sprite = _bgSprite;
            _bgImage.color = large ? Color.white : new Color(1f, 1f, 1f, 0.86f);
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

            if (!_menuActive || _lastRecenterCount != SeatCalibrator.RecenterCount || Vector3.Distance(_menuAnchorLocal, eyeLocal) > 0.45f)
            {
                _menuActive = true;
                _lastRecenterCount = SeatCalibrator.RecenterCount;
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

            _panel.localPosition = _menuAnchorLocal + _menuForwardLocal * 1.05f + Vector3.up * 0.06f;
            _panel.localRotation = Quaternion.LookRotation(_menuForwardLocal, Vector3.up);
        }
    }
}
