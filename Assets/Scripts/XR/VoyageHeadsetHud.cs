using Ferry.Boat;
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
        private RectTransform _progressBar, _progressFill;
        private RectTransform _balanceBar, _balanceMarker;
        private Image _bgImage, _markerImage;
        private Text _title, _body, _hint;
        private bool _large;
        private PlatformBridge _platform;

        private Texture2D _bgTex, _bgWarnTex, _dividerTex, _trackTex, _fillTex, _zonesTex, _markerTex;
        private Sprite _bgSprite, _bgWarnSprite, _dividerSprite, _trackSprite, _fillSprite, _zonesSprite, _markerSprite;

        private void Awake() => _platform = GetComponent<PlatformBridge>();

        private void OnDestroy()
        {
            FerryUiArt.DestroySafely(_bgSprite);
            FerryUiArt.DestroySafely(_bgWarnSprite);
            FerryUiArt.DestroySafely(_dividerSprite);
            FerryUiArt.DestroySafely(_trackSprite);
            FerryUiArt.DestroySafely(_fillSprite);
            FerryUiArt.DestroySafely(_zonesSprite);
            FerryUiArt.DestroySafely(_markerSprite);
            FerryUiArt.DestroySafely(_bgTex);
            FerryUiArt.DestroySafely(_bgWarnTex);
            FerryUiArt.DestroySafely(_dividerTex);
            FerryUiArt.DestroySafely(_trackTex);
            FerryUiArt.DestroySafely(_fillTex);
            FerryUiArt.DestroySafely(_zonesTex);
            FerryUiArt.DestroySafely(_markerTex);
        }

        private void MakePanel()
        {
            BuildSprites();

            var root = new GameObject("Headset interface", typeof(RectTransform), typeof(Canvas), typeof(Image));
            _panel = (RectTransform)root.transform;
            _panel.SetParent(head.transform, false);
            _panel.localScale = Vector3.one * .0016f;
            var canvas = root.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.WorldSpace;
            canvas.worldCamera = head;
            _bgImage = root.GetComponent<Image>();
            _bgImage.sprite = _bgSprite;
            _bgImage.type = Image.Type.Sliced;
            _bgImage.color = Color.white;
            _bgImage.raycastTarget = false;

            Font font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            _title = Label("Title", font, 34, FerryUiArt.GoldTitle, .80f, .96f, FontStyle.Bold);
            MakeDivider();
            _body = Label("Content", font, 28, FerryUiArt.CreamText, .26f, .76f, FontStyle.Normal);
            MakeProgressBar();
            MakeBalanceBar();
            _hint = Label("Controls", font, 20, FerryUiArt.MutedText, .03f, .16f, FontStyle.Normal);
        }

        private void BuildSprites()
        {
            _bgTex = FerryUiArt.MakeRoundedRect(64, 16,
                new Color(0.055f, 0.105f, 0.155f, 0.96f),
                new Color(0.022f, 0.048f, 0.082f, 0.98f),
                FerryUiArt.Brass, 2, new Color(1f, 0.92f, 0.72f, 0.16f));
            _bgWarnTex = FerryUiArt.MakeRoundedRect(64, 16,
                new Color(0.11f, 0.07f, 0.08f, 0.97f),
                new Color(0.04f, 0.03f, 0.06f, 0.98f),
                FerryUiArt.DangerRed, 3, new Color(1f, 0.65f, 0.55f, 0.2f));
            _dividerTex = FerryUiArt.MakeDivider(256, 8, FerryUiArt.BrassSoft, FerryUiArt.GoldTitle);
            _trackTex = FerryUiArt.MakeRoundedRect(32, 8, FerryUiArt.TrackDark, FerryUiArt.TrackDark, FerryUiArt.BrassSoft, 1, Color.clear);
            _fillTex = FerryUiArt.MakeRoundedRect(32, 8, FerryUiArt.ButtonActiveTop, FerryUiArt.ButtonActiveBottom, Color.clear, 0, Color.clear);
            _zonesTex = MakeZoneStrip();
            _markerTex = FerryUiArt.MakeCircle(28, Color.white, FerryUiArt.CardBottom);

            _bgSprite = FerryUiArt.MakeSlicedSprite(_bgTex, 16);
            _bgWarnSprite = FerryUiArt.MakeSlicedSprite(_bgWarnTex, 16);
            _dividerSprite = FerryUiArt.MakeSlicedSprite(_dividerTex, 0);
            _trackSprite = FerryUiArt.MakeSlicedSprite(_trackTex, 8);
            _fillSprite = FerryUiArt.MakeSlicedSprite(_fillTex, 8);
            _zonesSprite = FerryUiArt.MakeSlicedSprite(_zonesTex, 6);
            _markerSprite = FerryUiArt.MakeSlicedSprite(_markerTex, 0);
        }

        private static Texture2D MakeZoneStrip()
        {
            const int w = 128;
            const int h = 16;
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, false)
            {
                hideFlags = HideFlags.DontSave,
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp
            };
            float half = (h - 1) * 0.5f;
            float r = half - 0.5f;
            for (int y = 0; y < h; y++)
            {
                float dy = Mathf.Abs(y - half);
                for (int x = 0; x < w; x++)
                {
                    float u = Mathf.Abs(x / (float)(w - 1) * 2f - 1f);
                    float dx = Mathf.Max(0f, Mathf.Abs(x - (w - 1) * 0.5f) - ((w - 1) * 0.5f - r));
                    float alpha = Mathf.Clamp01(r + 0.7f - Mathf.Sqrt(dx * dx + dy * dy));
                    Color c = u < 0.375f ? FerryUiArt.SafeGreen : u < 0.625f ? FerryUiArt.WarnAmber : FerryUiArt.DangerRed;
                    c.a *= alpha;
                    tex.SetPixel(x, y, c);
                }
            }
            tex.Apply();
            return tex;
        }

        private void MakeDivider()
        {
            var go = new GameObject("Divider", typeof(RectTransform), typeof(Image));
            var rect = (RectTransform)go.transform;
            rect.SetParent(_panel, false);
            rect.anchorMin = new Vector2(0.08f, 0.775f);
            rect.anchorMax = new Vector2(0.92f, 0.795f);
            rect.offsetMin = rect.offsetMax = Vector2.zero;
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

        private void MakeBalanceBar()
        {
            var go = new GameObject("BalanceBar", typeof(RectTransform), typeof(Image));
            _balanceBar = (RectTransform)go.transform;
            _balanceBar.SetParent(_panel, false);
            _balanceBar.anchorMin = new Vector2(0.10f, 0.19f);
            _balanceBar.anchorMax = new Vector2(0.90f, 0.245f);
            _balanceBar.offsetMin = _balanceBar.offsetMax = Vector2.zero;
            var bg = go.GetComponent<Image>();
            bg.sprite = _zonesSprite;
            bg.raycastTarget = false;

            var markerGo = new GameObject("Marker", typeof(RectTransform), typeof(Image));
            _balanceMarker = (RectTransform)markerGo.transform;
            _balanceMarker.SetParent(_balanceBar, false);
            _balanceMarker.anchorMin = new Vector2(0.5f, 0.5f);
            _balanceMarker.anchorMax = new Vector2(0.5f, 0.5f);
            _balanceMarker.sizeDelta = new Vector2(22f, 22f);
            _markerImage = markerGo.GetComponent<Image>();
            _markerImage.sprite = _markerSprite;
            _markerImage.raycastTarget = false;
            _balanceBar.gameObject.SetActive(false);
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
            if (large != _large || _panel.sizeDelta.x != 790f)
            {
                _large = large;
                _panel.sizeDelta = new Vector2(790f, large ? 500f : 230f);
                _panel.localPosition = new Vector3(0f, large ? -.04f : .43f, 1.65f);
                _title.fontSize = large ? 35 : 26;
                _body.fontSize = large ? 28 : 23;
                _hint.fontSize = large ? 20 : 18;
            }

            BoatBalance balance = voyage.Balance;
            bool danger = !menu.ShowInHeadset && balance != null && (balance.SpillToast || (balance.Active && balance.Warning));
            _bgImage.sprite = danger ? _bgWarnSprite : _bgSprite;

            float progress = !menu.ShowInHeadset
                ? (voyage.IsIncidentActive ? voyage.IncidentProgress : voyage.DockProgress)
                : 0f;
            bool showProgress = progress > 0.01f;
            _progressBar.gameObject.SetActive(showProgress);
            if (showProgress)
            {
                _progressFill.anchorMax = new Vector2(Mathf.Clamp01(progress), 1f);
            }

            bool showBalance = !menu.ShowInHeadset && !voyage.IsFinished && !showProgress && balance != null && balance.Active;
            _balanceBar.gameObject.SetActive(showBalance);
            if (showBalance)
            {
                float norm = Mathf.Clamp(balance.RollBias / 16f, -1f, 1f);
                float x = 0.5f + norm * 0.48f;
                _balanceMarker.anchorMin = new Vector2(x, 0.5f);
                _balanceMarker.anchorMax = new Vector2(x, 0.5f);
                _markerImage.color = balance.Warning ? FerryUiArt.GoldTitle : Color.white;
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
