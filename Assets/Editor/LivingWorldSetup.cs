using System.Collections.Generic;
using Ferry.Audio;
using Ferry.Boat;
using Ferry.Game;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace Ferry.EditorTools
{
    public static class LivingWorldSetup
    {
        private static readonly string[] ModelPaths =
        {
            "Assets/Models/Characters/PassengerBag.fbx",
            "Assets/Models/Characters/PassengerCane.fbx",
            "Assets/Models/Characters/PassengerCollar.fbx",
            "Assets/Models/Ferry/BoatClutter.fbx",
            "Assets/Models/Ferry/BoatRibs.fbx",
            "Assets/Models/Ferry/OarGripWrap.fbx",
            "Assets/Models/Ferry/CompassHousing.fbx",
            "Assets/Models/Ferry/CompassNeedle.fbx",
            "Assets/Models/Ferry/BowThwartPlank.fbx",
            "Assets/Models/Ferry/LanternFrame.fbx",
            "Assets/Models/World/PierSignpost.fbx",
            "Assets/Models/World/FishingNetRack.fbx",
            "Assets/Models/World/DockBollardRope.fbx",
            "Assets/Models/World/CampfireMesh.fbx",
            "Assets/Models/World/GangwayPlanks.fbx",
            "Assets/Models/World/LighthouseTower.fbx",
            "Assets/Models/World/SunkenHut.fbx",
            "Assets/Models/World/DriftLog.fbx"
        };

        private static readonly (string slot, string asset)[] MatRemaps =
        {
            ("Glove_Leather", "Assets/Materials/Glove_Leather.mat"),
            ("Boat_Metal", "Assets/Materials/Boat_Metal.mat"),
            ("Boat_Wood", "Assets/Materials/Boat_Wood.mat"),
            ("Boat_WoodDark", "Assets/Materials/Boat_WoodDark.mat"),
            ("Shore_WeatheredWood", "Assets/Materials/Shore_WeatheredWood.mat"),
            ("Shore_PaintedWood", "Assets/Materials/Shore_PaintedWood.mat"),
            ("Shore_Slate", "Assets/Materials/Shore_Slate.mat"),
            ("Shore_Foundation", "Assets/Materials/Shore_Foundation.mat"),
            ("Rock_Stone", "Assets/Materials/Rock_Stone.mat"),
            ("Cliff_Rock", "Assets/Materials/Cliff_Rock.mat"),
            ("Lantern_Glow", "Assets/Materials/Lantern_Glow.mat"),
            ("Cloak_A", "Assets/Materials/Cloak_A.mat"),
            ("Cloak_C", "Assets/Materials/Cloak_C.mat"),
            ("Motor_Iron", "Assets/Materials/Motor_Iron.mat")
        };

        [MenuItem("Ferry/Setup Living World")]
        public static void Run()
        {
            RemapMaterials();

            var director = Object.FindAnyObjectByType<LevelDirector>();
            var boatController = Object.FindAnyObjectByType<BoatController>();
            if (director == null || boatController == null)
            {
                Debug.LogError("[LivingWorldSetup] Missing LevelDirector or BoatController in active scene.");
                return;
            }

            WireSystems(director, boatController);
            ConfigureSternDocking(director, boatController);
            PlaceProps(director, boatController);
            AuditScene(director);

            EditorSceneManager.MarkAllScenesDirty();
            EditorSceneManager.SaveOpenScenes();
            Debug.Log("[LivingWorldSetup] OK");
        }

        private static void ConfigureSternDocking(LevelDirector director, BoatController boatController)
        {
            var docks = Object.FindObjectsByType<DockStop>();
            for (int i = 0; i < docks.Length; i++)
            {
                var dSo = new SerializedObject(docks[i]);
                dSo.FindProperty("berthLocal").vector3Value = new Vector3(0f, 0f, 2.85f);
                dSo.FindProperty("berthRadius").floatValue = 3.2f;
                dSo.ApplyModifiedPropertiesWithoutUndo();
            }

            // Сдвигаем электромотор на правую скулу кормы, чтобы проход с трапа к лавке оставался свободным.
            Transform motor = boatController.transform.Find("Model/TrollingMotor")
                ?? boatController.transform.Find("TrollingMotor");
            if (motor != null)
            {
                Undo.RecordObject(motor, "Offset TrollingMotor to starboard quarter");
                motor.localPosition = new Vector3(0.36f, 0.48f, -1.72f);
            }
        }

        private static void RemapMaterials()
        {
            var matMap = new Dictionary<string, Material>();
            foreach (var (slot, path) in MatRemaps)
            {
                var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
                if (mat != null) matMap[slot] = mat;
            }

            foreach (string fbxPath in ModelPaths)
            {
                var importer = AssetImporter.GetAtPath(fbxPath) as ModelImporter;
                if (importer == null)
                {
                    Debug.LogWarning($"[LivingWorldSetup] Importer not found: {fbxPath}");
                    continue;
                }

                importer.materialImportMode = ModelImporterMaterialImportMode.ImportViaMaterialDescription;
                importer.materialLocation = ModelImporterMaterialLocation.InPrefab;
                foreach (var kv in matMap)
                {
                    importer.AddRemap(new AssetImporter.SourceAssetIdentifier(typeof(Material), kv.Key), kv.Value);
                }
                importer.SaveAndReimport();
            }
        }

        private static void WireSystems(LevelDirector director, BoatController boatController)
        {
            var worldGo = GameObject.Find("World") ?? new GameObject("World");
            var splashMat = AssetDatabase.LoadAssetAtPath<Material>("Assets/Materials/Splash.mat");
            var foamMat = AssetDatabase.LoadAssetAtPath<Material>("Assets/Materials/Foam.mat");
            var glowMat = AssetDatabase.LoadAssetAtPath<Material>("Assets/Materials/Firefly_Glow.mat");

            Transform lanternT = null;
            var dirSo = new SerializedObject(director);
            var lanternProp = dirSo.FindProperty("lantern");
            if (lanternProp != null && lanternProp.objectReferenceValue is GameObject lanternGo)
            {
                lanternT = lanternGo.transform;
            }
            if (lanternT == null)
            {
                lanternT = boatController.transform.Find("Model/Lantern_Glass")
                    ?? boatController.transform.Find("Lantern");
            }

            var wildlife = worldGo.GetComponent<RiverWildlife>() ?? Undo.AddComponent<RiverWildlife>(worldGo);
            var wSo = new SerializedObject(wildlife);
            wSo.FindProperty("boat").objectReferenceValue = boatController.transform;
            wSo.FindProperty("bowLantern").objectReferenceValue = lanternT;
            wSo.FindProperty("splashMaterial").objectReferenceValue = splashMat;
            wSo.FindProperty("glowMaterial").objectReferenceValue = glowMat;
            wSo.ApplyModifiedPropertiesWithoutUndo();

            var mist = worldGo.GetComponent<RiverMist>() ?? Undo.AddComponent<RiverMist>(worldGo);
            var mSo = new SerializedObject(mist);
            mSo.FindProperty("boat").objectReferenceValue = boatController.transform;
            mSo.FindProperty("mistMaterial").objectReferenceValue = foamMat;
            mSo.ApplyModifiedPropertiesWithoutUndo();

            var boatAudio = Object.FindAnyObjectByType<BoatAudio>();
            var audioGo = boatAudio != null ? boatAudio.gameObject : (GameObject.Find("Audio") ?? new GameObject("Audio"));
            var zoneAmb = audioGo.GetComponent<ZoneAmbience>() ?? Undo.AddComponent<ZoneAmbience>(audioGo);
            var zSo = new SerializedObject(zoneAmb);
            zSo.FindProperty("boat").objectReferenceValue = boatController;
            zSo.ApplyModifiedPropertiesWithoutUndo();
        }

        private static void PlaceProps(LevelDirector director, BoatController boatController)
        {
            var worldParent = (GameObject.Find("World") ?? new GameObject("World")).transform;

            // 1. Шпангоуты/пайол лодки и носовой скарб на палубе (спереди от лавки, не задевает фонарь).
            Transform boatModel = boatController.transform.Find("Model") ?? boatController.transform;
            SpawnProp(
                "LivingProp_BoatRibs",
                "Assets/Models/Ferry/BoatRibs.fbx",
                boatModel,
                Vector3.zero,
                Quaternion.identity,
                Vector3.one,
                false);
            SpawnProp(
                "LivingProp_BoatClutter",
                "Assets/Models/Ferry/BoatClutter.fbx",
                boatModel,
                new Vector3(0.24f, -0.125f, 0.92f),
                Quaternion.Euler(0f, -24f, 0f),
                Vector3.one,
                false);

            // 2. Воротники-пелерины, сумка пассажира А и трость пассажира Б, привязанные к кости Body.
            var dirSo = new SerializedObject(director);
            var paxArr = dirSo.FindProperty("passengers");
            if (paxArr != null && paxArr.arraySize >= 2)
            {
                var paxA = paxArr.GetArrayElementAtIndex(0).objectReferenceValue as Transform;
                var paxB = paxArr.GetArrayElementAtIndex(1).objectReferenceValue as Transform;

                if (paxA != null)
                {
                    Transform bodyA = paxA.Find("Passenger/Passenger_Rig/Root/Body");
                    var collarA = SpawnProp(
                        "LivingProp_CollarA",
                        "Assets/Models/Characters/PassengerCollar.fbx",
                        paxA,
                        Vector3.zero,
                        Quaternion.identity,
                        Vector3.one,
                        false);
                    if (collarA != null && bodyA != null)
                    {
                        collarA.transform.SetParent(bodyA, true);
                    }
                    var bag = SpawnProp(
                        "LivingProp_PassengerBag",
                        "Assets/Models/Characters/PassengerBag.fbx",
                        paxA,
                        new Vector3(0.30f, 0.62f, 0.02f),
                        Quaternion.Euler(0f, 180f, -6f),
                        Vector3.one,
                        false);
                    if (bag != null && bodyA != null)
                    {
                        bag.transform.SetParent(bodyA, true);
                    }
                }

                if (paxB != null)
                {
                    Transform bodyB = paxB.Find("Passenger/Passenger_Rig/Root/Body");
                    var collarB = SpawnProp(
                        "LivingProp_CollarB",
                        "Assets/Models/Characters/PassengerCollar.fbx",
                        paxB,
                        Vector3.zero,
                        Quaternion.identity,
                        Vector3.one,
                        false);
                    if (collarB != null)
                    {
                        ApplyCloakMaterial(collarB, "Assets/Materials/Cloak_B.mat");
                        if (bodyB != null) collarB.transform.SetParent(bodyB, true);
                    }
                    var cane = SpawnProp(
                        "LivingProp_PassengerCane",
                        "Assets/Models/Characters/PassengerCane.fbx",
                        paxB,
                        new Vector3(-0.31f, 0.45f, 0.12f),
                        Quaternion.Euler(10f, 0f, -6f),
                        Vector3.one,
                        false);
                    if (cane != null && bodyB != null)
                    {
                        cane.transform.SetParent(bodyB, true);
                    }
                }
            }

            var midPaxProp = dirSo.FindProperty("midPassenger");
            var paxC = midPaxProp != null ? midPaxProp.objectReferenceValue as Transform : null;
            if (paxC != null)
            {
                Transform bodyC = paxC.Find("Passenger/Passenger_Rig/Root/Body");
                var collarC = SpawnProp(
                    "LivingProp_CollarC",
                    "Assets/Models/Characters/PassengerCollar.fbx",
                    paxC,
                    Vector3.zero,
                    Quaternion.identity,
                    Vector3.one,
                    false);
                if (collarC != null)
                {
                    ApplyCloakMaterial(collarC, "Assets/Materials/Cloak_C.mat");
                    if (bodyC != null) collarC.transform.SetParent(bodyC, true);
                }
                var bagC = SpawnProp(
                    "LivingProp_PassengerBagC",
                    "Assets/Models/Characters/PassengerBag.fbx",
                    paxC,
                    new Vector3(-0.28f, 0.58f, 0.04f),
                    Quaternion.Euler(0f, 165f, 4f),
                    Vector3.one,
                    false);
                if (bagC != null && bodyC != null)
                {
                    bagC.transform.SetParent(bodyC, true);
                }
            }

            // 3. Детали на причалах (указатель на подходе к берегу и кнехт с бухтой каната на внешнем краю).
            var pickupProp = dirSo.FindProperty("pickupDock");
            var midProp = dirSo.FindProperty("midDock");
            var dropoffProp = dirSo.FindProperty("dropoffDock");
            var pickup = pickupProp != null ? pickupProp.objectReferenceValue as DockStop : null;
            var mid = midProp != null ? midProp.objectReferenceValue as DockStop : null;
            var dropoff = dropoffProp != null ? dropoffProp.objectReferenceValue as DockStop : null;

            PlaceDockProps(pickup, "Pickup", worldParent);
            PlaceDockProps(mid, "Mid", worldParent);
            PlaceDockProps(dropoff, "Dropoff", worldParent);

            // 4. Стойка с рыболовными сетями на берегу у лодочной станции.
            var boathouse = FindByPrefix("Boathouse");
            if (boathouse != null)
            {
                Vector3 rackPos = boathouse.position + boathouse.TransformDirection(new Vector3(-2.6f, 0f, 3.8f));
                rackPos.y = SampleIslandSurfaceY(rackPos, boathouse.position.y + 0.05f);
                SpawnProp(
                    "LivingProp_FishingNetRack",
                    "Assets/Models/World/FishingNetRack.fbx",
                    worldParent,
                    rackPos,
                    Quaternion.Euler(0f, boathouse.eulerAngles.y + 32f, 0f),
                    Vector3.one,
                    true);
            }
        }

        private static void PlaceDockProps(DockStop dock, string tag, Transform worldParent)
        {
            if (dock == null) return;
            var dockSo = new SerializedObject(dock);
            Vector3 berthLocal = dockSo.FindProperty("berthLocal").vector3Value;
            float side = Mathf.Sign(berthLocal.x != 0f ? berthLocal.x : 1f);

            // Деревянный указатель на подходе к пристани со стороны берега (посажен на рельеф острова).
            Vector3 signWorld = dock.transform.TransformPoint(new Vector3(-side * 1.65f, 0f, -6.10f));
            signWorld.y = SampleIslandSurfaceY(signWorld, 0.55f);
            SpawnProp(
                $"LivingProp_Signpost_{tag}",
                "Assets/Models/World/PierSignpost.fbx",
                worldParent,
                signWorld,
                Quaternion.Euler(0f, dock.transform.eulerAngles.y + (side > 0 ? 28f : -28f), 0f),
                Vector3.one,
                true);

            // Кнехт с канатом и ведром на краю настила вне зоны посадки localZ in [-3.25, -1.15].
            Vector3 bollardWorld = dock.transform.TransformPoint(new Vector3(side * 0.62f, 0.57f, -0.58f));
            SpawnProp(
                $"LivingProp_Bollard_{tag}",
                "Assets/Models/World/DockBollardRope.fbx",
                dock.transform,
                bollardWorld,
                Quaternion.Euler(0f, dock.transform.eulerAngles.y + 18f, 0f),
                Vector3.one,
                true);
        }

        private static float SampleIslandSurfaceY(Vector3 worldPos, float fallbackY)
        {
            var filters = Object.FindObjectsByType<MeshFilter>();
            float bestSum = 0f;
            float bestW = 0f;
            for (int i = 0; i < filters.Length; i++)
            {
                var mf = filters[i];
                if (mf == null || mf.sharedMesh == null) continue;
                string n = mf.gameObject.name;
                if (!n.Contains("Island_A_Land") && !n.Contains("Island_B_Land")) continue;

                var mr = mf.GetComponent<MeshRenderer>();
                if (mr != null)
                {
                    Bounds b = mr.bounds;
                    if (worldPos.x < b.min.x - 1f || worldPos.x > b.max.x + 1f ||
                        worldPos.z < b.min.z - 1f || worldPos.z > b.max.z + 1f) continue;
                }

                Vector3[] verts = mf.sharedMesh.vertices;
                Transform tr = mf.transform;
                for (int v = 0; v < verts.Length; v++)
                {
                    Vector3 wp = tr.TransformPoint(verts[v]);
                    if (wp.y < 0.05f) continue;
                    float dx = wp.x - worldPos.x;
                    float dz = wp.z - worldPos.z;
                    float d2 = dx * dx + dz * dz;
                    if (d2 < 6.25f)
                    {
                        float w = 1f / (0.15f + d2);
                        bestSum += wp.y * w;
                        bestW += w;
                    }
                }
            }
            return bestW > 0f ? bestSum / bestW : fallbackY;
        }

        private static void ApplyCloakMaterial(GameObject root, string matPath)
        {
            var cloak = AssetDatabase.LoadAssetAtPath<Material>(matPath);
            var mr = root.GetComponentInChildren<MeshRenderer>();
            if (cloak == null || mr == null) return;
            var mats = mr.sharedMaterials;
            if (mats != null && mats.Length > 0)
            {
                mats[0] = cloak;
                mr.sharedMaterials = mats;
            }
            else
            {
                mr.sharedMaterial = cloak;
            }
        }

        private static GameObject SpawnProp(string goName, string assetPath, Transform parent, Vector3 pos, Quaternion rot, Vector3 scale, bool worldSpace)
        {
            DestroyAllNamed(goName);
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(assetPath);
            if (prefab == null)
            {
                Debug.LogWarning($"[LivingWorldSetup] Missing prefab: {assetPath}");
                return null;
            }

            var go = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
            go.name = goName;
            if (worldSpace)
            {
                go.transform.SetParent(parent, false);
                go.transform.SetPositionAndRotation(pos, rot);
            }
            else
            {
                go.transform.SetParent(parent, false);
                go.transform.localPosition = pos;
                go.transform.localRotation = rot;
            }
            go.transform.localScale = scale;
            return go;
        }

        private static void DestroyAllNamed(string targetName)
        {
            var all = Object.FindObjectsByType<GameObject>(FindObjectsInactive.Include);
            for (int i = 0; i < all.Length; i++)
            {
                if (all[i] != null && all[i].name == targetName)
                {
                    Object.DestroyImmediate(all[i]);
                }
            }
        }

        private static Transform FindByPrefix(string prefix)
        {
            var all = Object.FindObjectsByType<Transform>();
            for (int i = 0; i < all.Length; i++)
            {
                if (all[i] != null && all[i].name.StartsWith(prefix)) return all[i];
            }
            return null;
        }

        private static void AuditScene(LevelDirector director)
        {
            int zeroUvCount = 0;
            var filters = Object.FindObjectsByType<MeshFilter>(FindObjectsInactive.Include);
            for (int i = 0; i < filters.Length; i++)
            {
                var mesh = filters[i].sharedMesh;
                if (mesh == null) continue;
                var uvs = new List<Vector2>();
                mesh.GetUVs(0, uvs);
                if (uvs.Count == 0 && filters[i].gameObject.activeInHierarchy)
                {
                    zeroUvCount++;
                    Debug.LogWarning($"[LivingWorldSetup] Zero UV mesh: {filters[i].gameObject.name}");
                }
            }

            var dirSo = new SerializedObject(director);
            var obstacles = Object.FindObjectsByType<Obstacle2D>();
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
                    }
                }
            }

            Debug.Log($"[LivingWorldSetup] Audit ZERO_UV_COUNT={zeroUvCount}, BERTH_BLOCKED={berthBlocked}, OBSTACLES={obstacles.Length}");
        }
    }
}
