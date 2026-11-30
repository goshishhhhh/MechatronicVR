using Ferry.Game;
using UnityEngine;

namespace Ferry.EditorTools
{
    public static partial class FerrySceneBuilder
    {
        private static void AddRiverLandmarks(DockStop start, DockStop millDock, DockStop oldDock, Material[] baseMaterials)
        {
            Material siding = CreateLit("Shore_WeatheredWood", new Color(.35f, .39f, .37f), .21f);
            Material trim = CreateLit("Shore_PaintedWood", new Color(.30f, .43f, .44f), .25f);
            Material roof = CreateLit("Shore_Slate", new Color(.145f, .205f, .23f), .32f);
            Material stone = CreateLit("Shore_Foundation", new Color(.25f, .29f, .30f), .22f);

            var matList = new System.Collections.Generic.List<Material>(baseMaterials) { siding, trim, roof, stone };
            Material[] mats = matList.ToArray();

            GameObject mill = PlaceModel("Windmill", millDock.transform, new Vector3(.3f, .48f, -12.2f), 0f, mats, local: true);
            GameObject sails = PlaceModel("WindmillSails", mill.transform, new Vector3(0f, 4.95f, 2.36f), 0f, mats, local: true);
            sails.transform.localRotation = Quaternion.Euler(0f, 0f, 22.5f);
            sails.AddComponent<MillSails>();
            AddWindowLight(mill.transform, new Vector3(0f, 3.85f, 1.95f));
            AddWindowLight(mill.transform, new Vector3(-1.95f, 2.88f, 0f));

            GameObject shelter = PlaceModel("Shelter", start.transform, new Vector3(1.7f, .45f, -10.7f), 0f, mats, local: true);
            AddWindowLight(shelter.transform, new Vector3(-0.56f, 1.44f, 1.35f));
            AddWindowLight(shelter.transform, new Vector3(-1.75f, 1.44f, -0.22f));

            GameObject boathouse = PlaceModel("Boathouse", oldDock.transform, new Vector3(-1.85f, .48f, -11.7f), 0f, mats, local: true);
            AddWindowLight(boathouse.transform, new Vector3(-1.15f, 1.78f, 2.15f));
            AddWindowLight(boathouse.transform, new Vector3(-3.05f, 1.78f, -0.35f));

            PlaceModel("Supplies", start.transform, new Vector3(.56f, .57f, -5.9f), 0f, mats, local: true);
            PlaceModel("Supplies", millDock.transform, new Vector3(.56f, .57f, -5.9f), 0f, mats, local: true);
            PlaceModel("Supplies", oldDock.transform, new Vector3(-.56f, .57f, -5.9f), 180f, mats, local: true);
        }

        private static void AddWindowLight(Transform parent, Vector3 localPos)
        {
            var go = DetailGroup("Window light", parent, localPos).gameObject;
            var lamp = go.AddComponent<Light>();
            lamp.type = LightType.Point;
            lamp.color = new Color(1f, .63f, .32f);
            lamp.intensity = 1.75f;
            lamp.range = 6.5f;
            lamp.shadows = LightShadows.None;
            var flicker = go.AddComponent<FlickerLight>();
            SetFloat(flicker, "amount", 0.06f);
            SetFloat(flicker, "speed", 1.8f);
        }

        private static void AddLanternFrame(Transform boatModel, Material metal)
        {
            Renderer glass = boatModel.Find("Lantern_Glass")?.GetComponent<Renderer>();
            if (glass == null) return;
            Bounds bounds = glass.localBounds;
            var cage = DetailGroup("Lantern ironwork", glass.transform, bounds.center);
            Vector3 size = bounds.size;
            float bar = Mathf.Min(size.x, size.z) * .055f;
            for (int xSign = -1; xSign <= 1; xSign += 2)
            {
                for (int zSign = -1; zSign <= 1; zSign += 2)
                    Box("Corner upright", cage, new Vector3(xSign * size.x * .49f, 0f, zSign * size.z * .49f),
                        new Vector3(bar, size.y * 1.04f, bar), metal);
                Box("Glazing band", cage, new Vector3(0f, xSign * size.y * .33f, 0f),
                    new Vector3(size.x * 1.035f, size.y * .047f, size.z * 1.035f), metal);
            }
        }

        private static Transform DetailGroup(string name, Transform parent, Vector3 center)
        {
            var transform = new GameObject(name).transform;
            transform.SetParent(parent, false);
            transform.localPosition = center;
            return transform;
        }

        private static Transform Box(string name, Transform parent, Vector3 center, Vector3 size, Material material)
        {
            var piece = GameObject.CreatePrimitive(PrimitiveType.Cube);
            piece.name = name;
            Object.DestroyImmediate(piece.GetComponent<Collider>());
            piece.transform.SetParent(parent, false);
            piece.transform.localPosition = center;
            piece.transform.localScale = size;
            piece.GetComponent<Renderer>().sharedMaterial = material;
            return piece.transform;
        }
    }
}
