using System;
using System.Collections.Generic;
using Ferry.Audio;
using Ferry.Game;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace Ferry.EditorTools
{
    public static class LevelExpansionSetup
    {
        private const string ExpPrefix = "LevelExp_";

        [MenuItem("Ferry/Expand River Level")]
        public static void Run()
        {
            FixLegacyFbxImporters();
            ReplacePrefabPrimitives();
            ExpandScene();

            EditorSceneManager.MarkAllScenesDirty();
            EditorSceneManager.SaveOpenScenes();
            LivingWorldSetup.Run();
            AuditExpandedLevel();
            Debug.Log("[LevelExpansionSetup] OK");
        }

        private static void FixLegacyFbxImporters()
        {
            var matMap = new Dictionary<string, Material>();
            string[] matNames =
            {
                "Boat_Metal", "Boat_Wood", "Boat_WoodDark", "Cliff_Rock",
                "Cloak_A", "Gauge_Lamp", "Glove_Leather", "Island_Grass",
                "Lantern_Glow", "Motor_Iron", "Reed_Foliage", "Rock_Stone",
                "Shore_Foundation", "Shore_PaintedWood", "Shore_Slate",
                "Shore_WeatheredWood", "Skin", "Tree_Pine"
            };
            foreach (string m in matNames)
            {
                var mat = AssetDatabase.LoadAssetAtPath<Material>($"Assets/Materials/{m}.mat");
                if (mat != null) matMap[m] = mat;
            }

            string[] legacyFbx =
            {
                "Assets/Models/Characters/FerrymanHands.fbx",
                "Assets/Models/Ferry/MotorGauge.fbx",
                "Assets/Models/Ferry/TrollingMotor.fbx",
                "Assets/Models/World/ShoreRidge.fbx",
                "Assets/Models/World/ReedsCluster.fbx",
                "Assets/Models/World/DeadTree.fbx",
                "Assets/Models/World/SunkenRowboat.fbx",
                "Assets/Models/World/ShoreLanternPost.fbx",
                "Assets/Models/World/DockProps.fbx",
                "Assets/Models/World/OldBridge.fbx"
            };

            foreach (string path in legacyFbx)
            {
                var imp = AssetImporter.GetAtPath(path) as ModelImporter;
                if (imp == null) continue;
                imp.materialImportMode = ModelImporterMaterialImportMode.ImportViaMaterialDescription;
                imp.materialLocation = ModelImporterMaterialLocation.InPrefab;
                foreach (var kv in matMap)
                {
                    if (path.EndsWith("ShoreRidge.fbx") && kv.Key == "Rock_Stone" && matMap.TryGetValue("Cliff_Rock", out var cliffMat))
                    {
                        imp.AddRemap(new AssetImporter.SourceAssetIdentifier(typeof(Material), "Rock_Stone"), cliffMat);
                        continue;
                    }
                    imp.AddRemap(new AssetImporter.SourceAssetIdentifier(typeof(Material), kv.Key), kv.Value);
                }
                imp.SaveAndReimport();
            }
        }

        private static void ReplacePrefabPrimitives()
        {
            UpdateCampfirePrefab();
            UpdateGangwayPrefab();
            UpdateFerryPrefab();
            AssetDatabase.SaveAssets();
        }

        private static void UpdateCampfirePrefab()
        {
            const string path = "Assets/Prefabs/Campfire.prefab";
            var meshFbx = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Models/World/CampfireMesh.fbx");
            if (meshFbx == null) return;

            var root = PrefabUtility.LoadPrefabContents(path);
            try
            {
                var toDelete = new List<GameObject>();
                foreach (Transform c in root.transform)
                {
                    if (c.name.StartsWith("Stone") || c.name.StartsWith("Log") || c.name == "Embers" || c.name == "CampfireMesh")
                    {
                        toDelete.Add(c.gameObject);
                    }
                }
                for (int i = 0; i < toDelete.Count; i++) UnityEngine.Object.DestroyImmediate(toDelete[i]);

                var inst = (GameObject)PrefabUtility.InstantiatePrefab(meshFbx, root.transform);
                inst.name = "CampfireMesh";
                inst.transform.localPosition = Vector3.zero;
                inst.transform.localRotation = Quaternion.identity;
                inst.transform.localScale = Vector3.one;

                PrefabUtility.SaveAsPrefabAsset(root, path);
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(root);
            }
        }

        private static void UpdateGangwayPrefab()
        {
            const string path = "Assets/Prefabs/Gangway.prefab";
            var mesh = LoadFirstMesh("Assets/Models/World/GangwayPlanks.fbx");
            var wood = AssetDatabase.LoadAssetAtPath<Material>("Assets/Materials/Shore_WeatheredWood.mat");
            var iron = AssetDatabase.LoadAssetAtPath<Material>("Assets/Materials/Motor_Iron.mat");
            if (mesh == null) return;

            var root = PrefabUtility.LoadPrefabContents(path);
            try
            {
                var mf = root.GetComponent<MeshFilter>();
                var mr = root.GetComponent<MeshRenderer>();
                if (mf != null) mf.sharedMesh = mesh;
                if (mr != null && wood != null && iron != null)
                {
                    mr.sharedMaterials = new[] { wood, iron };
                }
                PrefabUtility.SaveAsPrefabAsset(root, path);
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(root);
            }
        }

        private static void UpdateFerryPrefab()
        {
            const string path = "Assets/Prefabs/Ferry.prefab";
            var gripMesh = LoadFirstMesh("Assets/Models/Ferry/OarGripWrap.fbx");
            var compassMesh = LoadFirstMesh("Assets/Models/Ferry/CompassHousing.fbx");
            var thwartMesh = LoadFirstMesh("Assets/Models/Ferry/BowThwartPlank.fbx");
            var needleFbx = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Models/Ferry/CompassNeedle.fbx");
            var lanternFrameFbx = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Models/Ferry/LanternFrame.fbx");

            var leather = AssetDatabase.LoadAssetAtPath<Material>("Assets/Materials/Glove_Leather.mat");
            var brass = AssetDatabase.LoadAssetAtPath<Material>("Assets/Materials/Boat_Metal.mat");
            var iron = AssetDatabase.LoadAssetAtPath<Material>("Assets/Materials/Motor_Iron.mat");
            var wood = AssetDatabase.LoadAssetAtPath<Material>("Assets/Materials/Boat_Wood.mat");
            var woodDark = AssetDatabase.LoadAssetAtPath<Material>("Assets/Materials/Boat_WoodDark.mat");

            var root = PrefabUtility.LoadPrefabContents(path);
            try
            {
                var all = root.GetComponentsInChildren<Transform>(true);
                for (int i = 0; i < all.Length; i++)
                {
                    Transform t = all[i];
                    if (t == null) continue;
                    if (t.name == "OarGripWrap" && gripMesh != null)
                    {
                        var mf = t.GetComponent<MeshFilter>();
                        var mr = t.GetComponent<MeshRenderer>();
                        if (mf != null) mf.sharedMesh = gripMesh;
                        if (mr != null && leather != null) mr.sharedMaterials = new[] { leather };
                    }
                    else if (t.name == "CompassBase" && compassMesh != null)
                    {
                        var mf = t.GetComponent<MeshFilter>();
                        var mr = t.GetComponent<MeshRenderer>();
                        if (mf != null) mf.sharedMesh = compassMesh;
                        if (mr != null && brass != null && iron != null) mr.sharedMaterials = new[] { brass, iron };
                    }
                    else if (t.name == "BowThwart" && thwartMesh != null)
                    {
                        var mf = t.GetComponent<MeshFilter>();
                        var mr = t.GetComponent<MeshRenderer>();
                        if (mf != null) mf.sharedMesh = thwartMesh;
                        if (mr != null && wood != null && woodDark != null) mr.sharedMaterials = new[] { wood, woodDark };
                    }
                }

                Transform compassPivot = FindChildByName(root.transform, "CompassPivot");
                if (compassPivot != null && needleFbx != null)
                {
                    RemoveChildrenNamed(compassPivot, "NeedleShaft", "NeedleHead", "CompassNeedle");
                    var needle = (GameObject)PrefabUtility.InstantiatePrefab(needleFbx, compassPivot);
                    needle.name = "CompassNeedle";
                    needle.transform.localPosition = Vector3.zero;
                    needle.transform.localRotation = Quaternion.identity;
                    needle.transform.localScale = Vector3.one;
                }

                Transform lanternIron = FindChildByName(root.transform, "Lantern ironwork");
                if (lanternIron != null && lanternFrameFbx != null)
                {
                    RemoveChildrenNamed(lanternIron, "Corner upright", "Glazing band", "LanternFrame");
                    var frame = (GameObject)PrefabUtility.InstantiatePrefab(lanternFrameFbx, lanternIron);
                    frame.name = "LanternFrame";
                    frame.transform.localPosition = Vector3.zero;
                    frame.transform.localRotation = Quaternion.identity;
                    frame.transform.localScale = Vector3.one;
                }

                PrefabUtility.SaveAsPrefabAsset(root, path);
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(root);
            }
        }

        private static void ExpandScene()
        {
            var worldGo = GameObject.Find("World") ?? new GameObject("World");
            var world = worldGo.transform;
            var envGo = GameObject.Find("World/EnvUpgrade") ?? new GameObject("EnvUpgrade");
            envGo.transform.SetParent(world, false);
            var env = envGo.transform;

            var director = UnityEngine.Object.FindAnyObjectByType<LevelDirector>();
            var boatMotion = UnityEngine.Object.FindAnyObjectByType<Ferry.Boat.BoatMotion>();
            var boatBalance = UnityEngine.Object.FindAnyObjectByType<Ferry.Boat.BoatBalance>();
            if (director == null)
            {
                Debug.LogError("[LevelExpansionSetup] LevelDirector not found.");
                return;
            }

            // 1. Очистка предыдущих сгенерированных объектов расширения и устаревших хвостов за z=135.
            CleanupPreviousExpansion(world, env);

            // 2. Переносим конечную пристань и водопад в финишную бухту z = 505..542.
            var dropoffGo = GameObject.Find("Dock_Старая пристань");
            DockStop dropoffDock = dropoffGo != null ? dropoffGo.GetComponent<DockStop>() : null;
            if (dropoffGo != null)
            {
                dropoffGo.transform.SetPositionAndRotation(new Vector3(-20f, 0f, 505f), Quaternion.Euler(0f, 90f, 0f));
            }
            var fallsGo = GameObject.Find("Moonlit falls");
            if (fallsGo != null)
            {
                fallsGo.transform.SetPositionAndRotation(new Vector3(-12f, 0f, 542f), Quaternion.identity);
            }

            RelocateNamed(env, "DockProps_2", new Vector3(-24.20f, 0.57f, 505.38f), Quaternion.Euler(0f, 30f, 0f));
            RelocateNamed(env, "Reeds_12", new Vector3(-23.5f, 0f, 487f), Quaternion.Euler(0f, 276f, 0f));
            RelocateNamed(env, "Reeds_13", new Vector3(-21.5f, 0f, 495.5f), Quaternion.Euler(0f, 329f, 0f));
            RelocateNamed(env, "Reeds_14", new Vector3(-4.5f, 0f, 516f), Quaternion.Euler(0f, 22f, 0f));
            RelocateNamed(env, "Reeds_15", new Vector3(-22.5f, 0f, 518f), Quaternion.Euler(0f, 75f, 0f));
            RelocateNamed(env, "Reeds_16", new Vector3(2.5f, 0f, 524f), Quaternion.Euler(0f, 128f, 0f));
            RelocateNamed(env, "LanternPost_5", new Vector3(-17.5f, 0f, 466f), Quaternion.Euler(0f, 345f, 0f));
            RelocateNamed(env, "LanternPost_6", new Vector3(-22.8f, 0f, 493f), Quaternion.Euler(0f, 12f, 0f));
            RelocateNamed(env, "DeadTree_1", new Vector3(44f, 0.4f, 165f), Quaternion.Euler(0f, 250f, 0f));
            RelocateNamed(env, "DeadTree_2", new Vector3(-39f, 0.3f, 200f), Quaternion.Euler(0f, 15f, 0f));
            RelocateNamed(env, "DeadTree_3", new Vector3(36f, 0.3f, 258f), Quaternion.Euler(0f, 295f, 0f));
            RelocateNamed(env, "DeadTree_4", new Vector3(-36f, 0.4f, 484f), Quaternion.Euler(0f, 130f, 0f));
            RelocateNamed(env, "DeadTree_5", new Vector3(28f, 0.4f, 504f), Quaternion.Euler(0f, 325f, 0f));
            RelocateNamed(env, "SunkenRowboat_Rapids", new Vector3(32f, -0.18f, 226f), Quaternion.Euler(0f, 318f, 0f));
            RelocateNamed(env, "SunkenRowboat_Cove", new Vector3(-9.5f, -0.15f, 228f), Quaternion.Euler(0f, 65f, 0f));
            RelocateNamed(env, "ReedFireflies_2", new Vector3(-24f, 0.90f, 224f), Quaternion.identity);

            // 3. Перестраиваем берега долины по всей длине z = -30..585 и горизонт z = 582.
            RebuildBanksAndHorizons(env);

            // 4. Добавляем береговые камни на старые острова причалов, чтобы скрыть плоские края земли.
            AddIslandRimDetails(env, new Vector3(-20.5f, 0f, 2f), 9.2f, "Start");
            AddIslandRimDetails(env, new Vector3(34.5f, 0f, 110f), 9.2f, "Pickup");
            AddIslandRimDetails(env, new Vector3(-32.5f, 0f, 505f), 9.2f, "Dropoff");

            // 5. Зона 3: Затопленная деревня (z = 155..305) с развилкой вокруг центрального острова.
            BuildFloodedVillageZone(env);

            // 6. Зона 4: Промежуточный причал "Маяк на скале" (z = 342) + LighthouseTower + Passenger_C.
            DockStop midDock;
            Transform midPassenger;
            BuildLighthouseDockZone(world, env, director, boatMotion, boatBalance, out midDock, out midPassenger);

            // 7. Зона 5: Ущелье порогов (z = 375..490) - буи, валуны и дрейфующие брёвна.
            BuildRapidsGorgeZone(env);

            // 8. Связываем LevelDirector и Dock_Старая пристань.
            var dirSo = new SerializedObject(director);
            dirSo.FindProperty("midDock").objectReferenceValue = midDock;
            dirSo.FindProperty("midPassenger").objectReferenceValue = midPassenger;
            dirSo.FindProperty("dropoffDock").objectReferenceValue = dropoffDock;
            dirSo.ApplyModifiedPropertiesWithoutUndo();

            // На причал "Старая пристань" добавляем выносную стойку для сетей в новой координате, старая перестроится через LivingWorldSetup.
            var boathouse = dropoffGo != null ? dropoffGo.transform.Find("Boathouse") : null;
            if (boathouse != null)
            {
                EditorUtility.SetDirty(boathouse);
            }
        }

        private static void CleanupPreviousExpansion(Transform world, Transform env)
        {
            var rm = new List<GameObject>();
            foreach (Transform t in world)
            {
                if (t == null) continue;
                if (t.name.StartsWith(ExpPrefix) || t.name == "Dock_Маяк на скале")
                {
                    rm.Add(t.gameObject);
                    continue;
                }
                if (t.position.z > 134f && (t.name == "Buoy" || t.name.StartsWith("Rock_") || t.name == "Driftwood"))
                {
                    rm.Add(t.gameObject);
                }
            }
            foreach (Transform t in env)
            {
                if (t == null) continue;
                if (t.name.StartsWith(ExpPrefix) || t.name.StartsWith("LeftBank_") || t.name.StartsWith("RightBank_") || t.name.StartsWith("HorizonRidge_"))
                {
                    rm.Add(t.gameObject);
                }
            }
            for (int i = 0; i < rm.Count; i++) UnityEngine.Object.DestroyImmediate(rm[i]);
        }

        private static void RebuildBanksAndHorizons(Transform env)
        {
            var ridgeFbx = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Models/World/ShoreRidge.fbx");
            if (ridgeFbx == null) return;

            var left = new (float x, float z, float rotY, float scaleY)[]
            {
                (-50.0f, -30f, 0f, 0.95f),
                (-48.6f,  12f, 7f, 0.95f),
                (-33.7f,  54f, 7f, 0.95f),
                (-28.8f,  96f, 7f, 0.95f),
                (-38.0f, 142f, 346f, 1.15f),
                (-48.5f, 190f, 352f, 1.10f),
                (-54.0f, 238f, 0f, 1.05f),
                (-47.5f, 286f, 12f, 1.10f),
                (-39.0f, 336f, 4f, 1.05f),
                (-35.5f, 384f, 354f, 1.25f),
                (-32.5f, 430f, 356f, 1.32f),
                (-37.5f, 476f, 12f, 1.20f),
                (-49.0f, 522f, 6f, 1.12f),
                (-44.0f, 566f, 356f, 1.22f)
            };

            var right = new (float x, float z, float rotY, float scaleY)[]
            {
                (40.0f, -30f, 180f, 0.95f),
                (41.4f,  12f, 187f, 0.95f),
                (46.3f,  54f, 187f, 0.95f),
                (67.2f,  96f, 187f, 0.95f),
                (48.5f, 142f, 194f, 1.15f),
                (53.0f, 190f, 188f, 1.10f),
                (54.5f, 238f, 180f, 1.05f),
                (47.5f, 286f, 168f, 1.10f),
                (36.0f, 336f, 178f, 1.08f),
                (32.5f, 384f, 186f, 1.25f),
                (29.5f, 430f, 184f, 1.32f),
                (34.5f, 476f, 168f, 1.20f),
                (42.5f, 522f, 174f, 1.15f),
                (38.5f, 566f, 184f, 1.22f)
            };

            for (int i = 0; i < left.Length; i++)
            {
                SpawnBankRidge(ridgeFbx, $"LeftBank_{i}", env, new Vector3(left[i].x, 0f, left[i].z), left[i].rotY, left[i].scaleY);
            }
            for (int i = 0; i < right.Length; i++)
            {
                SpawnBankRidge(ridgeFbx, $"RightBank_{i}", env, new Vector3(right[i].x, 0f, right[i].z), right[i].rotY, right[i].scaleY);
            }

            var horizons = new (float x, float y, float z, float rotY)[]
            {
                (-38f, -0.3f, 578f, 276f),
                ( -2f, -0.3f, 576f, 268f),
                ( 32f, -0.3f, 570f, 258f),
                (-35f, -0.3f, -55f,  82f),
                ( 35f, -0.3f, -55f,  98f)
            };
            for (int i = 0; i < horizons.Length; i++)
            {
                SpawnBankRidge(ridgeFbx, $"HorizonRidge_{i}", env, new Vector3(horizons[i].x, horizons[i].y, horizons[i].z), horizons[i].rotY, 1.15f);
            }
        }

        private static void SpawnBankRidge(GameObject ridgeFbx, string name, Transform parent, Vector3 pos, float rotY, float scaleY)
        {
            var go = (GameObject)PrefabUtility.InstantiatePrefab(ridgeFbx, parent);
            go.name = name;
            go.transform.SetPositionAndRotation(pos, Quaternion.Euler(0f, rotY, 0f));
            go.transform.localScale = new Vector3(1.10f, scaleY, 1.08f);
            var obs = go.GetComponent<Obstacle2D>() ?? go.AddComponent<Obstacle2D>();
            obs.ConfigureBox(new Vector2(-9.3f, 0f), new Vector2(14.0f, 26.8f));
        }

        private static void BuildFloodedVillageZone(Transform env)
        {
            // Центральный затопленный остров развилки (0, 0, 228).
            var islandAPrefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Models/World/Island_A.fbx");
            if (islandAPrefab != null)
            {
                var island = (GameObject)PrefabUtility.InstantiatePrefab(islandAPrefab, env);
                island.name = ExpPrefix + "VillageCenterIsland";
                island.transform.SetPositionAndRotation(new Vector3(0f, -0.08f, 228f), Quaternion.Euler(0f, 22f, 0f));
                island.transform.localScale = new Vector3(1.05f, 1.0f, 1.25f);
                var obs = island.AddComponent<Obstacle2D>();
                obs.SetRadius(10.5f);
            }
            AddIslandRimDetails(env, new Vector3(0f, 0f, 228f), 10.6f, "VillageCenter");

            // Покосившиеся избы в затопленной деревне.
            var hutFbx = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Models/World/SunkenHut.fbx");
            if (hutFbx != null)
            {
                SpawnHut(hutFbx, ExpPrefix + "SunkenHut_CenterA", env, new Vector3(-5.2f, -0.15f, 217f), new Vector3(3f, 38f, -6f), 2.2f);
                SpawnHut(hutFbx, ExpPrefix + "SunkenHut_CenterB", env, new Vector3(5.8f, -0.20f, 239f), new Vector3(-4f, 145f, 5f), 2.2f);
                SpawnHut(hutFbx, ExpPrefix + "SunkenHut_MarshLeftA", env, new Vector3(-37.5f, -0.18f, 204f), new Vector3(4f, 68f, -5f), 2.3f);
                SpawnHut(hutFbx, ExpPrefix + "SunkenHut_MarshLeftB", env, new Vector3(-36.5f, -0.22f, 258f), new Vector3(-3f, 112f, 7f), 2.3f);
                SpawnHut(hutFbx, ExpPrefix + "SunkenHut_MarshRight", env, new Vector3(38.0f, -0.22f, 248f), new Vector3(2f, -125f, -6f), 2.3f);
            }

            // Два медленно плывущих бревна в левой туманной протоке (широкий проход остаётся свободным).
            var logFbx = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Models/World/DriftLog.fbx");
            if (logFbx != null)
            {
                SpawnDriftLog(logFbx, ExpPrefix + "DriftLog_VillageA", env, new Vector3(-23.5f, 0f, 185f), 16f, 0.50f, 44f);
                SpawnDriftLog(logFbx, ExpPrefix + "DriftLog_VillageB", env, new Vector3(-19.5f, 0f, 244f), -12f, 0.45f, 40f);
            }

            // Правая быстрая протока: буи, валуны по внешнему берегу, фонарные столбы.
            var buoyPrefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/Buoy.prefab");
            var lanternFbx = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Models/World/ShoreLanternPost.fbx");
            if (buoyPrefab != null)
            {
                SpawnBuoyPair(buoyPrefab, env, "SplitEntry", -7f, 154f, 13.5f, 14f);
                SpawnBuoyPair(buoyPrefab, env, "RightChA", 20f, 188f, 14.0f, 6f);
                SpawnBuoyPair(buoyPrefab, env, "RightChB", 21f, 236f, 14.0f, -5f);
                SpawnBuoyPair(buoyPrefab, env, "LeftChA", -23f, 208f, 15.0f, 4f);
                SpawnBuoyPair(buoyPrefab, env, "SplitExit", -4f, 296f, 13.5f, -10f);
            }

            if (lanternFbx != null)
            {
                SpawnWorldModel(lanternFbx, ExpPrefix + "LanternPost_SplitEntry", env, new Vector3(13f, 0f, 156f), 192f, 1.0f);
                SpawnWorldModel(lanternFbx, ExpPrefix + "LanternPost_LeftMarsh", env, new Vector3(-31f, 0f, 232f), 25f, 1.0f);
                SpawnWorldModel(lanternFbx, ExpPrefix + "LanternPost_RightBank", env, new Vector3(36f, 0f, 212f), 178f, 1.0f);
                SpawnWorldModel(lanternFbx, ExpPrefix + "LanternPost_VillageOut", env, new Vector3(-15f, 0f, 302f), 340f, 1.0f);
            }

            SpawnRock("Rock_A", ExpPrefix + "Rock_SplitRightA", env, new Vector3(37.5f, 0f, 180f), 45f, 1.3f, 2.2f);
            SpawnRock("Rock_B", ExpPrefix + "Rock_SplitRightB", env, new Vector3(39.0f, 0f, 214f), 120f, 1.4f, 2.3f);
            SpawnRock("Rock_C", ExpPrefix + "Rock_SplitRightC", env, new Vector3(36.5f, 0f, 272f), 210f, 1.25f, 2.1f);
            SpawnRock("Rock_B", ExpPrefix + "Rock_SplitLeftA", env, new Vector3(-36.0f, 0f, 178f), 75f, 1.25f, 2.1f);
            SpawnRock("Rock_A", ExpPrefix + "Rock_SplitLeftB", env, new Vector3(-34.5f, 0f, 282f), 160f, 1.2f, 2.0f);
        }

        private static void BuildLighthouseDockZone(
            Transform world,
            Transform env,
            LevelDirector director,
            Ferry.Boat.BoatMotion motion,
            Ferry.Boat.BoatBalance balance,
            out DockStop midDock,
            out Transform midPassenger)
        {
            var dockPrefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/Dock.prefab");
            var dockGo = (GameObject)PrefabUtility.InstantiatePrefab(dockPrefab, world);
            dockGo.name = "Dock_Маяк на скале";
            dockGo.transform.SetPositionAndRotation(new Vector3(-22f, 0f, 342f), Quaternion.Euler(0f, 90f, 0f));

            midDock = dockGo.GetComponent<DockStop>();
            var dSo = new SerializedObject(midDock);
            dSo.FindProperty("stopName").stringValue = "Маяк на скале";
            dSo.FindProperty("berthLocal").vector3Value = new Vector3(0f, 0f, 2.85f);
            dSo.FindProperty("berthRadius").floatValue = 3.2f;
            dSo.ApplyModifiedPropertiesWithoutUndo();

            // Остров уже входит в Dock.prefab (Island_A), убираем лишнюю сторожку, чтобы маяк стал главным ориентиром.
            Transform oldShelter = dockGo.transform.Find("Shelter");
            if (oldShelter != null) UnityEngine.Object.DestroyImmediate(oldShelter.gameObject);
            AddIslandRimDetails(env, new Vector3(-34.5f, 0f, 342f), 9.2f, "MidDock");

            // Башня речного маяка с вращающимся лучом.
            var lighthouseFbx = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Models/World/LighthouseTower.fbx");
            if (lighthouseFbx != null)
            {
                var lh = (GameObject)PrefabUtility.InstantiatePrefab(lighthouseFbx, dockGo.transform);
                lh.name = "LighthouseTower";
                lh.transform.position = new Vector3(-35.2f, 0.75f, 344.8f);
                lh.transform.rotation = Quaternion.Euler(0f, 20f, 0f);

                var pointGo = new GameObject("BeaconPointLight");
                pointGo.transform.SetParent(lh.transform, false);
                pointGo.transform.localPosition = new Vector3(0f, 9.25f, 0f);
                var pt = pointGo.AddComponent<Light>();
                pt.type = LightType.Point;
                pt.color = new Color(1.0f, 0.78f, 0.42f);
                pt.intensity = 24f;
                pt.range = 42f;
                pt.shadows = LightShadows.None;

                var beamPivot = new GameObject("BeaconBeamPivot");
                beamPivot.transform.SetParent(lh.transform, false);
                beamPivot.transform.localPosition = new Vector3(0f, 9.25f, 0f);
                var spotGo = new GameObject("BeaconSpot");
                spotGo.transform.SetParent(beamPivot.transform, false);
                spotGo.transform.localPosition = new Vector3(0f, 0f, 1.0f);
                spotGo.transform.localRotation = Quaternion.Euler(11f, 0f, 0f);
                var sp = spotGo.AddComponent<Light>();
                sp.type = LightType.Spot;
                sp.color = new Color(1.0f, 0.85f, 0.56f);
                sp.intensity = 120f;
                sp.range = 115f;
                sp.spotAngle = 32f;
                sp.shadows = LightShadows.None;

                var beaconComp = lh.AddComponent<LighthouseBeacon>();
                var bSo = new SerializedObject(beaconComp);
                bSo.FindProperty("beamPivot").objectReferenceValue = beamPivot.transform;
                bSo.FindProperty("spinSpeed").floatValue = 18f;
                var mr = lh.GetComponentInChildren<MeshRenderer>();
                bSo.FindProperty("lanternGlow").objectReferenceValue = mr;
                bSo.ApplyModifiedPropertiesWithoutUndo();
            }

            // Костёр и груз на берегу у маяка.
            var campfirePrefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/Campfire.prefab");
            if (campfirePrefab != null)
            {
                var cf = (GameObject)PrefabUtility.InstantiatePrefab(campfirePrefab, dockGo.transform);
                cf.name = "Campfire";
                cf.transform.position = new Vector3(-31.2f, 0.66f, 336.5f);
            }

            var propsFbx = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Models/World/DockProps.fbx");
            if (propsFbx != null)
            {
                var dp = (GameObject)PrefabUtility.InstantiatePrefab(propsFbx, env);
                dp.name = ExpPrefix + "DockProps_Mid";
                dp.transform.SetPositionAndRotation(new Vector3(-26.2f, 0.57f, 342.4f), Quaternion.Euler(0f, 20f, 0f));
                dp.transform.localScale = Vector3.one * 0.78f;
            }

            // Третий пассажир (Passenger_C), ожидающий пересадки на причале Маяка.
            var paxPrefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/Passenger.prefab");
            var paxGo = (GameObject)PrefabUtility.InstantiatePrefab(paxPrefab, dockGo.transform);
            paxGo.name = ExpPrefix + "Passenger_C";
            Vector3 pierSpot = midDock.PierSpot(0);
            paxGo.transform.SetPositionAndRotation(pierSpot, dockGo.transform.rotation);
            midPassenger = paxGo.transform;

            var cloakC = AssetDatabase.LoadAssetAtPath<Material>("Assets/Materials/Cloak_C.mat");
            var hatMat = AssetDatabase.LoadAssetAtPath<Material>("Assets/Materials/Hat_Felt.mat");
            var skinMat = AssetDatabase.LoadAssetAtPath<Material>("Assets/Materials/Skin.mat");
            var renderers = paxGo.GetComponentsInChildren<Renderer>(true);
            for (int i = 0; i < renderers.Length; i++)
            {
                Renderer r = renderers[i];
                if (r.name.Contains("Body") && cloakC != null)
                {
                    r.sharedMaterial = cloakC;
                }
                else if (r.name.Contains("Hat") && hatMat != null)
                {
                    r.gameObject.SetActive(true);
                    r.sharedMaterial = hatMat;
                }
                else if (r.name.Contains("Head") && skinMat != null)
                {
                    var ms = r.sharedMaterials;
                    if (ms.Length >= 2)
                    {
                        ms[0] = skinMat;
                        if (cloakC != null) ms[1] = cloakC;
                        r.sharedMaterials = ms;
                    }
                }
            }

            var life = paxGo.GetComponent<PassengerLife>() ?? paxGo.AddComponent<PassengerLife>();
            var lSo = new SerializedObject(life);
            lSo.FindProperty("passengerIndex").intValue = 2;
            lSo.FindProperty("motion").objectReferenceValue = motion;
            lSo.FindProperty("balance").objectReferenceValue = balance;
            lSo.FindProperty("director").objectReferenceValue = director;
            lSo.ApplyModifiedPropertiesWithoutUndo();
        }

        private static void BuildRapidsGorgeZone(Transform env)
        {
            var buoyPrefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/Buoy.prefab");
            var lanternFbx = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Models/World/ShoreLanternPost.fbx");
            var logFbx = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Models/World/DriftLog.fbx");

            if (buoyPrefab != null)
            {
                SpawnBuoyPair(buoyPrefab, env, "GorgeEntry", -4f, 372f, 13.5f, 8f);
                SpawnBuoyPair(buoyPrefab, env, "GorgeMid", 3f, 418f, 13.0f, -12f);
                SpawnBuoyPair(buoyPrefab, env, "GorgeExit", -5f, 466f, 13.5f, 10f);
            }

            // Береговые и краевые валуны в ущелье (центр x = -12..+12 полностью свободен).
            SpawnRock("Rock_A", ExpPrefix + "Rock_Rapids1", env, new Vector3(-20.5f, 0f, 386f), 25f, 1.45f, 2.3f);
            SpawnRock("Rock_B", ExpPrefix + "Rock_Rapids2", env, new Vector3(18.5f, 0f, 396f), 90f, 1.4f, 2.2f);
            SpawnRock("Rock_C", ExpPrefix + "Rock_Rapids3", env, new Vector3(-17.5f, 0f, 424f), 155f, 1.5f, 2.4f);
            SpawnRock("Rock_A", ExpPrefix + "Rock_Rapids4", env, new Vector3(17.0f, 0f, 440f), 210f, 1.4f, 2.2f);
            SpawnRock("Rock_B", ExpPrefix + "Rock_Rapids5", env, new Vector3(-19.0f, 0f, 456f), 40f, 1.35f, 2.1f);
            SpawnRock("Rock_C", ExpPrefix + "Rock_BasinEdge", env, new Vector3(16.0f, 0f, 488f), 135f, 1.3f, 2.1f);

            if (logFbx != null)
            {
                SpawnDriftLog(logFbx, ExpPrefix + "DriftLog_RapidsA", env, new Vector3(-4.5f, 0f, 385f), 18f, 0.85f, 38f);
                SpawnDriftLog(logFbx, ExpPrefix + "DriftLog_RapidsB", env, new Vector3(5.5f, 0f, 422f), -16f, 0.90f, 36f);
                SpawnDriftLog(logFbx, ExpPrefix + "DriftLog_RapidsC", env, new Vector3(-3.0f, 0f, 456f), 12f, 0.72f, 32f);
            }

            if (lanternFbx != null)
            {
                SpawnWorldModel(lanternFbx, ExpPrefix + "LanternPost_GorgeIn", env, new Vector3(22f, 0f, 376f), 175f, 1.0f);
                SpawnWorldModel(lanternFbx, ExpPrefix + "LanternPost_GorgeOut", env, new Vector3(20f, 0f, 474f), 190f, 1.0f);
            }
        }

        private static void AddIslandRimDetails(Transform env, Vector3 center, float edgeRadius, string tag)
        {
            var reedsFbx = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Models/World/ReedsCluster.fbx");
            float[] angles = { 32f, 148f, 215f, 310f };
            string[] rocks = { "Rock_A", "Rock_B", "Rock_C", "Rock_A" };
            for (int i = 0; i < angles.Length; i++)
            {
                float rad = angles[i] * Mathf.Deg2Rad;
                Vector3 rp = center + new Vector3(Mathf.Cos(rad) * edgeRadius, -0.32f, Mathf.Sin(rad) * edgeRadius);
                SpawnRock(rocks[i], $"{ExpPrefix}RimRock_{tag}_{i}", env, rp, angles[i] + 45f, 0.72f, 1.0f);

                if (reedsFbx != null && i % 2 == 0)
                {
                    float r2 = (angles[i] + 22f) * Mathf.Deg2Rad;
                    Vector3 reedPos = center + new Vector3(Mathf.Cos(r2) * (edgeRadius + 0.9f), 0f, Mathf.Sin(r2) * (edgeRadius + 0.9f));
                    SpawnWorldModel(reedsFbx, $"{ExpPrefix}RimReeds_{tag}_{i}", env, reedPos, angles[i], 0.95f);
                }
            }
        }

        private static void SpawnHut(GameObject hutFbx, string name, Transform parent, Vector3 pos, Vector3 euler, float obsRadius)
        {
            var go = (GameObject)PrefabUtility.InstantiatePrefab(hutFbx, parent);
            go.name = name;
            go.transform.SetPositionAndRotation(pos, Quaternion.Euler(euler));
            var obs = go.AddComponent<Obstacle2D>();
            obs.SetRadius(obsRadius);
        }

        private static void SpawnDriftLog(GameObject logFbx, string name, Transform parent, Vector3 pos, float rotY, float speed, float span)
        {
            var go = (GameObject)PrefabUtility.InstantiatePrefab(logFbx, parent);
            go.name = name;
            go.transform.SetPositionAndRotation(pos, Quaternion.Euler(0f, rotY, 0f));
            var obs = go.AddComponent<Obstacle2D>();
            obs.SetRadius(1.55f);
            var drift = go.AddComponent<DriftingLog>();
            var dSo = new SerializedObject(drift);
            dSo.FindProperty("driftSpeed").floatValue = speed;
            dSo.FindProperty("spanLength").floatValue = span;
            dSo.ApplyModifiedPropertiesWithoutUndo();
        }

        private static void SpawnBuoyPair(GameObject buoyPrefab, Transform parent, string tag, float centerX, float z, float width, float yawDeg)
        {
            float half = width * 0.5f;
            float rad = yawDeg * Mathf.Deg2Rad;
            Vector3 right = new Vector3(Mathf.Cos(rad), 0f, -Mathf.Sin(rad));
            Vector3 c = new Vector3(centerX, 0f, z);

            var leftB = (GameObject)PrefabUtility.InstantiatePrefab(buoyPrefab, parent);
            leftB.name = $"{ExpPrefix}Buoy_{tag}_L";
            leftB.transform.SetPositionAndRotation(c - right * half, Quaternion.identity);

            var rightB = (GameObject)PrefabUtility.InstantiatePrefab(buoyPrefab, parent);
            rightB.name = $"{ExpPrefix}Buoy_{tag}_R";
            rightB.transform.SetPositionAndRotation(c + right * half, Quaternion.identity);
        }

        private static void SpawnWorldModel(GameObject fbx, string name, Transform parent, Vector3 pos, float rotY, float scale)
        {
            var go = (GameObject)PrefabUtility.InstantiatePrefab(fbx, parent);
            go.name = name;
            go.transform.SetPositionAndRotation(pos, Quaternion.Euler(0f, rotY, 0f));
            go.transform.localScale = Vector3.one * scale;
        }

        private static void SpawnRock(string modelName, string name, Transform parent, Vector3 pos, float rotY, float scale, float obsRadius)
        {
            var fbx = AssetDatabase.LoadAssetAtPath<GameObject>($"Assets/Models/World/{modelName}.fbx");
            if (fbx == null) return;
            var go = (GameObject)PrefabUtility.InstantiatePrefab(fbx, parent);
            go.name = name;
            go.transform.SetPositionAndRotation(pos, Quaternion.Euler(0f, rotY, 0f));
            go.transform.localScale = Vector3.one * scale;
            var obs = go.AddComponent<Obstacle2D>();
            obs.SetRadius(obsRadius);
        }

        private static void RelocateNamed(Transform parent, string name, Vector3 pos, Quaternion rot)
        {
            Transform t = parent != null ? parent.Find(name) : null;
            if (t == null)
            {
                var go = GameObject.Find(name);
                if (go != null) t = go.transform;
            }
            if (t != null) t.SetPositionAndRotation(pos, rot);
        }

        private static Mesh LoadFirstMesh(string fbxPath)
        {
            var assets = AssetDatabase.LoadAllAssetsAtPath(fbxPath);
            for (int i = 0; i < assets.Length; i++)
            {
                if (assets[i] is Mesh m) return m;
            }
            return null;
        }

        private static Transform FindChildByName(Transform root, string targetName)
        {
            var all = root.GetComponentsInChildren<Transform>(true);
            for (int i = 0; i < all.Length; i++)
            {
                if (all[i] != null && all[i].name == targetName) return all[i];
            }
            return null;
        }

        private static void RemoveChildrenNamed(Transform parent, params string[] names)
        {
            var rm = new List<GameObject>();
            foreach (Transform c in parent)
            {
                for (int i = 0; i < names.Length; i++)
                {
                    if (c.name == names[i])
                    {
                        rm.Add(c.gameObject);
                        break;
                    }
                }
            }
            for (int i = 0; i < rm.Count; i++) UnityEngine.Object.DestroyImmediate(rm[i]);
        }

        private static void AuditExpandedLevel()
        {
            int zeroUvCount = 0;
            var filters = UnityEngine.Object.FindObjectsByType<MeshFilter>(FindObjectsInactive.Include);
            for (int i = 0; i < filters.Length; i++)
            {
                var mesh = filters[i].sharedMesh;
                if (mesh == null) continue;
                var uvs = new List<Vector2>();
                mesh.GetUVs(0, uvs);
                if (uvs.Count == 0 && filters[i].gameObject.activeInHierarchy)
                {
                    zeroUvCount++;
                    Debug.LogWarning($"[LevelExpansionSetup] Zero UV mesh: {filters[i].gameObject.name}");
                }
            }

            var director = UnityEngine.Object.FindAnyObjectByType<LevelDirector>();
            var dirSo = new SerializedObject(director);
            var obstacles = UnityEngine.Object.FindObjectsByType<Obstacle2D>();
            int berthBlocked = 0;
            foreach (string propName in new[] { "pickupDock", "midDock", "dropoffDock" })
            {
                var p = dirSo.FindProperty(propName);
                var dock = p != null ? p.objectReferenceValue as DockStop : null;
                if (dock == null) continue;
                Vector3 bp = dock.BerthPosition;
                Vector3 stern = bp - dock.transform.forward * 1.50f;
                for (int i = 0; i < obstacles.Length; i++)
                {
                    if (obstacles[i].IntersectsSegmentXZ(bp, bp, 0.75f) ||
                        obstacles[i].IntersectsSegmentXZ(stern, stern, 0.75f))
                    {
                        berthBlocked++;
                        Debug.LogWarning($"[LevelExpansionSetup] Berth blocked on {propName} by {obstacles[i].name}");
                    }
                }
            }

            // Проверяем минимальную ширину судоходного коридора по всем зонам z = 12..495.
            bool navOk = true;
            for (float z = 12f; z <= 495f; z += 12f)
            {
                int clearCount = 0;
                for (float x = -34f; x <= 34f; x += 2f)
                {
                    var pt = new Vector2(x, z);
                    bool hit = false;
                    for (int i = 0; i < obstacles.Length; i++)
                    {
                        if (obstacles[i].ResolveCirclePush(pt, 0.85f, out _))
                        {
                            hit = true;
                            break;
                        }
                    }
                    if (!hit) clearCount++;
                }
                if (clearCount < 5)
                {
                    navOk = false;
                    Debug.LogWarning($"[LevelExpansionSetup] Narrow passage at z={z}: clearSamples={clearCount}");
                }
            }

            Debug.Log($"[LevelExpansionSetup] AUDIT ZERO_UV_COUNT={zeroUvCount}, BERTH_BLOCKED={berthBlocked}, NAV_CLEARANCE_OK={navOk}, OBSTACLES={obstacles.Length}");
        }
    }
}
