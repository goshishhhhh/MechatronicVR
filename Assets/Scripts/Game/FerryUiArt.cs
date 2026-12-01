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

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetFonts() => _cachedUiFont = null;

        public static Font CreateSerifFont(int size)
        {
            Font font = Font.CreateDynamicFontFromOSFont(
                new[] { "Palatino Linotype", "Georgia", "Cambria", "Times New Roman" },
                size);
            if (font != null)
            {
                font.hideFlags = HideFlags.DontSave;
                return font;
            }
            return Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        }

        public static Font GetUiFont()
        {
            if (_cachedUiFont == null)
            {
                _cachedUiFont = CreateSerifFont(20);
            }
            return _cachedUiFont;
        }

        public static Texture2D MakeSolid(Color color)
        {
            var tex = new Texture2D(1, 1, TextureFormat.RGBA32, false)
            {
                hideFlags = HideFlags.DontSave,
                wrapMode = TextureWrapMode.Clamp
            };
            tex.SetPixel(0, 0, color);
            tex.Apply();
            return tex;
        }

        public static Texture2D MakeRoundedRect(int size, int radius, Color topFill, Color bottomFill,
            Color border, int borderWidth, Color innerHighlight)
        {
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                hideFlags = HideFlags.DontSave,
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp
            };

            float half = (size - 1) * 0.5f;
            float innerHalf = half - radius;
            for (int y = 0; y < size; y++)
            {
                float v = y / (float)(size - 1);
                Color grad = Color.Lerp(bottomFill, topFill, v);
                float dy = Mathf.Max(0f, Mathf.Abs(y - half) - innerHalf);

                for (int x = 0; x < size; x++)
                {
                    float dx = Mathf.Max(0f, Mathf.Abs(x - half) - innerHalf);
                    float signedDist = Mathf.Sqrt(dx * dx + dy * dy) - radius;
                    float outerAlpha = Mathf.Clamp01(0.75f - signedDist);
                    if (outerAlpha <= 0f)
                    {
                        tex.SetPixel(x, y, Color.clear);
                        continue;
                    }

                    float borderT = borderWidth > 0
                        ? Mathf.Clamp01((signedDist + borderWidth + 0.6f) * 0.9f)
                        : 0f;
                    Color fill = grad;
                    if (signedDist > -borderWidth - 2.2f && signedDist < -borderWidth + 0.2f && v > 0.5f)
                    {
                        fill = Color.Lerp(fill, innerHighlight, (v - 0.5f) * 2f * innerHighlight.a);
                    }

                    Color c = Color.Lerp(fill, border, borderT);
                    c.a *= outerAlpha;
                    tex.SetPixel(x, y, c);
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
                    tex.SetPixel(x, y, Color.Lerp(center, edge, d * d));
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
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp
            };

            float cx = (width - 1) * 0.5f;
            float cy = (height - 1) * 0.5f;
            for (int y = 0; y < height; y++)
            {
                float dy = Mathf.Abs(y - cy);
                for (int x = 0; x < width; x++)
                {
                    float u = x / (float)(width - 1);
                    float edgeFade = Mathf.Sin(u * Mathf.PI);
                    float lineAlpha = Mathf.Clamp01(1f - dy / 1.1f) * edgeFade * edgeFade;

                    float gemDist = Mathf.Abs(x - cx) + dy * 1.4f;
                    float gemAlpha = Mathf.Clamp01(1f - (gemDist - height * 0.25f) * 0.6f);

                    Color c = lineColor;
                    c.a *= lineAlpha;
                    if (gemAlpha > 0f)
                    {
                        Color g = gemColor;
                        g.a *= gemAlpha;
                        c = Color.Lerp(c, g, gemAlpha);
                        c.a = Mathf.Max(c.a, g.a);
                    }
                    tex.SetPixel(x, y, c);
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
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp
            };

            float half = (size - 1) * 0.5f;
            float r = half - 1.5f;
            for (int y = 0; y < size; y++)
            {
                float dy = y - half;
                for (int x = 0; x < size; x++)
                {
                    float dx = x - half;
                    float dist = Mathf.Sqrt(dx * dx + dy * dy) - r;
                    float alpha = Mathf.Clamp01(0.75f - dist);
                    if (alpha <= 0f)
                    {
                        tex.SetPixel(x, y, Color.clear);
                        continue;
                    }

                    float rim = Mathf.Clamp01((dist + 2.2f) * 0.9f);
                    Color c = Color.Lerp(fill, border, rim);
                    c.a *= alpha;
                    tex.SetPixel(x, y, c);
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
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp
            };

            float half = (size - 1) * 0.5f;
            float outerR = half - 2f;
            for (int y = 0; y < size; y++)
            {
                float dy = y - half;
                for (int x = 0; x < size; x++)
                {
                    float dx = x - half;
                    float r = Mathf.Sqrt(dx * dx + dy * dy);
                    float edgeAlpha = Mathf.Clamp01(outerR + 0.75f - r);
                    if (edgeAlpha <= 0f)
                    {
                        tex.SetPixel(x, y, Color.clear);
                        continue;
                    }

                    Color c = new Color(0.03f, 0.065f, 0.11f, 0.86f);
                    float bezel = Mathf.Clamp01(1f - Mathf.Abs(r - (outerR - 2.2f)) / 2.2f);
                    c = Color.Lerp(c, Brass, bezel);

                    float innerRing = Mathf.Clamp01(1f - Mathf.Abs(r - outerR * 0.76f) / 1.1f);
                    c = Color.Lerp(c, BrassSoft, innerRing * 0.65f);

                    float angle = Mathf.Atan2(dx, dy);
                    float deg = Mathf.Repeat(angle * Mathf.Rad2Deg + 360f, 90f);
                    float tickDist = Mathf.Min(deg, 90f - deg);
                    if (r > outerR * 0.66f && r < outerR * 0.88f && tickDist < 4f)
                    {
                        float tickAlpha = Mathf.Clamp01(1f - tickDist / 2.5f);
                        bool north = dy > 0f && Mathf.Abs(dx) < outerR * 0.25f;
                        c = Color.Lerp(c, north ? GoldTitle : Brass, tickAlpha * 0.85f);
                    }

                    c.a *= edgeAlpha;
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
                filterMode = FilterMode.Bilinear,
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
                    float bodyAlpha = fy >= 0.14f && fy <= 0.90f
                        ? Mathf.Clamp01(-dist * size * 0.55f + 0.5f)
                        : 0f;
                    if (bodyAlpha <= 0f)
                    {
                        tex.SetPixel(x, y, Color.clear);
                        continue;
                    }

                    Color baseCol = fx < 0f
                        ? new Color(1f, 0.86f, 0.50f, 1f)
                        : new Color(0.91f, 0.64f, 0.27f, 1f);
                    baseCol.a = bodyAlpha;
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
            GUI.Label(new Rect(rect.x + 1.5f, rect.y + 1.5f, rect.width, rect.height), text, style);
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
