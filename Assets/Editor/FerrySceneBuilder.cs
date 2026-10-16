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
            Material water = CreateLit("Water", new Color(0.012f, 0.045f, 0.07f), 0.55f);
            // Без отражений неба вода остаётся тёмной, блики дают только луна и фонарь.
            water.SetFloat("_EnvironmentReflections", 0f);
            water.EnableKeyword("_ENVIRONMENTREFLECTIONS_OFF");
            EditorUtility.SetDirty(water);
            Material wood = CreateLit("Boat_Wood", new Color(0.50f, 0.30f, 0.16f), 0.2f);
            Material woodDark = CreateLit("Boat_WoodDark", new Color(0.30f, 0.18f, 0.10f), 0.2f);
            Material metal = CreateLit("Boat_Metal", new Color(0.18f, 0.18f, 0.20f), 0.5f);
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
            light.color = new Color(1f, 0.62f, 0.28f);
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
            var sky = new Material(Shader.Find("Skybox/Procedural"));
            sky.SetColor("_SkyTint", new Color(0.10f, 0.14f, 0.26f));
            sky.SetColor("_GroundColor", new Color(0.03f, 0.05f, 0.08f));
            sky.SetFloat("_Exposure", 0.45f);
            sky.SetFloat("_AtmosphereThickness", 0.55f);
            sky.SetFloat("_SunSize", 0f);
            AssetDatabase.CreateAsset(sky, $"{MaterialsDir}/Sky.mat");

            RenderSettings.skybox = sky;
            RenderSettings.ambientMode = AmbientMode.Flat;
            RenderSettings.ambientLight = new Color(0.12f, 0.15f, 0.24f);
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.ExponentialSquared;
            RenderSettings.fogColor = new Color(0.05f, 0.08f, 0.12f);
            RenderSettings.fogDensity = 0.028f;

            var moon = new GameObject("Moonlight");
            moon.transform.rotation = Quaternion.Euler(38f, -28f, 0f);
            var light = moon.AddComponent<Light>();
            light.type = LightType.Directional;
            light.color = new Color(0.50f, 0.60f, 0.90f);
            light.intensity = 1.8f;
            light.shadows = LightShadows.Soft;
            RenderSettings.sun = light;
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
