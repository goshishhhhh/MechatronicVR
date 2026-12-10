using UnityEngine;

namespace Ferry.Game
{
    // Процедурная графика интерфейса: скруглённые стеклянные панели, латунные рамки,
    // виньетка фона, декоративные разделители и циферблат компаса.
    public static class FerryUiArt
    {
        public static readonly Color CardTop = new Color(0.038f, 0.068f, 0.098f, 0.90f);
        public static readonly Color CardBottom = new Color(0.018f, 0.035f, 0.056f, 0.94f);
        public static readonly Color ButtonNormalTop = new Color(0.070f, 0.118f, 0.165f, 0.92f);
        public static readonly Color ButtonNormalBottom = new Color(0.042f, 0.075f, 0.110f, 0.95f);
        public static readonly Color ButtonHoverTop = new Color(0.125f, 0.195f, 0.255f, 0.96f);
        public static readonly Color ButtonHoverBottom = new Color(0.080f, 0.132f, 0.180f, 0.96f);
        public static readonly Color ButtonActiveTop = new Color(0.84f, 0.68f, 0.40f, 1f);
        public static readonly Color ButtonActiveBottom = new Color(0.68f, 0.50f, 0.26f, 1f);

        public static readonly Color Brass = new Color(0.80f, 0.65f, 0.40f, 0.85f);
        public static readonly Color BrassSoft = new Color(0.62f, 0.51f, 0.34f, 0.42f);
        public static readonly Color GoldTitle = new Color(0.93f, 0.83f, 0.62f, 1f);
        public static readonly Color CreamText = new Color(0.91f, 0.89f, 0.84f, 1f);
        public static readonly Color MutedText = new Color(0.66f, 0.74f, 0.80f, 0.90f);
        public static readonly Color TrackDark = new Color(0.05f, 0.09f, 0.13f, 0.90f);

        public static readonly Color SafeGreen = new Color(0.32f, 0.76f, 0.52f, 0.95f);
        public static readonly Color WarnAmber = new Color(0.88f, 0.65f, 0.30f, 0.95f);
        public static readonly Color DangerRed = new Color(0.84f, 0.30f, 0.25f, 0.95f);

        private static Font _cachedUiFont;
        private static Font _smoothUiFont;
        private static Font _bundledPixelFont;
        private static readonly System.Collections.Generic.HashSet<Font> PixelFonts = new System.Collections.Generic.HashSet<Font>();
        private static bool _hookedRebuild;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetFonts()
        {
            _cachedUiFont = null;
            _smoothUiFont = null;
            _bundledPixelFont = null;
            PixelFonts.Clear();
            if (_hookedRebuild)
            {
                Font.textureRebuilt -= OnFontTextureRebuilt;
                _hookedRebuild = false;
            }
        }

        private static void OnFontTextureRebuilt(Font rebuilt)
        {
            if (rebuilt != null && PixelFonts.Contains(rebuilt) && rebuilt.material != null && rebuilt.material.mainTexture != null)
            {
                rebuilt.material.mainTexture.filterMode = FilterMode.Point;
            }
        }

        public static Font CreatePixelFont(int size)
        {
            if (!_hookedRebuild)
            {
                Font.textureRebuilt += OnFontTextureRebuilt;
                _hookedRebuild = true;
            }

            if (_bundledPixelFont == null)
            {
                _bundledPixelFont = Resources.Load<Font>("Fonts/PixelFont");
            }

            if (_bundledPixelFont != null)
            {
                PixelFonts.Add(_bundledPixelFont);
                if (_bundledPixelFont.material != null && _bundledPixelFont.material.mainTexture != null)
                {
                    _bundledPixelFont.material.mainTexture.filterMode = FilterMode.Point;
                }
                return _bundledPixelFont;
            }

            Font font = Font.CreateDynamicFontFromOSFont(
                new[] { "Consolas", "Courier New", "Lucida Console" },
                size);
            if (font != null)
            {
                font.hideFlags = HideFlags.DontSave;
                PixelFonts.Add(font);
                if (font.material != null && font.material.mainTexture != null)
                {
                    font.material.mainTexture.filterMode = FilterMode.Point;
                }
                return font;
            }
            return Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        }

        public static Font CreateSmoothFont(int size)
        {
            Font font = Font.CreateDynamicFontFromOSFont(
                new[] { "Segoe UI", "Calibri", "Arial", "Verdana", "Liberation Sans" },
                size);
            if (font != null)
            {
                font.hideFlags = HideFlags.DontSave;
                if (font.material != null && font.material.mainTexture != null)
                {
                    font.material.mainTexture.filterMode = FilterMode.Bilinear;
                }
                return font;
            }
            return Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        }

        public static Font CreateSerifFont(int size) => CreatePixelFont(size);

        public static Font GetUiFont()
        {
            if (_cachedUiFont == null)
            {
                _cachedUiFont = CreatePixelFont(12);
            }
            return _cachedUiFont;
        }

        public static Texture2D MakeSolid(Color color)
        {
            var tex = new Texture2D(1, 1, TextureFormat.RGBA32, false)
            {
                hideFlags = HideFlags.DontSave,
                filterMode = FilterMode.Point,
                wrapMode = TextureWrapMode.Clamp
            };
            tex.SetPixel(0, 0, color);
            tex.Apply();
            return tex;
        }

        private static float Bayer2x2(int x, int y)
        {
            int idx = ((y & 1) << 1) | (x & 1);
            switch (idx)
            {
                case 0: return 0.125f;
                case 1: return 0.625f;
                case 2: return 0.875f;
                default: return 0.375f;
            }
        }

        public static Texture2D MakeRoundedRect(int size, int radius, Color topFill, Color bottomFill,
            Color border, int borderWidth, Color innerHighlight)
        {
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                hideFlags = HideFlags.DontSave,
                filterMode = FilterMode.Point,
                wrapMode = TextureWrapMode.Clamp
            };

            float half = (size - 1) * 0.5f;
            float innerHalf = Mathf.Max(0f, half - radius);
            int bw = Mathf.Max(0, borderWidth);
            for (int y = 0; y < size; y++)
            {
                float v = y / (float)Mathf.Max(1, size - 1);
                float dy = Mathf.Max(0f, Mathf.Abs(y - half) - innerHalf);

                for (int x = 0; x < size; x++)
                {
                    float dx = Mathf.Max(0f, Mathf.Abs(x - half) - innerHalf);
                    float chamfer = dx + dy > 0f ? Mathf.Max(dx, dy) + 0.45f * Mathf.Min(dx, dy) : 0f;
                    if (chamfer > radius + 0.35f)
                    {
                        tex.SetPixel(x, y, Color.clear);
                        continue;
                    }

                    bool isBorder = bw > 0 && (chamfer > radius + 0.35f - bw || x < bw || x >= size - bw || y < bw || y >= size - bw);
                    float step = Mathf.Floor(v * 5f);
                    float dither = (v * 5f - step) > Bayer2x2(x, y) ? 1f : 0f;
                    Color fill = Color.Lerp(bottomFill, topFill, Mathf.Clamp01((step + dither) / 5f));
                    if (!isBorder && bw > 0 && y == size - 1 - bw && innerHighlight.a > 0f)
                    {
                        fill = Color.Lerp(fill, innerHighlight, innerHighlight.a);
                    }

                    Color c = isBorder ? border : fill;
                    c.a = isBorder ? Mathf.Max(border.a, 0.92f) : fill.a;
                    tex.SetPixel(x, y, c);
                }
            }

            tex.Apply();
            return tex;
        }

        public static Texture2D MakeSmoothRoundedRect(
            int size,
            float radius,
            Color topFill,
            Color bottomFill,
            Color border,
            float borderWidth)
        {
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                hideFlags = HideFlags.DontSave,
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp
            };

            float half = (size - 1) * 0.5f;
            float innerHalf = Mathf.Max(0f, half - radius);
            for (int y = 0; y < size; y++)
            {
                float v = y / (float)Mathf.Max(1, size - 1);
                float dy = Mathf.Max(0f, Mathf.Abs(y - half) - innerHalf);

                for (int x = 0; x < size; x++)
                {
                    float dx = Mathf.Max(0f, Mathf.Abs(x - half) - innerHalf);
                    float cornerDist = Mathf.Sqrt(dx * dx + dy * dy);
                    float signedOut = cornerDist - radius;
                    float outerAlpha = 1f - Mathf.Clamp01(signedOut + 0.5f);
                    if (outerAlpha <= 0.001f)
                    {
                        tex.SetPixel(x, y, Color.clear);
                        continue;
                    }

                    Color fill = Color.Lerp(bottomFill, topFill, v);
                    float borderBlend = 1f - Mathf.Clamp01((-signedOut) - borderWidth + 0.5f);
                    Color c = Color.Lerp(fill, border, borderBlend);
                    c.a *= outerAlpha;
                    tex.SetPixel(x, y, c);
                }
            }

            tex.Apply();
            return tex;
        }

        public static Texture2D MakeSmoothDivider(int width, int height, Color lineColor, Color gemColor)
        {
            var tex = new Texture2D(width, height, TextureFormat.RGBA32, false)
            {
                hideFlags = HideFlags.DontSave,
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp
            };

            float cx = (width - 1) * 0.5f;
            float cy = (height - 1) * 0.5f;
            float maxX = Mathf.Max(1f, cx - 2f);
            for (int y = 0; y < height; y++)
            {
                float dy = Mathf.Abs(y - cy) / Mathf.Max(0.5f, cy);
                for (int x = 0; x < width; x++)
                {
                    float dx = Mathf.Abs(x - cx);
                    float edgeFade = 1f - Mathf.Clamp01((dx - maxX * 0.65f) / (maxX * 0.35f));
                    float gemDist = dx * 0.35f + dy * 1.4f;
                    if (gemDist <= 2.2f)
                    {
                        float ga = 1f - Mathf.Clamp01(gemDist - 1.4f);
                        Color gc = gemColor;
                        gc.a *= ga;
                        tex.SetPixel(x, y, gc);
                    }
                    else
                    {
                        float lineAlpha = (1f - Mathf.Clamp01(dy)) * edgeFade;
                        Color lc = lineColor;
                        lc.a *= lineAlpha;
                        tex.SetPixel(x, y, lc);
                    }
                }
            }

            tex.Apply();
            return tex;
        }

        public static Texture2D MakeVignette(int size, Color center, Color edge)
        {
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                hideFlags = HideFlags.DontSave,
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp
            };

            float half = (size - 1) * 0.5f;
            for (int y = 0; y < size; y++)
            {
                float ny = (y - half) / half;
                for (int x = 0; x < size; x++)
                {
                    float nx = (x - half) / half;
                    float d = Mathf.Clamp01(Mathf.Sqrt(nx * nx + ny * ny) * 0.85f);
                    float t = d * d;
                    tex.SetPixel(x, y, Color.Lerp(center, edge, t));
                }
            }

            tex.Apply();
            return tex;
        }

        public static Texture2D MakeDivider(int width, int height, Color lineColor, Color gemColor)
        {
            var tex = new Texture2D(width, height, TextureFormat.RGBA32, false)
            {
                hideFlags = HideFlags.DontSave,
                filterMode = FilterMode.Point,
                wrapMode = TextureWrapMode.Clamp
            };

            int cx = width / 2;
            int cy = height / 2;
            for (int y = 0; y < height; y++)
            {
                int dy = Mathf.Abs(y - cy);
                for (int x = 0; x < width; x++)
                {
                    int dx = Mathf.Abs(x - cx);
                    if (dx + dy * 2 <= Mathf.Max(2, height / 2))
                    {
                        tex.SetPixel(x, y, gemColor);
                    }
                    else if (dy == 0 && dx < width / 2 - 2)
                    {
                        Color c = lineColor;
                        if (dx > width / 2 - 8) c.a *= 0.5f;
                        tex.SetPixel(x, y, c);
                    }
                    else
                    {
                        tex.SetPixel(x, y, Color.clear);
                    }
                }
            }

            tex.Apply();
            return tex;
        }

        public static Texture2D MakeCircle(int size, Color fill, Color border)
        {
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                hideFlags = HideFlags.DontSave,
                filterMode = FilterMode.Point,
                wrapMode = TextureWrapMode.Clamp
            };

            float half = (size - 1) * 0.5f;
            float r = half - 1f;
            for (int y = 0; y < size; y++)
            {
                float dy = y - half;
                for (int x = 0; x < size; x++)
                {
                    float dx = x - half;
                    float dist = Mathf.Sqrt(dx * dx + dy * dy);
                    if (dist > r + 0.25f)
                    {
                        tex.SetPixel(x, y, Color.clear);
                        continue;
                    }
                    tex.SetPixel(x, y, dist > r - 1.1f ? border : fill);
                }
            }

            tex.Apply();
            return tex;
        }

        public static Texture2D MakeCompassDial(int size)
        {
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                hideFlags = HideFlags.DontSave,
                filterMode = FilterMode.Point,
                wrapMode = TextureWrapMode.Clamp
            };

            float half = (size - 1) * 0.5f;
            float outerR = half - 1f;
            for (int y = 0; y < size; y++)
            {
                float dy = y - half;
                for (int x = 0; x < size; x++)
                {
                    float dx = x - half;
                    float r = Mathf.Sqrt(dx * dx + dy * dy);
                    if (r > outerR + 0.25f)
                    {
                        tex.SetPixel(x, y, Color.clear);
                        continue;
                    }

                    Color c = new Color(0.03f, 0.065f, 0.11f, 0.90f);
                    if (r >= outerR - 1.5f) c = Brass;
                    else if (Mathf.Abs(r - outerR * 0.72f) < 0.75f) c = BrassSoft;
                    else if (Mathf.Abs(dx) < 1f && dy > outerR * 0.52f && dy < outerR * 0.88f) c = GoldTitle;
                    else if ((Mathf.Abs(dy) < 1f && Mathf.Abs(dx) > outerR * 0.58f && Mathf.Abs(dx) < outerR * 0.86f) ||
                             (Mathf.Abs(dx) < 1f && dy < -outerR * 0.58f && dy > -outerR * 0.86f)) c = Brass;
                    tex.SetPixel(x, y, c);
                }
            }

            tex.Apply();
            return tex;
        }

        public static Texture2D MakeCompassArrow(int size)
        {
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                hideFlags = HideFlags.DontSave,
                filterMode = FilterMode.Point,
                wrapMode = TextureWrapMode.Clamp
            };

            for (int y = 0; y < size; y++)
            {
                float fy = y / (float)(size - 1);
                for (int x = 0; x < size; x++)
                {
                    float fx = x / (float)(size - 1) - 0.5f;
                    float ax = Mathf.Abs(fx);

                    float t = Mathf.InverseLerp(0.14f, 0.90f, fy);
                    float halfWidth = fy > 0.90f || fy < 0.14f ? 0f : Mathf.Lerp(0.30f, 0f, t);
                    float notch = fy < 0.30f ? Mathf.Clamp01((0.30f - fy) / 0.16f) * 0.15f : 0f;

                    float dist = Mathf.Max(ax - halfWidth, notch - ax);
                    if (fy < 0.14f || fy > 0.90f || dist > 0f)
                    {
                        tex.SetPixel(x, y, Color.clear);
                        continue;
                    }

                    Color baseCol = fx < 0f
                        ? new Color(1f, 0.86f, 0.50f, 1f)
                        : new Color(0.84f, 0.58f, 0.25f, 1f);
                    tex.SetPixel(x, y, baseCol);
                }
            }

            tex.Apply();
            return tex;
        }

        public static Sprite MakeSlicedSprite(Texture2D tex, int border)
        {
            if (tex == null) return null;
            var sprite = Sprite.Create(
                tex,
                new Rect(0f, 0f, tex.width, tex.height),
                new Vector2(0.5f, 0.5f),
                100f,
                0,
                SpriteMeshType.FullRect,
                new Vector4(border, border, border, border));
            sprite.hideFlags = HideFlags.DontSave;
            return sprite;
        }

        public static void DrawShadowedLabel(Rect rect, string text, GUIStyle style, Color color, float shadowAlpha = 0.65f)
        {
            var old = GUI.color;
            GUI.color = new Color(0f, 0f, 0f, old.a * shadowAlpha);
            GUI.Label(new Rect(rect.x + 1f, rect.y + 1f, rect.width, rect.height), text, style);
            GUI.color = new Color(color.r, color.g, color.b, color.a * old.a);
            GUI.Label(rect, text, style);
            GUI.color = old;
        }

        public static void DestroySafely(Object obj)
        {
            if (obj != null) Object.Destroy(obj);
        }
    }
}
