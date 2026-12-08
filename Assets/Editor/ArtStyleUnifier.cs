using System;
using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace Ferry.EditorTools
{
    public static class ArtStyleUnifier
    {
        private const int TexSize = 64;
        private const string TexDir = "Assets/Textures";

        [MenuItem("Ferry/Unify Art Style")]
        public static void Run()
        {
            GenerateAllTextures();
            UpdateMaterials();
            UpdateVolumeProfile();
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            Debug.Log("[ArtStyleUnifier] OK");
        }

        private static void GenerateAllTextures()
        {
            Directory.CreateDirectory(TexDir);

            WriteAndImport("BoatWood_Albedo.png", MakePlankTexture(4, horizontal: true,
                new Color(0.24f, 0.16f, 0.11f), new Color(0.32f, 0.22f, 0.15f),
                new Color(0.11f, 0.08f, 0.06f), rivets: true, saltWear: true, seed: 101));

            WriteAndImport("WeatheredWood_Albedo.png", MakePlankTexture(4, horizontal: true,
                new Color(0.38f, 0.34f, 0.30f), new Color(0.48f, 0.43f, 0.37f),
                new Color(0.16f, 0.14f, 0.13f), rivets: true, saltWear: true, seed: 202));

            WriteAndImport("WetRock_Albedo.png", MakeStoneTexture(
                new Color(0.22f, 0.26f, 0.31f), new Color(0.34f, 0.40f, 0.46f),
                new Color(0.11f, 0.14f, 0.18f), seed: 303));

            WriteAndImport("ShoreGrass_Albedo.png", MakeNoiseDitherTexture(
                new Color(0.11f, 0.17f, 0.15f), new Color(0.19f, 0.27f, 0.22f),
                new Color(0.24f, 0.22f, 0.19f), speckChance: 0.09f, seed: 404));

            WriteAndImport("PineFoliage_Albedo.png", MakeClusterTexture(
                new Color(0.08f, 0.14f, 0.13f), new Color(0.15f, 0.24f, 0.20f),
                new Color(0.23f, 0.34f, 0.30f), seed: 505));

            WriteAndImport("CloakFabric_Albedo.png", MakeWeaveTexture(
                new Color(0.56f, 0.58f, 0.62f), new Color(0.95f, 0.96f, 0.98f), seed: 606));

            WriteAndImport("LeatherGlove_Albedo.png", MakeLeatherTexture(
                new Color(0.32f, 0.22f, 0.16f), new Color(0.42f, 0.29f, 0.21f),
                new Color(0.18f, 0.12f, 0.09f), seed: 707));

            WriteAndImport("AgedBrass_Albedo.png", MakeMetalTexture(
                new Color(0.56f, 0.49f, 0.36f), new Color(0.72f, 0.64f, 0.48f),
                new Color(0.26f, 0.24f, 0.21f), seed: 808));

            WriteAndImport("BuoyRed_Albedo.png", MakeBuoyTexture(
                new Color(0.62f, 0.15f, 0.13f), new Color(0.46f, 0.12f, 0.11f),
                new Color(0.34f, 0.21f, 0.16f), seed: 909));

            WriteAndImport("BuoyWhite_Albedo.png", MakeBuoyTexture(
                new Color(0.76f, 0.76f, 0.73f), new Color(0.60f, 0.62f, 0.61f),
                new Color(0.36f, 0.28f, 0.22f), seed: 959));

            WriteAndImport("LanternGlass_Albedo.png", MakeLanternGlassTexture(seed: 1010));

            WriteAndImport("Skin_Albedo.png", MakeSkinTexture(
                new Color(0.62f, 0.48f, 0.38f), new Color(0.74f, 0.59f, 0.47f), seed: 1111));

            WriteAndImport("CliffRock_Albedo.png", MakeCliffTexture(
                new Color(0.21f, 0.26f, 0.33f), new Color(0.34f, 0.41f, 0.49f),
                new Color(0.11f, 0.14f, 0.19f), seed: 1212));
        }

        private static void WriteAndImport(string fileName, Texture2D tex)
        {
            string path = Path.Combine(TexDir, fileName).Replace('\\', '/');
            File.WriteAllBytes(path, tex.EncodeToPNG());
            UnityEngine.Object.DestroyImmediate(tex);

            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate);
            var imp = AssetImporter.GetAtPath(path) as TextureImporter;
            if (imp == null) return;
            imp.filterMode = FilterMode.Point;
            imp.textureCompression = TextureImporterCompression.Uncompressed;
            imp.npotScale = TextureImporterNPOTScale.None;
            imp.wrapMode = TextureWrapMode.Repeat;
            imp.mipmapEnabled = true;
            imp.mipMapBias = -0.5f;
            imp.anisoLevel = 4;
            imp.SaveAndReimport();
        }

        private static Texture2D NewCanvas() => new Texture2D(TexSize, TexSize, TextureFormat.RGBA32, false);

        private static float Hash(int x, int y, int seed)
        {
            unchecked
            {
                uint h = (uint)(x * 374761393 + y * 668265263 + seed * 1442695041);
                h = (h ^ (h >> 13)) * 1274126177u;
                return ((h ^ (h >> 16)) & 0xFFFFu) / 65535f;
            }
        }

        private static float CellNoise(int x, int y, int step, int seed)
        {
            int gx = Mathf.FloorToInt(x / (float)step);
            int gy = Mathf.FloorToInt(y / (float)step);
            return Hash(gx, gy, seed);
        }

        private static Texture2D MakePlankTexture(int planks, bool horizontal, Color dark, Color light, Color seam, bool rivets, bool saltWear, int seed)
        {
            var tex = NewCanvas();
            int span = TexSize / planks;
            for (int y = 0; y < TexSize; y++)
            {
                for (int x = 0; x < TexSize; x++)
                {
                    int u = horizontal ? x : y;
                    int v = horizontal ? y : x;
                    int plankIdx = v / span;
                    int localV = v % span;

                    if (localV == 0)
                    {
                        tex.SetPixel(x, y, seam);
                        continue;
                    }

                    float plankTone = Hash(plankIdx, 7, seed) * 0.45f;
                    int grainCoord = (u / 2) + (int)(Hash(plankIdx, v / 2, seed + 5) * 3f);
                    float grain = Hash(grainCoord / 2, v, seed + 13);
                    float t = Mathf.Clamp01(0.25f + plankTone * 0.5f + (grain - 0.5f) * 0.35f);
                    if (localV == 1) t = Mathf.Clamp01(t + 0.16f);
                    if (localV == span - 1) t = Mathf.Clamp01(t - 0.18f);
                    Color c = Color.Lerp(dark, light, t);

                    if (saltWear && (y < 7 || Hash(x / 3, y / 2, seed + 29) > 0.88f))
                    {
                        c = Color.Lerp(c, new Color(0.50f, 0.53f, 0.55f), 0.18f);
                    }

                    if (rivets && (u % 32 == 4 || u % 32 == 5) && (localV == 3 || localV == span - 4))
                    {
                        c = Color.Lerp(seam, new Color(0.28f, 0.27f, 0.26f), localV == 3 ? 0.5f : 0.15f);
                    }

                    tex.SetPixel(x, y, c);
                }
            }
            tex.Apply();
            return tex;
        }

        private static Texture2D MakeStoneTexture(Color dark, Color light, Color crack, int seed)
        {
            var tex = NewCanvas();
            for (int y = 0; y < TexSize; y++)
            {
                for (int x = 0; x < TexSize; x++)
                {
                    float block = CellNoise(x + (y / 8) * 3, y, 8, seed);
                    float detail = Hash(x / 2, y / 2, seed + 17);
                    float n = Mathf.Clamp01(block * 0.68f + detail * 0.32f);
                    Color c = Color.Lerp(dark, light, n);
                    bool edge = (x % 16 == 0 && Hash(x / 16, y / 4, seed + 31) > 0.45f)
                        || (y % 16 == 0 && Hash(x / 4, y / 16, seed + 41) > 0.45f);
                    if (edge) c = Color.Lerp(c, crack, 0.72f);
                    tex.SetPixel(x, y, c);
                }
            }
            tex.Apply();
            return tex;
        }

        private static Texture2D MakeNoiseDitherTexture(Color a, Color b, Color pebble, float speckChance, int seed)
        {
            var tex = NewCanvas();
            for (int y = 0; y < TexSize; y++)
            {
                for (int x = 0; x < TexSize; x++)
                {
                    float coarse = CellNoise(x, y, 4, seed);
                    float fine = Hash(x, y, seed + 11);
                    float bayer = ((x & 1) ^ (y & 1)) * 0.14f;
                    float t = Mathf.Clamp01(coarse * 0.65f + fine * 0.25f + bayer);
                    Color c = t < 0.35f ? a : (t < 0.75f ? Color.Lerp(a, b, 0.55f) : b);
                    if (Hash(x / 2, y / 2, seed + 53) > 1f - speckChance)
                    {
                        c = pebble;
                    }
                    tex.SetPixel(x, y, c);
                }
            }
            tex.Apply();
            return tex;
        }

        private static Texture2D MakeClusterTexture(Color deep, Color mid, Color tip, int seed)
        {
            var tex = NewCanvas();
            for (int y = 0; y < TexSize; y++)
            {
                for (int x = 0; x < TexSize; x++)
                {
                    float cl = CellNoise(x, y, 4, seed);
                    float h = Hash(x, y, seed + 19);
                    Color c = cl < 0.40f ? deep : (cl < 0.78f ? mid : tip);
                    if (h > 0.86f) c = tip;
                    else if (h < 0.18f) c = deep;
                    tex.SetPixel(x, y, c);
                }
            }
            tex.Apply();
            return tex;
        }

        private static Texture2D MakeWeaveTexture(Color dark, Color light, int seed)
        {
            var tex = NewCanvas();
            for (int y = 0; y < TexSize; y++)
            {
                for (int x = 0; x < TexSize; x++)
                {
                    int thread = (x & 1) ^ (y & 1);
                    float fold = CellNoise(x, y, 4, seed + 3);
                    float jitter = Hash(x, y, seed);
                    float t = Mathf.Clamp01(0.18f + thread * 0.28f + fold * 0.38f + jitter * 0.16f);
                    Color c = Color.Lerp(dark, light, t);
                    if (x == 31 || x == 32)
                    {
                        c = Color.Lerp(c, dark * 0.68f, x == 31 ? 0.55f : 0.30f);
                    }
                    tex.SetPixel(x, y, c);
                }
            }
            tex.Apply();
            return tex;
        }

        private static Texture2D MakeLanternGlassTexture(int seed)
        {
            var tex = NewCanvas();
            Color core = new Color(1.0f, 0.96f, 0.72f);
            Color warm = new Color(0.96f, 0.76f, 0.36f);
            Color rim = new Color(0.74f, 0.44f, 0.16f);
            for (int y = 0; y < TexSize; y++)
            {
                for (int x = 0; x < TexSize; x++)
                {
                    float dx = (x - 31.5f) / 31f;
                    float dy = (y - 31.5f) / 31f;
                    float dist = Mathf.Sqrt(dx * dx + dy * dy);
                    float flicker = Hash(x / 4, y / 4, seed) * 0.16f;
                    float radial = Mathf.Clamp01(dist + flicker - 0.08f);
                    float step = Mathf.Floor(radial * 4f) / 3f;
                    Color c = step < 0.34f ? core : (step < 0.68f ? warm : rim);
                    tex.SetPixel(x, y, c);
                }
            }
            tex.Apply();
            return tex;
        }

        private static Texture2D MakeSkinTexture(Color mid, Color light, int seed)
        {
            var tex = NewCanvas();
            for (int y = 0; y < TexSize; y++)
            {
                for (int x = 0; x < TexSize; x++)
                {
                    float coarse = CellNoise(x, y, 4, seed);
                    float fine = Hash(x / 2, y / 2, seed + 17);
                    float t = Mathf.Floor(Mathf.Clamp01(coarse * 0.65f + fine * 0.35f) * 3f) / 2f;
                    tex.SetPixel(x, y, Color.Lerp(mid, light, t));
                }
            }
            tex.Apply();
            return tex;
        }

        private static Texture2D MakeCliffTexture(Color dark, Color light, Color fissure, int seed)
        {
            var tex = NewCanvas();
            for (int y = 0; y < TexSize; y++)
            {
                for (int x = 0; x < TexSize; x++)
                {
                    float strata = CellNoise(x + (y / 4) * 2, y, 4, seed);
                    float block = CellNoise(x, y, 8, seed + 9);
                    float n = Mathf.Floor(Mathf.Clamp01(strata * 0.55f + block * 0.45f) * 4f) / 3f;
                    Color c = Color.Lerp(dark, light, n);
                    bool crack = (y % 12 == 0 && Hash(x / 3, y / 12, seed + 23) > 0.35f)
                        || (x % 20 == 0 && Hash(x / 20, y / 4, seed + 41) > 0.55f);
                    if (crack) c = Color.Lerp(c, fissure, 0.78f);
                    tex.SetPixel(x, y, c);
                }
            }
            tex.Apply();
            return tex;
        }

        private static Texture2D MakeLeatherTexture(Color mid, Color light, Color stitch, int seed)
        {
            var tex = NewCanvas();
            for (int y = 0; y < TexSize; y++)
            {
                for (int x = 0; x < TexSize; x++)
                {
                    float cell = CellNoise(x, y, 3, seed);
                    float fine = Hash(x, y, seed + 7);
                    Color c = Color.Lerp(mid, light, cell * 0.6f + fine * 0.4f);
                    if ((x == 4 || x == TexSize - 5) && (y % 6 < 3))
                    {
                        c = stitch;
                    }
                    tex.SetPixel(x, y, c);
                }
            }
            tex.Apply();
            return tex;
        }

        private static Texture2D MakeMetalTexture(Color mid, Color highlight, Color dark, int seed)
        {
            var tex = NewCanvas();
            for (int y = 0; y < TexSize; y++)
            {
                for (int x = 0; x < TexSize; x++)
                {
                    float streak = Hash(x / 4, y, seed);
                    float pat = CellNoise(x, y, 4, seed + 23);
                    Color c = Color.Lerp(mid, highlight, Mathf.Clamp01(streak * 0.55f + pat * 0.45f));
                    if (pat < 0.22f) c = Color.Lerp(c, dark, 0.55f);
                    if ((x % 32 == 3 || x % 32 == 4) && (y % 32 == 3 || y % 32 == 4)) c = dark;
                    tex.SetPixel(x, y, c);
                }
            }
            tex.Apply();
            return tex;
        }

        private static Texture2D MakeBuoyTexture(Color baseCol, Color wornCol, Color rustCol, int seed)
        {
            var tex = NewCanvas();
            for (int y = 0; y < TexSize; y++)
            {
                for (int x = 0; x < TexSize; x++)
                {
                    float patch = CellNoise(x, y, 4, seed);
                    float h = Hash(x, y, seed + 37);
                    Color c = patch > 0.45f ? baseCol : wornCol;
                    if (y < 14 || (h > 0.87f && patch < 0.48f))
                    {
                        c = Color.Lerp(c, rustCol, y < 10 ? 0.80f : 0.55f);
                    }
                    tex.SetPixel(x, y, c);
                }
            }
            tex.Apply();
            return tex;
        }

        private static void UpdateMaterials()
        {
            var boatWood = LoadTex("BoatWood_Albedo.png");
            var weathered = LoadTex("WeatheredWood_Albedo.png");
            var stone = LoadTex("WetRock_Albedo.png");
            var grass = LoadTex("ShoreGrass_Albedo.png");
            var pine = LoadTex("PineFoliage_Albedo.png");
            var cloak = LoadTex("CloakFabric_Albedo.png");
            var leather = LoadTex("LeatherGlove_Albedo.png");
            var brass = LoadTex("AgedBrass_Albedo.png");
            var buoyRed = LoadTex("BuoyRed_Albedo.png");
            var buoyWhite = LoadTex("BuoyWhite_Albedo.png");
            var lanternTex = LoadTex("LanternGlass_Albedo.png");
            var skinTex = LoadTex("Skin_Albedo.png");
            var cliffTex = LoadTex("CliffRock_Albedo.png");

            StyleMat("Boat_Wood.mat", boatWood, new Color(0.62f, 0.54f, 0.46f), 0.16f, 0f, new Vector2(2f, 2f));
            StyleMat("Boat_WoodDark.mat", boatWood, new Color(0.44f, 0.39f, 0.35f), 0.14f, 0f, new Vector2(2f, 2f));
            StyleMat("Boat_Metal.mat", brass, new Color(0.64f, 0.56f, 0.42f), 0.36f, 0.52f, Vector2.one);
            StyleMat("Motor_Iron.mat", brass, new Color(0.26f, 0.28f, 0.31f), 0.32f, 0.48f, Vector2.one);

            StyleMat("Shore_WeatheredWood.mat", weathered, new Color(0.74f, 0.70f, 0.64f), 0.14f, 0f, new Vector2(1.5f, 1.5f));
            StyleMat("Shore_PaintedWood.mat", weathered, new Color(0.36f, 0.46f, 0.48f), 0.16f, 0f, new Vector2(1.5f, 1.5f));
            StyleMat("Shore_Slate.mat", stone, new Color(0.18f, 0.23f, 0.27f), 0.18f, 0f, new Vector2(2f, 2f));
            StyleMat("Shore_Foundation.mat", stone, new Color(0.34f, 0.38f, 0.41f), 0.16f, 0f, new Vector2(2f, 2f));
            StyleMat("Rock_Stone.mat", stone, new Color(0.70f, 0.76f, 0.82f), 0.18f, 0f, new Vector2(1.2f, 1.2f));
            EnsureAndStyleMat("Cliff_Rock.mat", cliffTex, new Color(0.84f, 0.88f, 0.94f), 0.16f, 0f, new Vector2(5f, 5f));

            StyleMat("Buoy_Red.mat", buoyRed, new Color(0.86f, 0.84f, 0.82f), 0.18f, 0f, Vector2.one);
            StyleMat("Buoy_White.mat", buoyWhite, new Color(0.86f, 0.86f, 0.84f), 0.18f, 0f, Vector2.one);

            StyleMat("Cloak_A.mat", cloak, new Color(0.24f, 0.29f, 0.33f), 0.10f, 0f, Vector2.one);
            StyleMat("Cloak_B.mat", cloak, new Color(0.36f, 0.22f, 0.17f), 0.10f, 0f, Vector2.one);
            EnsureAndStyleMat("Cloak_C.mat", cloak, new Color(0.17f, 0.24f, 0.20f), 0.10f, 0f, Vector2.one);
            StyleMat("Hat_Felt.mat", cloak, new Color(0.20f, 0.15f, 0.12f), 0.10f, 0f, Vector2.one);
            StyleMat("Glove_Leather.mat", leather, new Color(0.72f, 0.64f, 0.56f), 0.22f, 0f, Vector2.one);
            StyleMat("Skin.mat", skinTex, new Color(0.86f, 0.74f, 0.64f), 0.12f, 0f, new Vector2(2f, 2f));

            StyleMat("Island_Grass.mat", grass, new Color(0.76f, 0.84f, 0.80f), 0.10f, 0f, new Vector2(6f, 6f));
            StyleMat("Tree_Pine.mat", pine, new Color(0.74f, 0.82f, 0.80f), 0.10f, 0f, Vector2.one);
            StyleMat("Reed_Foliage.mat", pine, new Color(0.26f, 0.35f, 0.24f), 0.12f, 0f, Vector2.one);

            StyleMat("Gauge_Lamp.mat", brass, new Color(0.90f, 0.70f, 0.34f), 0.28f, 0.25f, Vector2.one,
                new Color(0.85f, 0.58f, 0.22f));
            StyleMat("Gauge_Bead.mat", brass, new Color(0.90f, 0.70f, 0.34f), 0.28f, 0.25f, Vector2.one);
            StyleMat("Lantern_Glow.mat", lanternTex, new Color(1.0f, 0.92f, 0.74f), 0.22f, 0f, Vector2.one,
                new Color(2.6f, 1.45f, 0.42f));
        }

        private static Texture2D LoadTex(string name) =>
            AssetDatabase.LoadAssetAtPath<Texture2D>(Path.Combine(TexDir, name).Replace('\\', '/'));

        private static void EnsureAndStyleMat(string matName, Texture2D albedo, Color tint, float smoothness, float metallic, Vector2 tile)
        {
            string path = "Assets/Materials/" + matName;
            var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (mat == null)
            {
                Shader lit = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
                mat = new Material(lit);
                AssetDatabase.CreateAsset(mat, path);
            }
            StyleMat(matName, albedo, tint, smoothness, metallic, tile);
        }

        private static void StyleMat(string matName, Texture2D albedo, Color tint, float smoothness, float metallic, Vector2 tile, Color? emission = null)
        {
            string path = "Assets/Materials/" + matName;
            var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (mat == null) return;

            mat.SetTexture("_BumpMap", null);
            mat.DisableKeyword("_NORMALMAP");
            if (albedo != null)
            {
                mat.SetTexture("_BaseMap", albedo);
                mat.SetTextureScale("_BaseMap", tile);
                if (mat.HasProperty("_MainTex"))
                {
                    mat.SetTexture("_MainTex", albedo);
                    mat.SetTextureScale("_MainTex", tile);
                }
            }
            if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", tint);
            if (mat.HasProperty("_Color")) mat.SetColor("_Color", tint);
            if (mat.HasProperty("_Smoothness")) mat.SetFloat("_Smoothness", smoothness);
            if (mat.HasProperty("_Metallic")) mat.SetFloat("_Metallic", metallic);
            if (emission.HasValue && mat.HasProperty("_EmissionColor"))
            {
                mat.EnableKeyword("_EMISSION");
                mat.SetColor("_EmissionColor", emission.Value);
            }
            EditorUtility.SetDirty(mat);
        }

        private static void UpdateVolumeProfile()
        {
            var profile = AssetDatabase.LoadAssetAtPath<VolumeProfile>("Assets/Settings/FerryVolumeProfile.asset");
            if (profile == null) return;

            if (!profile.TryGet(out Tonemapping tone)) tone = profile.Add<Tonemapping>(true);
            tone.active = true;
            tone.mode.Override(TonemappingMode.ACES);

            if (!profile.TryGet(out Bloom bloom)) bloom = profile.Add<Bloom>(true);
            bloom.active = true;
            bloom.threshold.Override(0.88f);
            bloom.intensity.Override(0.42f);
            bloom.scatter.Override(0.68f);

            if (!profile.TryGet(out ColorAdjustments ca)) ca = profile.Add<ColorAdjustments>(true);
            ca.active = true;
            ca.postExposure.Override(0.10f);
            ca.contrast.Override(10f);
            ca.saturation.Override(-6f);
            ca.colorFilter.Override(new Color(0.96f, 0.98f, 1.0f));

            if (!profile.TryGet(out Vignette vig)) vig = profile.Add<Vignette>(true);
            vig.active = true;
            vig.intensity.Override(0.22f);
            vig.smoothness.Override(0.48f);

            EditorUtility.SetDirty(profile);
        }
    }
}
