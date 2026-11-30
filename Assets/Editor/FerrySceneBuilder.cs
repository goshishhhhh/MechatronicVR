using System.IO;
using Ferry.Audio;
using Ferry.Boat;
using Ferry.Game;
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
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;
using ShadowCastingMode = UnityEngine.Rendering.ShadowCastingMode;
using UnityEngine.XR.Management;
using UnityEngine.XR.OpenXR;
using UnityEngine.XR.OpenXR.Features.Interactions;

namespace Ferry.EditorTools
{
    /// <summary>Собирает основную сцену «Паромщика» и настраивает XR одной командой меню.</summary>
    public static partial class FerrySceneBuilder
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
            water.SetColor("_BaseColor", new Color(.033f, .075f, .088f));
            water.SetColor("_ZenithColor", new Color(.018f, .034f, .065f));
            water.SetColor("_HorizonColor", new Color(.115f, .18f, .22f));
            water.SetColor("_MoonColor", new Color(.87f, .94f, 1f));
            water.SetColor("_FoamColor", new Color(.40f, .56f, .62f));
            water.SetFloat("_MoonSize", .037f);
            water.SetFloat("_Smoothness", .57f);
            water.SetFloat("_DetailStrength", .63f);
            water.SetFloat("_ReflectionStrength", .83f);
            EditorUtility.SetDirty(water);
            Material wood = CreateLit("Boat_Wood", new Color(0.50f, 0.30f, 0.16f), 0.2f);
            Material woodDark = CreateLit("Boat_WoodDark", new Color(0.30f, 0.18f, 0.10f), 0.2f);
            Material metal = CreateLit("Boat_Metal", new Color(.12f, .14f, .15f), .44f);
            metal.SetFloat("_Metallic", .23f);

            // Доски: процедурная текстура, цвет берётся из неё.
            Texture2D woodTex = CreateWoodTexture();
            wood.SetTexture("_BaseMap", woodTex);
            wood.SetColor("_BaseColor", Color.white);
            woodDark.SetTexture("_BaseMap", woodTex);
            woodDark.SetColor("_BaseColor", new Color(0.78f, 0.74f, 0.70f));
            EditorUtility.SetDirty(wood);
            EditorUtility.SetDirty(woodDark);
            Material glow = CreateLit("Lantern_Glow", new Color(1f, 0.65f, 0.25f), 0.3f);
            // Unlit: стекло светится всегда, независимо от ключей эмиссии у Lit.
            glow.shader = Shader.Find("Universal Render Pipeline/Unlit");
            glow.SetColor("_BaseColor", new Color(1.9f, 1.12f, 0.42f));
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

            Transform oarPivotL = null, oarPivotR = null;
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

                // Части экземпляра префаба нельзя перепривязывать к другим объектам (Unity молча отказывает),
                // а вёслам нужны шарниры. Поэтому распаковываем модель лодки в обычную иерархию.
                PrefabUtility.UnpackPrefabInstance(model, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);

                oarPivotL = CreateOarPivot(model.transform, "OarPivot_L", "Oarlock_L", "Oar_L");
                oarPivotR = CreateOarPivot(model.transform, "OarPivot_R", "Oarlock_R", "Oar_R");
                AddLanternFrame(model.transform, metal);
            }

            // Гребец сидит на среднем сиденье; вёсла следуют за его руками
            var characterMats = new[]
            {
                CreateLit("Cloak_A", new Color(.15f, .19f, .22f), .18f),
                CreateLit("Skin", new Color(0.62f, 0.45f, 0.34f), 0.2f),
                CreateLit("Hat_Felt", new Color(0.14f, 0.09f, 0.07f), 0.15f),
            };
            var ferrymanRoot = new GameObject("FerrymanSeat");
            ferrymanRoot.transform.SetParent(boatRoot.transform, false);
            ferrymanRoot.transform.localPosition = new Vector3(0f, 0.145f, -0.35f);
            GameObject ferrymanModel = PlaceCharacter("Ferryman", ferrymanRoot.transform, characterMats, "Assets/Animation/Ferryman.controller");

            var rowing = boatRoot.AddComponent<OarRowing>();
            SetField(rowing, "boat", controller);
            SetField(rowing, "ferryman", ferrymanModel.GetComponent<Animator>());
            SetField(rowing, "leftPivot", oarPivotL);
            SetField(rowing, "rightPivot", oarPivotR);
            Material splashMat = LoadOrCreate("Splash", "Ferry/Foam");
            splashMat.SetColor("_Color", new Color(0.62f, 0.70f, 0.82f));
            EditorUtility.SetDirty(splashMat);
            SetField(rowing, "splashMaterial", splashMat);

            var view = boatRoot.AddComponent<FerrymanView>();
            Transform headT = ferrymanModel.transform.Find("Ferryman_Head");
            SetObjectArray(view, "headRenderers", headT != null ? new Object[] { headT.GetComponent<Renderer>() } : new Object[0]);

            var wake = boatRoot.AddComponent<BoatWake>();
            SetField(wake, "boat", controller);
            Material foamMat = LoadOrCreate("Foam", "Ferry/Foam");
            foamMat.SetColor("_Color", new Color(0.50f, 0.58f, 0.70f));
            EditorUtility.SetDirty(foamMat);
            SetField(wake, "foamMaterial", foamMat);

            // Свет фонаря
            var lanternLight = new GameObject("LanternLight");
            lanternLight.transform.SetParent(boatRoot.transform, false);
            lanternLight.transform.localPosition = new Vector3(0f, 1.05f, 1.4f);
            var light = lanternLight.AddComponent<Light>();
            light.type = LightType.Point;
            light.color = new Color(1f, .74f, .42f);
            light.intensity = 2.15f;
            light.range = 10.5f;
            light.shadows = LightShadows.Soft;
            var lightData = lanternLight.AddComponent<UniversalAdditionalLightData>();
            SetInt(lightData, "m_AdditionalLightsShadowResolutionTier", UniversalAdditionalLightData.AdditionalLightsShadowResolutionTierLow);
            lanternLight.AddComponent<FlickerLight>();
            AddFireSound(lanternLight, 0.35f, 12f);

            var lanternSway = boatRoot.AddComponent<LanternSway>();
            SetField(lanternSway, "motion", motion);
            SetField(lanternSway, "controller", controller);
            SetField(lanternSway, "glass", boatRoot.transform.Find("Model/Lantern_Glass"));
            SetField(lanternSway, "lamp", lanternLight.transform);

            // XR-рига: игрок сидит на среднем сиденье
            Camera seatCamera = BuildXrRig(boatRoot.transform);
            var rowingInput = boatRoot.AddComponent<MotionRowing>();
            SetField(rowingInput, "trackingSpace", seatCamera.transform.parent);
            SetField(controller, "motionRowing", rowingInput);

            // Системы: мост к платформе, bHaptics и экранный индикатор
            var systems = new GameObject("Systems");
            var bridge = systems.AddComponent<PlatformBridge>();
            SetField(bridge, "boat", motion);
            var haptics = systems.AddComponent<HapticsBridge>();
            SetField(haptics, "boat", motion);
            var hud = systems.AddComponent<PlatformDebugHud>();
            SetField(hud, "bridge", bridge);
            SetField(hud, "haptics", haptics);
            systems.AddComponent<FullscreenToggle>();
            systems.AddComponent<GameMenu>();
            var weather = systems.AddComponent<WeatherAtmosphere>();
            SetField(weather, "target", boatRoot.transform);
            SetField(weather, "rainMaterial", splashMat);
            var views = systems.AddComponent<CameraViews>();
            SetField(views, "boat", motion);
            SetField(views, "seatCamera", seatCamera);

            waterGo.GetComponent<WaterSurface>().SetTarget(boatRoot.transform);

            boatRoot.AddComponent<BoatCollision>();
            BuildLevel(boatRoot, systems, waterGo.GetComponent<WaterSurface>(), new[] { wood, woodDark, metal, glow });
            var balance = boatRoot.GetComponent<BoatBalance>();
            SetField(haptics, "balance", balance);
            SetField(balance, "splashMaterial", splashMat);
            var director = systems.GetComponent<LevelDirector>();
            BuildBowGauges(boatRoot.transform, motion, balance, director, metal, woodDark, glow);
            var headsetHud = systems.AddComponent<VoyageHeadsetHud>();
            SetField(headsetHud, "head", seatCamera);
            SetField(headsetHud, "voyage", director);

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

        // ------------------------------------------------------------------ уровень

        private const string WorldDir = "Assets/Models/World/";

        private static AudioClip LoadClip(string name)
        {
            var clip = AssetDatabase.LoadAssetAtPath<AudioClip>($"Assets/Audio/{name}.wav");
            return clip != null ? clip : AssetDatabase.LoadAssetAtPath<AudioClip>($"Assets/Audio/{name}.ogg");
        }

        /// <summary>Потрескивание огня как объёмный зацикленный источник на лампе или фонаре.</summary>
        private static void AddFireSound(GameObject lamp, float volume, float maxDistance)
        {
            var fire = lamp.AddComponent<AudioSource>();
            fire.clip = LoadClip("fire_crackle");
            fire.loop = true;
            fire.playOnAwake = true;
            fire.spatialBlend = 1f;
            fire.rolloffMode = AudioRolloffMode.Linear;
            fire.minDistance = 1f;
            fire.maxDistance = maxDistance;
            fire.volume = volume;
            lamp.AddComponent<AudioLevel>();
        }

        private static AudioClip _bellClip;
        private static AudioClip _bellClip2;

        private static void BuildLevel(GameObject boatRoot, GameObject systems, WaterSurface water, Material[] baseMaterials)
        {
            var mats = new System.Collections.Generic.List<Material>(baseMaterials)
            {
                CreateLit("Cloak_A", new Color(.15f, .19f, .22f), .18f),
                CreateLit("Cloak_B", new Color(.27f, .14f, .105f), .17f),
                CreateLit("Rock_Stone", new Color(.28f, .31f, .32f), .24f),
                CreateLit("Buoy_Red", new Color(0.72f, 0.10f, 0.08f), 0.4f),
                CreateLit("Buoy_White", new Color(0.84f, 0.84f, 0.82f), 0.4f),
                CreateLit("Island_Grass", new Color(.13f, .20f, .16f), .12f),
                CreateLit("Tree_Pine", new Color(.085f, .15f, .135f), .14f),
            };
            Material cloakB = mats.Find(m => m.name == "Cloak_B");
            Material[] all = mats.ToArray();

            _bellClip = LoadClip("bell_buoy_0");
            _bellClip2 = LoadClip("bell_buoy_1");
            Material beamMat = CreateGlowMaterial("Glow_Beam", new Color(1f, .72f, .30f) * .38f, 2.2f, .45f, 1.8f);
            Material ringMat = CreateGlowMaterial("Glow_Ring", new Color(1f, .70f, .30f) * 1.15f, 1.0f, .85f, 0f);

            var world = new GameObject("World");

            // Причалы: кончик, поворот, сторона швартовки, имя, остров
            DockStop dockA = BuildDock("Старт", new Vector3(-8f, 0f, 2f), 90f, +1f, "Island_A", world.transform, all, beamMat, ringMat);
            DockStop dockB = BuildDock("Мельница", new Vector3(22f, 0f, 110f), -90f, -1f, "Island_B", world.transform, all, beamMat, ringMat);
            DockStop dockC = BuildDock("Старая пристань", new Vector3(-20f, 0f, 230f), 90f, +1f, "Island_A", world.transform, all, beamMat, ringMat);
            AddRiverLandmarks(dockA, dockB, dockC, all);

            Material fireflyMat = LoadOrCreate("Firefly_Glow", "Ferry/Foam");
            fireflyMat.SetColor("_Color", new Color(1.55f, 1.25f, 0.55f));
            fireflyMat.SetFloat("_Softness", 1.4f);
            EditorUtility.SetDirty(fireflyMat);
            foreach (var dock in new[] { dockA, dockB, dockC })
            {
                var swarm = dock.gameObject.AddComponent<FireflySwarm>();
                SetField(swarm, "glowMaterial", fireflyMat);
            }
            SetObjectArray(water, "banks", new Object[]
            {
                dockA.GetComponentInChildren<Obstacle2D>(),
                dockB.GetComponentInChildren<Obstacle2D>(),
                dockC.GetComponentInChildren<Obstacle2D>(),
            });

            // Пассажиры: двое стоят на причале «Мельница» (аниматор: покой, ходьба, сидит),
            // места для них — на кормовом сиденье лодки
            var passengers = new Transform[2];
            var seatAnchors = new Transform[2];
            for (int i = 0; i < 2; i++)
            {
                var root = new GameObject(i == 0 ? "Passenger_A" : "Passenger_B");
                root.transform.SetParent(world.transform, false);
                root.transform.SetPositionAndRotation(dockB.PierSpot(i), dockB.transform.rotation);
                root.transform.SetParent(dockB.transform, true);

                GameObject model = PlaceCharacter("Passenger", root.transform, all, "Assets/Animation/Passenger.controller");
                model.transform.Find("Passenger_Hat")?.gameObject.SetActive(i == 1);
                if (i == 1)
                {
                    foreach (var r in model.GetComponentsInChildren<Renderer>(true))
                    {
                        var slots = r.sharedMaterials;
                        for (int k = 0; k < slots.Length; k++)
                        {
                            if (slots[k] != null && slots[k].name == "Cloak_A") slots[k] = cloakB;
                        }

                        r.sharedMaterials = slots;
                    }
                }

                passengers[i] = root.transform;

                var seat = new GameObject("PassengerSeat" + i);
                seat.transform.SetParent(boatRoot.transform, false);
                seat.transform.localPosition = new Vector3(i == 0 ? -0.26f : 0.26f, 0.17f, -1.35f);
                seatAnchors[i] = seat.transform;
            }

            // Фарватер: буи вдоль ломаной, пары через ~28 м, не ближе 15 м от мест швартовки
            Vector3[] route =
            {
                new Vector3(-2f, 0f, 0f), new Vector3(4f, 0f, 35f), new Vector3(10f, 0f, 70f), new Vector3(16f, 0f, 100f),
                new Vector3(14f, 0f, 125f), new Vector3(4f, 0f, 150f), new Vector3(-6f, 0f, 180f),
                new Vector3(-14f, 0f, 208f), new Vector3(-20f, 0f, 224f),
            };
            PlaceBuoys(route, new[] { dockB.BerthPosition, dockC.BerthPosition, dockA.BerthPosition }, world.transform, all);

            // Скалы: три «ворот» на пути и несколько для обстановки
            PlaceRock("Rock_C", new Vector3(9.5f, 0f, 52f), 40f, 0.9f, world.transform, all);
            PlaceRock("Rock_C", new Vector3(6f, 0f, 132f), 110f, 0.9f, world.transform, all);
            PlaceRock("Rock_C", new Vector3(-2f, 0f, 172f), 200f, 0.9f, world.transform, all);
            PlaceRock("Rock_A", new Vector3(16f, 0f, 38f), 15f, 1.9f, world.transform, all);
            PlaceRock("Rock_B", new Vector3(-9f, 0f, 58f), 70f, 1.4f, world.transform, all);
            PlaceRock("Rock_A", new Vector3(-6f, 0f, 90f), 140f, 1.9f, world.transform, all);
            PlaceRock("Rock_B", new Vector3(20f, 0f, 78f), 5f, 1.4f, world.transform, all);
            PlaceRock("Rock_A", new Vector3(24f, 0f, 150f), 60f, 1.9f, world.transform, all);
            PlaceRock("Rock_B", new Vector3(-14f, 0f, 160f), 95f, 1.4f, world.transform, all);
            PlaceRock("Rock_A", new Vector3(-26f, 0f, 190f), 250f, 1.9f, world.transform, all);
            PlaceRock("Rock_B", new Vector3(-9f, 0f, 204f), 33f, 1.4f, world.transform, all);
            AddDriftwood(new Vector3(13f, 0f, 139f), 23f, world.transform, all);
            AddDriftwood(new Vector3(-8f, 0f, 153f), -26f, world.transform, all);
            BuildWaterfall(world.transform, all);
            Transform fallsT = world.transform.Find("Moonlit falls");
            if (fallsT != null)
            {
                var fallsSwarm = fallsT.gameObject.AddComponent<FireflySwarm>();
                SetField(fallsSwarm, "glowMaterial", fireflyMat);
            }

            // Далёкие острова для глубины горизонта
            PlaceIsland("Island_B", new Vector3(70f, 0f, 40f), 20f, world.transform, all);
            PlaceIsland("Island_A", new Vector3(-62f, 0f, 96f), 70f, world.transform, all);
            PlaceIsland("Island_B", new Vector3(68f, 0f, 175f), 150f, world.transform, all);
            PlaceIsland("Island_A", new Vector3(-52f, 0f, 270f), 210f, world.transform, all);
            PlaceIsland("Island_B", new Vector3(30f, 0f, 300f), 90f, world.transform, all);
            PlaceIsland("Island_A", new Vector3(80f, 0f, -45f), 300f, world.transform, all);
            PlaceIsland("Island_B", new Vector3(-70f, 0f, -20f), 40f, world.transform, all);

            PlaceIsland("Island_A", new Vector3(-41f, 0f, 40f), 37f, world.transform, all);
            PlaceIsland("Island_B", new Vector3(-50f, 0f, 58f), 16f, world.transform, all);
            PlaceIsland("Island_A", new Vector3(48f, 0f, 57f), 72f, world.transform, all);
            PlaceIsland("Island_B", new Vector3(57f, 0f, 72f), 105f, world.transform, all);

            // Звук: петли воды, ветра и музыки, разовые звуки событий
            var audioGo = new GameObject("Audio");
            var audio = audioGo.AddComponent<BoatAudio>();
            SetField(audio, "boat", boatRoot.GetComponent<BoatController>());
            SetField(audio, "motion", boatRoot.GetComponent<BoatMotion>());
            SetField(audio, "waterAmbience", LoadClip("water_ambience"));
            SetField(audio, "windAmbience", LoadClip("wind_ambience"));
            SetField(audio, "music", LoadClip("music_night"));
            SetObjectArray(audio, "oarSplashes", new Object[] { LoadClip("oar_splash_0"), LoadClip("oar_splash_1"), LoadClip("oar_splash_2"), LoadClip("oar_splash_3") });
            SetObjectArray(audio, "oarCreaks", new Object[] { LoadClip("oar_creak_0"), LoadClip("oar_creak_1"), LoadClip("oar_creak_2") });
            SetObjectArray(audio, "hullCreaks", new Object[] { LoadClip("hull_creak_0"), LoadClip("hull_creak_1") });
            SetObjectArray(audio, "footsteps", new Object[] { LoadClip("footstep_0"), LoadClip("footstep_1"), LoadClip("footstep_2"), LoadClip("footstep_3"), LoadClip("footstep_4") });
            SetObjectArray(audio, "hitWoods", new Object[] { LoadClip("hit_wood_0"), LoadClip("hit_wood_1"), LoadClip("hit_wood_2") });
            SetField(audio, "dockThump", LoadClip("dock_thump"));
            SetField(audio, "spill", LoadClip("spill"));
            SetField(audio, "chime", LoadClip("chime_arrive"));

            // Баланс с грузом: пассажиры смещаются, игрок гасит крен наклоном корпуса
            var balance = boatRoot.AddComponent<BoatBalance>();
            SetField(balance, "motion", boatRoot.GetComponent<BoatMotion>());
            SetField(balance, "controller", boatRoot.GetComponent<BoatController>());
            SetField(balance, "head", boatRoot.transform.Find("XR Origin/Camera Offset/Main Camera"));
            SetField(balance, "ferrymanSeat", boatRoot.transform.Find("FerrymanSeat"));
            SetObjectArray(balance, "passengerSeats", seatAnchors);

            // Директор уровня
            var director = systems.AddComponent<LevelDirector>();
            SetField(director, "balance", balance);
            SetField(director, "boat", boatRoot.GetComponent<BoatController>());
            SetField(director, "collision", boatRoot.GetComponent<BoatCollision>());
            SetField(director, "pickupDock", dockB);
            SetField(director, "dropoffDock", dockC);
            SetObjectArray(director, "passengers", passengers);
            SetObjectArray(director, "seatAnchors", seatAnchors);
            var gangway = GameObject.CreatePrimitive(PrimitiveType.Cube);
            gangway.name = "Gangway";
            gangway.transform.SetParent(world.transform, false);
            Object.DestroyImmediate(gangway.GetComponent<Collider>());
            gangway.GetComponent<Renderer>().sharedMaterial = baseMaterials[0];
            gangway.SetActive(false);
            SetField(director, "gangway", gangway.transform);
            SetField(director, "lantern", boatRoot.transform.Find("LanternLight").gameObject);

            var boatMotion = boatRoot.GetComponent<BoatMotion>();
            for (int i = 0; i < passengers.Length; i++)
            {
                var life = passengers[i].gameObject.AddComponent<PassengerLife>();
                SetInt(life, "passengerIndex", i);
                SetField(life, "motion", boatMotion);
                SetField(life, "balance", balance);
                SetField(life, "director", director);
            }
        }

        private static void AddDriftwood(Vector3 position, float yaw, Transform parent, Material[] mats)
        {
            var driftwood = new GameObject("Driftwood");
            driftwood.transform.SetParent(parent, false);
            driftwood.transform.SetPositionAndRotation(position, Quaternion.Euler(0f, yaw, 0f));
            driftwood.AddComponent<FloatOnWaves>();
            PlaceModel("Driftwood", driftwood.transform, Vector3.zero, 0f, mats, local: true);
            for (int i = -1; i <= 1; i++)
            {
                var part = new GameObject("Driftwood obstacle");
                part.transform.SetParent(driftwood.transform, false);
                part.transform.localPosition = new Vector3(i * 1.05f, 0f, 0f);
                SetFloat(part.AddComponent<Obstacle2D>(), "radius", .53f);
            }
        }

        private static void BuildWaterfall(Transform parent, Material[] materials)
        {
            var falls = new GameObject("Moonlit falls");
            falls.transform.SetParent(parent, false);
            falls.transform.position = new Vector3(-12f, 0f, 258f);
            Material flowingWater = LoadOrCreate("Waterfall", "Ferry/Waterfall");
            Material poolFoam = LoadOrCreate("Waterfall_Foam", "Ferry/Foam");
            poolFoam.SetColor("_Color", new Color(.54f, .67f, .73f));
            poolFoam.SetFloat("_Softness", 1.7f);
            EditorUtility.SetDirty(poolFoam);
            for (int i = 0; i < 5; i++)
            {
                float x = (i - 2) * 3.6f;
                float height = 7.7f - Mathf.Abs(i - 2) * 1.03f;
                Vector3 pillar = falls.transform.position + new Vector3(x, 0f, 1.25f + .7f * Mathf.Abs(i - 2));
                GameObject cliff = PlaceModel(i % 2 == 0 ? "Rock_A" : "Rock_B", falls.transform, pillar, i * 29f, materials);
                cliff.transform.localScale = new Vector3(2.5f, 1f, 2.35f);
                Bounds bounds = RendererBounds(cliff);
                cliff.transform.localScale = new Vector3(2.5f, height / Mathf.Max(.1f, bounds.size.y), 2.35f);
                bounds = RendererBounds(cliff);
                cliff.transform.position += Vector3.up * (-.45f - bounds.min.y);

                if (i == 0 || i == 4) continue;
                float stream = height - 1.45f - (i == 2 ? .25f : .45f);
                Vector3 water = new Vector3(pillar.x + .13f, .47f * stream, bounds.min.z - .12f);
                WaterfallQuad("Falling water", falls.transform, water, new Vector3(i == 2 ? 3.2f : 2.3f, stream, 1f),
                    Quaternion.Euler(-6f, (i - 2) * 8f, 0f), flowingWater);
                for (int lobe = -1; lobe <= 1; lobe++)
                {
                    Vector3 baseFoam = new Vector3(water.x + .79f * lobe, .18f, water.z - .66f - .20f * Mathf.Abs(lobe));
                    var foam = WaterfallQuad("Foaming basin", falls.transform, baseFoam, new Vector3(2.4f, 1.7f, 1f),
                        Quaternion.Euler(90f, lobe * 13f, 0f), poolFoam);
                    SetFloat(foam.AddComponent<FloatOnWaves>(), "heightOffset", .125f + .02f * (lobe + 1));
                }
            }
            AddWaterfallMist(falls.transform, poolFoam);
            SetFloat(falls.AddComponent<Obstacle2D>(), "radius", 8f);
            var ambience = falls.AddComponent<AudioSource>();
            ambience.clip = LoadClip("water_ambience");
            ambience.loop = true;
            ambience.playOnAwake = true;
            ambience.spatialBlend = 1f;
            ambience.rolloffMode = AudioRolloffMode.Linear;
            ambience.minDistance = 8f;
            ambience.maxDistance = 52f;
            ambience.volume = .76f;
            falls.AddComponent<AudioLevel>();
        }

        private static void AddWaterfallMist(Transform parent, Material mistMaterial)
        {
            var go = new GameObject("WaterfallMist");
            go.transform.SetParent(parent, false);
            go.transform.localPosition = new Vector3(0f, 0.4f, -0.8f);
            var ps = go.AddComponent<ParticleSystem>();

            var main = ps.main;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.startLifetime = new ParticleSystem.MinMaxCurve(2.4f, 3.8f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(0.25f, 0.55f);
            main.startSize = new ParticleSystem.MinMaxCurve(1.4f, 2.4f);
            main.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
            main.startColor = new Color(0.68f, 0.80f, 0.90f, 0.22f);
            main.maxParticles = 45;
            main.playOnAwake = true;

            var emission = ps.emission;
            emission.rateOverTime = 12f;

            var shape = ps.shape;
            shape.shapeType = ParticleSystemShapeType.Box;
            shape.scale = new Vector3(9.5f, 0.6f, 2.2f);

            var velocity = ps.velocityOverLifetime;
            velocity.enabled = true;
            velocity.y = new ParticleSystem.MinMaxCurve(0.35f, 0.65f);

            var color = ps.colorOverLifetime;
            color.enabled = true;
            var gradient = new Gradient();
            gradient.SetKeys(
                new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.25f), new GradientAlphaKey(0f, 1f) });
            color.color = gradient;

            var renderer = go.GetComponent<ParticleSystemRenderer>();
            renderer.renderMode = ParticleSystemRenderMode.Billboard;
            renderer.sharedMaterial = mistMaterial;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
        }

        private static Bounds RendererBounds(GameObject model)
        {
            var renderers = model.GetComponentsInChildren<Renderer>();
            Bounds bounds = renderers[0].bounds;
            for (int i = 1; i < renderers.Length; i++)
                bounds.Encapsulate(renderers[i].bounds);
            return bounds;
        }

        private static GameObject WaterfallQuad(string name, Transform parent, Vector3 position, Vector3 size,
            Quaternion rotation, Material material)
        {
            var quad = GameObject.CreatePrimitive(PrimitiveType.Quad);
            quad.name = name;
            Object.DestroyImmediate(quad.GetComponent<Collider>());
            quad.transform.SetParent(parent, false);
            quad.transform.SetPositionAndRotation(position, rotation);
            quad.transform.localScale = size;
            var renderer = quad.GetComponent<Renderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            return quad;
        }

        private static DockStop BuildDock(string name, Vector3 tip, float yaw, float side, string island,
            Transform parent, Material[] mats, Material beamMat, Material ringMat)
        {
            var root = new GameObject("Dock_" + name);
            root.transform.SetParent(parent, false);
            root.transform.SetPositionAndRotation(tip, Quaternion.Euler(0f, yaw, 0f));

            GameObject pier = PlaceModel("Pier", root.transform, Vector3.zero, 0f, mats, local: true);
            GameObject land = PlaceModel(island, root.transform, new Vector3(0f, 0f, -12.5f), 0f, mats, local: true);
            land.transform.localRotation = Quaternion.Euler(0f, yaw * 3f, 0f);

            var lampGo = new GameObject("DockLight");
            lampGo.transform.SetParent(root.transform, false);
            lampGo.transform.localPosition = new Vector3(-0.95f, 2.7f, -0.4f);
            var lamp = lampGo.AddComponent<Light>();
            lamp.type = LightType.Point;
            lamp.color = new Color(1f, 0.70f, 0.38f);
            lamp.intensity = 3.4f;
            lamp.range = 15.5f;
            lamp.shadows = LightShadows.None;
            lampGo.AddComponent<FlickerLight>();
            AddFireSound(lampGo, 0.25f, 16f);

            GameObject beacon = CreateGlow("Beacon", root.transform, ProceduralGlow.Kind.Beam, .24f, 18f, beamMat);
            GameObject ring = CreateGlow("BerthRing", root.transform, ProceduralGlow.Kind.Ring, 1f, 1f, ringMat);

            var dock = root.AddComponent<DockStop>();
            SetString(dock, "stopName", name);
            SetVector3(dock, "berthLocal", new Vector3(2.2f * side, 0f, -2.2f));
            SetFloat(dock, "berthRadius", 3.0f);
            SetField(dock, "beacon", beacon);
            SetField(dock, "ring", ring);

            var obstacle = land.AddComponent<Obstacle2D>();
            SetFloat(obstacle, "radius", island == "Island_A" ? 7.6f : 5.6f);

            // Сам причал: цепочка кругов вдоль настила, чтобы нельзя было проплыть сквозь него
            for (int i = 0; i < 5; i++)
            {
                var part = new GameObject("PierCollider" + i);
                part.transform.SetParent(root.transform, false);
                part.transform.localPosition = new Vector3(0f, 0f, -0.8f - i * 1.6f);
                SetFloat(part.AddComponent<Obstacle2D>(), "radius", 1.15f);
            }

            return dock;
        }

        private static GameObject CreateGlow(string name, Transform parent, ProceduralGlow.Kind kind, float size, float height, Material mat)
        {
            var go = new GameObject(name, typeof(MeshFilter), typeof(MeshRenderer), typeof(ProceduralGlow));
            go.transform.SetParent(parent, false);
            var glow = go.GetComponent<ProceduralGlow>();
            var so = new SerializedObject(glow);
            so.FindProperty("kind").enumValueIndex = (int)kind;
            so.FindProperty("size").floatValue = size;
            so.FindProperty("height").floatValue = height;
            so.ApplyModifiedPropertiesWithoutUndo();
            var r = go.GetComponent<MeshRenderer>();
            r.sharedMaterial = mat;
            r.shadowCastingMode = ShadowCastingMode.Off;
            r.receiveShadows = false;
            return go;
        }

        private static Material CreateGlowMaterial(string name, Color color, float fade, float pulse, float edgeFade = 0f)
        {
            Material m = LoadOrCreate(name, "Ferry/Glow");
            m.shader = Shader.Find("Ferry/Glow");
            m.SetColor("_Color", color);
            m.SetFloat("_FadePower", fade);
            m.SetFloat("_PulseSpeed", pulse);
            m.SetFloat("_EdgeFade", edgeFade);
            EditorUtility.SetDirty(m);
            return m;
        }

        /// <summary>
        /// Персонаж с костями и аниматором. Модель из Blender смотрит в −Z, поэтому разворачиваем её на 180°:
        /// родитель (корень персонажа) смотрит вперёд по +Z.
        /// </summary>
        private static GameObject PlaceCharacter(string modelName, Transform parent, Material[] mats, string controllerPath)
        {
            string fbx = $"Assets/Models/Characters/{modelName}.fbx";
            var asset = AssetDatabase.LoadAssetAtPath<GameObject>(fbx);
            if (asset == null)
            {
                Debug.LogError("Не найден персонаж " + fbx);
                return new GameObject(modelName + "_missing");
            }

            var go = (GameObject)PrefabUtility.InstantiatePrefab(asset);
            go.name = modelName;
            go.transform.SetParent(parent, false);
            go.transform.localPosition = Vector3.zero;
            go.transform.localRotation = Quaternion.Euler(0f, 180f, 0f);
            AssignMaterials(go, mats);

            var animator = go.GetComponent<Animator>();
            if (animator == null)
            {
                animator = go.AddComponent<Animator>();
            }

            animator.runtimeAnimatorController = AssetDatabase.LoadAssetAtPath<RuntimeAnimatorController>(controllerPath);
            animator.avatar = System.Linq.Enumerable.FirstOrDefault(System.Linq.Enumerable.OfType<Avatar>(AssetDatabase.LoadAllAssetsAtPath(fbx)));
            animator.applyRootMotion = false;
            animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
            return go;
        }

        private static GameObject PlaceModel(string modelName, Transform parent, Vector3 position, float yaw, Material[] mats, bool local = false)
        {
            var asset = AssetDatabase.LoadAssetAtPath<GameObject>(WorldDir + modelName + ".fbx");
            if (asset == null)
            {
                Debug.LogError("Не найдена модель " + modelName);
                return new GameObject(modelName + "_missing");
            }

            var go = (GameObject)PrefabUtility.InstantiatePrefab(asset);
            go.name = modelName;
            go.transform.SetParent(parent, false);
            if (local)
            {
                go.transform.localPosition = position;
                go.transform.localRotation = Quaternion.Euler(0f, yaw, 0f);
            }
            else
            {
                go.transform.position = position;
                go.transform.rotation = Quaternion.Euler(0f, yaw, 0f);
            }

            AssignMaterials(go, mats);
            return go;
        }

        private static void PlaceRock(string model, Vector3 position, float yaw, float radius, Transform parent, Material[] mats)
        {
            GameObject rock = PlaceModel(model, parent, position, yaw, mats);
            var obstacle = rock.AddComponent<Obstacle2D>();
            SetFloat(obstacle, "radius", radius);
        }

        private static void PlaceIsland(string model, Vector3 position, float yaw, Transform parent, Material[] mats)
        {
            GameObject island = PlaceModel(model, parent, position, yaw, mats);
            var obstacle = island.AddComponent<Obstacle2D>();
            SetFloat(obstacle, "radius", model == "Island_A" ? 7.8f : 5.8f);
        }

        private static void PlaceBuoys(Vector3[] route, Vector3[] avoid, Transform parent, Material[] mats)
        {
            const float spacing = 28f;
            const float lateral = 6.5f;
            float nextAt = spacing * 0.5f;
            float walked = 0f;
            int index = 0;

            for (int i = 0; i < route.Length - 1; i++)
            {
                Vector3 a = route[i], b = route[i + 1];
                float len = Vector3.Distance(a, b);
                Vector3 dir = (b - a).normalized;
                Vector3 normal = new Vector3(dir.z, 0f, -dir.x);

                while (nextAt <= walked + len)
                {
                    Vector3 c = a + dir * (nextAt - walked);
                    nextAt += spacing;

                    bool near = false;
                    foreach (var p in avoid)
                    {
                        if (Vector3.Distance(c, p) < 15f) near = true;
                    }

                    if (near)
                    {
                        continue;
                    }

                    for (int s = -1; s <= 1; s += 2)
                    {
                        GameObject buoy = PlaceModel("Buoy", parent, c + normal * (s * lateral), 0f, mats);
                        buoy.AddComponent<FloatOnWaves>();
                        var buoyObstacle = buoy.AddComponent<Obstacle2D>();
                        SetFloat(buoyObstacle, "radius", 0.5f);

                        var bell = buoy.AddComponent<AudioSource>();
                        bell.clip = index % 2 == 0 ? _bellClip : _bellClip2;
                        bell.playOnAwake = false;
                        buoy.AddComponent<BuoyBell>();
                        Transform glowT = buoy.transform.Find("Buoy_Glow");
                        if (glowT != null)
                        {
                            var blink = glowT.gameObject.AddComponent<BlinkLight>();
                            SetFloat(blink, "phase", index * 0.37f + (s > 0 ? 0.9f : 0f));
                        }

                        index++;
                    }
                }

                walked += len;
            }
        }

        private static void SetString(Object target, string field, string value)
        {
            var so = new SerializedObject(target);
            so.FindProperty(field).stringValue = value;
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        private static void SetFloat(Object target, string field, float value)
        {
            var so = new SerializedObject(target);
            so.FindProperty(field).floatValue = value;
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        private static void SetInt(Object target, string field, int value)
        {
            var so = new SerializedObject(target);
            so.FindProperty(field).intValue = value;
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        private static void SetVector3(Object target, string field, Vector3 value)
        {
            var so = new SerializedObject(target);
            so.FindProperty(field).vector3Value = value;
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        private static void SetObjectArray(Object target, string field, Object[] values)
        {
            var so = new SerializedObject(target);
            SerializedProperty array = so.FindProperty(field);
            array.arraySize = values.Length;
            for (int i = 0; i < values.Length; i++)
            {
                array.GetArrayElementAtIndex(i).objectReferenceValue = values[i];
            }

            so.ApplyModifiedPropertiesWithoutUndo();
        }

        /// <summary>Шарнир весла на уровне уключины: ось древка проходит через центр уключины, рукоять — в ладони.</summary>
        private static Transform CreateOarPivot(Transform model, string pivotName, string lockName, string oarName)
        {
            Transform lockT = model.Find(lockName);
            Transform oar = model.Find(oarName);
            if (lockT == null || oar == null)
            {
                Debug.LogError($"Не найдены {lockName} или {oarName} в модели лодки");
                return null;
            }

            var pivot = new GameObject(pivotName).transform;
            pivot.SetParent(model, false);
            pivot.position = lockT.position + Vector3.up * 0.07f;
            oar.SetParent(pivot, true);
            if (oar.parent != pivot)
            {
                Debug.LogError($"Весло {oarName} не удалось вложить в шарнир {pivotName}");
            }
            else
            {
                oar.localPosition = new Vector3(Mathf.Sign(oar.localPosition.x) * 0.53f, 0f, 0f);
            }

            return pivot;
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
            // Переиспользуем ассет: CreateAsset на существующем пути ломает ссылки при повторной сборке сцены.
            Material sky = LoadOrCreate("Sky", "Ferry/NightSky");
            sky.shader = Shader.Find("Ferry/NightSky");
            var horizon = new Color(.115f, .18f, .22f);
            sky.SetColor("_ZenithColor", new Color(.018f, .034f, .065f));
            sky.SetColor("_HorizonColor", horizon);
            sky.SetColor("_GroundColor", new Color(.064f, .10f, .13f));
            sky.SetColor("_MoonColor", new Color(.87f, .94f, 1f));
            sky.SetFloat("_MoonSize", .037f);
            sky.SetFloat("_HaloStrength", .37f);
            sky.SetFloat("_StarDensity", .029f);
            sky.SetFloat("_StarBrightness", 1.18f);
            EditorUtility.SetDirty(sky);

            RenderSettings.skybox = sky;
            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = new Color(.31f, .39f, .47f);
            RenderSettings.ambientEquatorColor = new Color(.17f, .23f, .27f);
            RenderSettings.ambientGroundColor = new Color(.095f, .11f, .14f);
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.ExponentialSquared;
            RenderSettings.fogColor = horizon;
            RenderSettings.fogDensity = .0165f;

            var moon = new GameObject("Moonlight");
            // Свет идёт к игроку: луна стоит впереди над горизонтом, блик на воде ведёт к лодке.
            moon.transform.rotation = Quaternion.Euler(14f, 205f, 0f);
            var light = moon.AddComponent<Light>();
            light.type = LightType.Directional;
            light.color = new Color(.64f, .76f, .95f);
            light.intensity = 1.34f;
            light.shadows = LightShadows.Soft;
            RenderSettings.sun = light;
            moon.AddComponent<SkyMoon>();

            ConfigurePostProcessing();
        }

        private static T EnsureVolumeComponent<T>(VolumeProfile profile) where T : VolumeComponent
        {
            if (!profile.TryGet(out T component))
            {
                component = profile.Add<T>(true);
            }

            component.active = true;
            return component;
        }

        private static void ConfigurePostProcessing()
        {
            Directory.CreateDirectory("Assets/Settings");
            const string profilePath = "Assets/Settings/FerryVolumeProfile.asset";
            var profile = AssetDatabase.LoadAssetAtPath<VolumeProfile>(profilePath);
            if (profile == null)
            {
                profile = ScriptableObject.CreateInstance<VolumeProfile>();
                AssetDatabase.CreateAsset(profile, profilePath);
            }

            var tonemapping = EnsureVolumeComponent<Tonemapping>(profile);
            tonemapping.mode.Override(TonemappingMode.ACES);

            var bloom = EnsureVolumeComponent<Bloom>(profile);
            bloom.threshold.Override(0.92f);
            bloom.intensity.Override(0.42f);
            bloom.scatter.Override(0.65f);
            bloom.tint.Override(new Color(1f, 0.92f, 0.80f));
            bloom.highQualityFiltering.Override(false);
            bloom.maxIterations.Override(5);

            var colorAdjustments = EnsureVolumeComponent<ColorAdjustments>(profile);
            colorAdjustments.postExposure.Override(0.08f);
            colorAdjustments.contrast.Override(10f);
            colorAdjustments.saturation.Override(8f);

            var splitToning = EnsureVolumeComponent<SplitToning>(profile);
            splitToning.shadows.Override(new Color(0.42f, 0.52f, 0.62f));
            splitToning.highlights.Override(new Color(0.62f, 0.54f, 0.44f));
            splitToning.balance.Override(-10f);

            EditorUtility.SetDirty(profile);

            var volumeGo = new GameObject("PostProcessing");
            var volume = volumeGo.AddComponent<Volume>();
            volume.isGlobal = true;
            volume.priority = 1f;
            volume.sharedProfile = profile;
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
            var camData = camGo.AddComponent<UniversalAdditionalCameraData>();
            camData.renderPostProcessing = true;
            camData.antialiasing = AntialiasingMode.None;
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

        private static void BuildBowGauges(Transform boatRoot, BoatMotion motion, BoatBalance balance,
            LevelDirector director, Material metal, Material woodDark, Material glow)
        {
            var root = DetailGroup("BowGauges", boatRoot, new Vector3(0f, 0.44f, 1.08f));

            var thwart = Box("BowThwart", root, new Vector3(0f, -0.016f, 0f), new Vector3(1.12f, 0.032f, 0.14f), woodDark);
            thwart.GetComponent<Renderer>().shadowCastingMode = ShadowCastingMode.Off;

            var balanceGroup = DetailGroup("BalanceGauge", root, new Vector3(0f, 0.010f, -0.025f));
            Box("Rail", balanceGroup, Vector3.zero, new Vector3(0.40f, 0.016f, 0.028f), woodDark).GetComponent<Renderer>().shadowCastingMode = ShadowCastingMode.Off;
            Box("EndCapL", balanceGroup, new Vector3(-0.205f, 0.004f, 0f), new Vector3(0.014f, 0.024f, 0.034f), metal).GetComponent<Renderer>().shadowCastingMode = ShadowCastingMode.Off;
            Box("EndCapR", balanceGroup, new Vector3(0.205f, 0.004f, 0f), new Vector3(0.014f, 0.024f, 0.034f), metal).GetComponent<Renderer>().shadowCastingMode = ShadowCastingMode.Off;
            Box("CenterMark", balanceGroup, new Vector3(0f, 0.010f, 0f), new Vector3(0.010f, 0.010f, 0.034f), glow).GetComponent<Renderer>().shadowCastingMode = ShadowCastingMode.Off;

            Material beadMat = LoadOrCreate("Gauge_Bead", "Universal Render Pipeline/Unlit");
            beadMat.shader = Shader.Find("Universal Render Pipeline/Unlit");
            beadMat.SetColor("_BaseColor", new Color(0.35f, 0.88f, 0.52f));
            EditorUtility.SetDirty(beadMat);

            var beadGo = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            beadGo.name = "BalanceBead";
            Object.DestroyImmediate(beadGo.GetComponent<Collider>());
            beadGo.transform.SetParent(balanceGroup, false);
            beadGo.transform.localPosition = new Vector3(0f, 0.020f, 0f);
            beadGo.transform.localScale = Vector3.one * 0.036f;
            var beadRenderer = beadGo.GetComponent<Renderer>();
            beadRenderer.sharedMaterial = beadMat;
            beadRenderer.shadowCastingMode = ShadowCastingMode.Off;
            beadRenderer.receiveShadows = false;

            var compassGroup = DetailGroup("CompassGauge", root, new Vector3(0f, 0.012f, 0.032f));
            var bezel = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            bezel.name = "CompassBase";
            Object.DestroyImmediate(bezel.GetComponent<Collider>());
            bezel.transform.SetParent(compassGroup, false);
            bezel.transform.localPosition = new Vector3(0f, -0.004f, 0f);
            bezel.transform.localScale = new Vector3(0.095f, 0.008f, 0.095f);
            var bezelRenderer = bezel.GetComponent<Renderer>();
            bezelRenderer.sharedMaterial = metal;
            bezelRenderer.shadowCastingMode = ShadowCastingMode.Off;

            var pivot = DetailGroup("CompassPivot", compassGroup, new Vector3(0f, 0.008f, 0f));
            Box("NeedleShaft", pivot, new Vector3(0f, 0f, 0.008f), new Vector3(0.010f, 0.007f, 0.056f), glow).GetComponent<Renderer>().shadowCastingMode = ShadowCastingMode.Off;
            Box("NeedleHead", pivot, new Vector3(0f, 0f, 0.038f), new Vector3(0.022f, 0.008f, 0.018f), glow).GetComponent<Renderer>().shadowCastingMode = ShadowCastingMode.Off;

            var gauges = root.gameObject.AddComponent<BoatGauges>();
            SetField(gauges, "motion", motion);
            SetField(gauges, "balance", balance);
            SetField(gauges, "director", director);
            SetField(gauges, "balanceGroup", balanceGroup.gameObject);
            SetField(gauges, "bead", beadGo.transform);
            SetField(gauges, "beadRenderer", beadRenderer);
            SetField(gauges, "compassGroup", compassGroup.gameObject);
            SetField(gauges, "compassPivot", pivot);
        }

        private static void SetField(Object target, string field, Object value)
        {
            var so = new SerializedObject(target);
            so.FindProperty(field).objectReferenceValue = value;
            so.ApplyModifiedPropertiesWithoutUndo();
        }
    }
}
