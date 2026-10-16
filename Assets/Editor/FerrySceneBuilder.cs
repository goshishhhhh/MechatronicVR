using System.IO;
using Ferry.Boat;
using Ferry.Platform;
using Ferry.Water;
using Ferry.XR;
using Unity.XR.CoreUtils;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEditor.XR.Management;
using UnityEditor.XR.Management.Metadata;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.XR;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using ShadowCastingMode = UnityEngine.Rendering.ShadowCastingMode;
using UnityEngine.XR.Management;
using UnityEngine.XR.OpenXR;
using UnityEngine.XR.OpenXR.Features.Interactions;

namespace Ferry.EditorTools
{
    /// <summary>Собирает основную сцену «Паромщика» и настраивает XR одной командой меню.</summary>
    public static class FerrySceneBuilder
    {
        private const string ScenePath = "Assets/Scenes/Main.unity";
        private const string ModelPath = "Assets/Models/Ferry/FerryBoat.fbx";
        private const string MaterialsDir = "Assets/Materials";

        [MenuItem("Ferry/Build Main Scene")]
        public static void Build()
        {
            ConfigureXr();

            Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

            Directory.CreateDirectory(MaterialsDir);
            // Море: свой шейдер с вырезом под корпус, чтобы вода не просвечивала внутри лодки.
            Material water = LoadOrCreate("Water", "Ferry/Sea");
            water.shader = Shader.Find("Ferry/Sea");
            water.SetColor("_BaseColor", new Color(0.012f, 0.045f, 0.07f));
            water.SetFloat("_Smoothness", 0.55f);
            EditorUtility.SetDirty(water);
            Material wood = CreateLit("Boat_Wood", new Color(0.50f, 0.30f, 0.16f), 0.2f);
            Material woodDark = CreateLit("Boat_WoodDark", new Color(0.30f, 0.18f, 0.10f), 0.2f);
            Material metal = CreateLit("Boat_Metal", new Color(0.18f, 0.18f, 0.20f), 0.5f);

            // Доски: процедурная текстура, цвет берётся из неё.
            Texture2D woodTex = CreateWoodTexture();
            wood.SetTexture("_BaseMap", woodTex);
            wood.SetColor("_BaseColor", Color.white);
            woodDark.SetTexture("_BaseMap", woodTex);
            woodDark.SetColor("_BaseColor", new Color(0.62f, 0.58f, 0.55f));
            EditorUtility.SetDirty(wood);
            EditorUtility.SetDirty(woodDark);
            Material glow = CreateLit("Lantern_Glow", new Color(1f, 0.65f, 0.25f), 0.3f);
            // Unlit: стекло светится всегда, независимо от ключей эмиссии у Lit.
            glow.shader = Shader.Find("Universal Render Pipeline/Unlit");
            glow.SetColor("_BaseColor", new Color(1f, 0.62f, 0.22f));
            EditorUtility.SetDirty(glow);

            ConfigureEnvironment();

            // Вода
            var waterGo = new GameObject("Water", typeof(MeshFilter), typeof(MeshRenderer), typeof(WaterSurface));
            waterGo.GetComponent<MeshRenderer>().sharedMaterial = water;

            // Лодка
            var boatRoot = new GameObject("Ferry");
            var motion = boatRoot.AddComponent<BoatMotion>();
            boatRoot.AddComponent<HullWaterCutout>();
            var controller = boatRoot.AddComponent<BoatController>();
            SetField(controller, "boat", motion);

            var modelAsset = AssetDatabase.LoadAssetAtPath<GameObject>(ModelPath);
            if (modelAsset == null)
            {
                Debug.LogError($"Не найдена модель {ModelPath}");
            }
            else
            {
                var model = (GameObject)PrefabUtility.InstantiatePrefab(modelAsset);
                model.name = "Model";
                model.transform.SetParent(boatRoot.transform, false);
                // Импортёр кладёт на корень FBX поворот на 180°, а внутри модель уже смотрит носом в +Z.
                model.transform.localRotation = Quaternion.identity;
                AssignMaterials(model, wood, woodDark, metal, glow);
            }

            // Свет фонаря
            var lanternLight = new GameObject("LanternLight");
            lanternLight.transform.SetParent(boatRoot.transform, false);
            lanternLight.transform.localPosition = new Vector3(0f, 1.05f, 1.4f);
            var light = lanternLight.AddComponent<Light>();
            light.type = LightType.Point;
            light.color = new Color(1f, 0.72f, 0.42f);
            light.intensity = 2.2f;
            light.range = 9f;
            light.shadows = LightShadows.Soft;

            // XR-рига: игрок сидит на среднем сиденье
            Camera seatCamera = BuildXrRig(boatRoot.transform);

            // Системы: мост к платформе и экранный индикатор
            var systems = new GameObject("Systems");
            var bridge = systems.AddComponent<PlatformBridge>();
            SetField(bridge, "boat", motion);
            var hud = systems.AddComponent<PlatformDebugHud>();
            SetField(hud, "bridge", bridge);
            systems.AddComponent<FullscreenToggle>();
            var views = systems.AddComponent<CameraViews>();
            SetField(views, "boat", motion);
            SetField(views, "seatCamera", seatCamera);

            waterGo.GetComponent<WaterSurface>().SetTarget(boatRoot.transform);

            Directory.CreateDirectory("Assets/Scenes");
            EditorSceneManager.SaveScene(scene, ScenePath);
            EditorBuildSettings.scenes = new[] { new EditorBuildSettingsScene(ScenePath, true) };
            AssetDatabase.SaveAssets();
            Debug.Log("Ferry: сцена собрана — " + ScenePath);
        }

        private static Material CreateLit(string name, Color color, float smoothness)
        {
            string path = $"{MaterialsDir}/{name}.mat";
            var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (mat == null)
            {
                mat = new Material(Shader.Find("Universal Render Pipeline/Lit"));
                AssetDatabase.CreateAsset(mat, path);
            }

            mat.SetColor("_BaseColor", color);
            mat.SetFloat("_Smoothness", smoothness);
            mat.SetFloat("_Metallic", 0f);
            EditorUtility.SetDirty(mat);
            return mat;
        }

        private static Material LoadOrCreate(string name, string shaderName)
        {
            string path = $"{MaterialsDir}/{name}.mat";
            var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (mat == null)
            {
                mat = new Material(Shader.Find(shaderName));
                AssetDatabase.CreateAsset(mat, path);
            }

            return mat;
        }

        /// <summary>Тайлящаяся текстура досок: 4 доски на плитку, волокна, швы между досками.</summary>
        private static Texture2D CreateWoodTexture()
        {
            const int size = 256;
            const int planks = 4;
            var tex = new Texture2D(size, size, TextureFormat.RGB24, true);
            var rng = new System.Random(7);
            var plankTint = new float[planks];
            var plankPhase = new float[planks];
            for (int i = 0; i < planks; i++)
            {
                plankTint[i] = 0.86f + (float)rng.NextDouble() * 0.26f;
                plankPhase[i] = (float)rng.NextDouble();
            }

            var baseColor = new Color(0.36f, 0.21f, 0.11f);
            for (int y = 0; y < size; y++)
            {
                float v = y / (float)size;
                int plank = Mathf.Min(planks - 1, (int)(v * planks));
                float local = v * planks - plank;
                for (int x = 0; x < size; x++)
                {
                    float u = x / (float)size;
                    // Периодические гармоники, чтобы плитка стыковалась без швов.
                    float g = 0.5f
                        + 0.22f * Mathf.Sin(2f * Mathf.PI * (2f * u + 0.35f * Mathf.Sin(2f * Mathf.PI * (3f * v + plankPhase[plank]))))
                        + 0.14f * Mathf.Sin(2f * Mathf.PI * (5f * u + plankPhase[plank] * 3f + 0.2f * Mathf.Sin(2f * Mathf.PI * 7f * v)))
                        + 0.08f * Mathf.Sin(2f * Mathf.PI * (11f * u + 0.4f * Mathf.Sin(2f * Mathf.PI * 13f * v)));
                    float shade = plankTint[plank] * (0.80f + 0.34f * g);
                    float noise = 1f + ((float)rng.NextDouble() - 0.5f) * 0.06f;

                    // Шов между досками
                    float seam = Mathf.Min(local, 1f - local);
                    float seamDark = seam < 0.045f ? Mathf.Lerp(0.38f, 1f, seam / 0.045f) : 1f;

                    Color c = baseColor * (shade * noise * seamDark);
                    c.a = 1f;
                    tex.SetPixel(x, y, c);
                }
            }

            tex.Apply();
            Directory.CreateDirectory("Assets/Textures");
            const string path = "Assets/Textures/Wood.png";
            File.WriteAllBytes(path, tex.EncodeToPNG());
            AssetDatabase.ImportAsset(path);
            return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        }

        private static void AssignMaterials(GameObject model, params Material[] materials)
        {
            foreach (var renderer in model.GetComponentsInChildren<Renderer>(true))
            {
                var slots = renderer.sharedMaterials;
                for (int i = 0; i < slots.Length; i++)
                {
                    if (slots[i] == null)
                    {
                        continue;
                    }

                    foreach (var m in materials)
                    {
                        if (m.name == slots[i].name)
                        {
                            slots[i] = m;
                        }
                    }
                }

                renderer.sharedMaterials = slots;
            }
        }

        private static void ConfigureEnvironment()
        {
            var sky = new Material(Shader.Find("Ferry/NightSky"));
            AssetDatabase.CreateAsset(sky, $"{MaterialsDir}/Sky.mat");

            RenderSettings.skybox = sky;
            RenderSettings.ambientMode = AmbientMode.Flat;
            RenderSettings.ambientLight = new Color(0.12f, 0.15f, 0.24f);
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.ExponentialSquared;
            RenderSettings.fogColor = new Color(0.05f, 0.08f, 0.12f);
            RenderSettings.fogDensity = 0.028f;

            var moon = new GameObject("Moonlight");
            // Свет идёт к игроку: луна стоит впереди над горизонтом, блик на воде ведёт к лодке.
            moon.transform.rotation = Quaternion.Euler(21f, 205f, 0f);
            var light = moon.AddComponent<Light>();
            light.type = LightType.Directional;
            light.color = new Color(0.50f, 0.60f, 0.90f);
            light.intensity = 1.8f;
            light.shadows = LightShadows.Soft;
            RenderSettings.sun = light;
            moon.AddComponent<SkyMoon>();
        }

        private static Camera BuildXrRig(Transform parent)
        {
            var originGo = new GameObject("XR Origin");
            originGo.transform.SetParent(parent, false);
            originGo.transform.localPosition = new Vector3(0f, 0f, -0.35f);

            var offset = new GameObject("Camera Offset");
            offset.transform.SetParent(originGo.transform, false);
            offset.transform.localPosition = new Vector3(0f, 0.95f, 0f);

            var camGo = new GameObject("Main Camera") { tag = "MainCamera" };
            camGo.transform.SetParent(offset.transform, false);
            var cam = camGo.AddComponent<Camera>();
            cam.nearClipPlane = 0.05f;
            cam.farClipPlane = 300f;
            cam.clearFlags = CameraClearFlags.Skybox;
            camGo.AddComponent<AudioListener>();

            var driver = camGo.AddComponent<TrackedPoseDriver>();
            driver.positionInput = new InputActionProperty(new InputAction("Position", binding: "<XRHMD>/centerEyePosition"));
            driver.rotationInput = new InputActionProperty(new InputAction("Rotation", binding: "<XRHMD>/centerEyeRotation"));
            driver.trackingStateInput = new InputActionProperty(new InputAction("Tracking State", binding: "<XRHMD>/trackingState"));

            var desktopLook = camGo.AddComponent<DesktopLook>();
            SetField(desktopLook, "poseDriver", driver);

            var origin = originGo.AddComponent<XROrigin>();
            origin.Origin = originGo;
            origin.CameraFloorOffsetObject = offset;
            origin.Camera = cam;
            origin.RequestedTrackingOriginMode = XROrigin.TrackingOriginMode.Device;
            origin.CameraYOffset = 0.95f;

            var calibrator = originGo.AddComponent<SeatCalibrator>();
            SetField(calibrator, "cameraOffset", offset.transform);
            SetField(calibrator, "head", camGo.transform);
            return cam;
        }

        private static void ConfigureXr()
        {
            const BuildTargetGroup group = BuildTargetGroup.Standalone;

            EditorBuildSettings.TryGetConfigObject(XRGeneralSettings.k_SettingsKey, out XRGeneralSettingsPerBuildTarget perTarget);
            if (perTarget == null)
            {
                Directory.CreateDirectory("Assets/XR");
                perTarget = ScriptableObject.CreateInstance<XRGeneralSettingsPerBuildTarget>();
                AssetDatabase.CreateAsset(perTarget, "Assets/XR/XRGeneralSettingsPerBuildTarget.asset");
                EditorBuildSettings.AddConfigObject(XRGeneralSettings.k_SettingsKey, perTarget, true);
            }

            if (!perTarget.HasSettingsForBuildTarget(group))
            {
                perTarget.CreateDefaultSettingsForBuildTarget(group);
            }

            if (!perTarget.HasManagerSettingsForBuildTarget(group))
            {
                perTarget.CreateDefaultManagerSettingsForBuildTarget(group);
            }

            XRGeneralSettings general = perTarget.SettingsForBuildTarget(group);
            XRManagerSettings manager = perTarget.ManagerSettingsForBuildTarget(group);
            general.InitManagerOnStart = true;

            bool assigned = XRPackageMetadataStore.AssignLoader(manager, "UnityEngine.XR.OpenXR.OpenXRLoader", group);
            Debug.Log("Ferry: OpenXR loader assigned = " + assigned);

            var openXr = OpenXRSettings.GetSettingsForBuildTargetGroup(group);
            if (openXr != null)
            {
                var touch = openXr.GetFeature<OculusTouchControllerProfile>();
                if (touch != null)
                {
                    touch.enabled = true;
                }

                EditorUtility.SetDirty(openXr);
            }

            EditorUtility.SetDirty(perTarget);
            EditorUtility.SetDirty(general);
            EditorUtility.SetDirty(manager);
            AssetDatabase.SaveAssets();
        }

        private static void SetField(Object target, string field, Object value)
        {
            var so = new SerializedObject(target);
            so.FindProperty(field).objectReferenceValue = value;
            so.ApplyModifiedPropertiesWithoutUndo();
        }
    }
}
