using Ferry.Game;
using UnityEngine;

namespace Ferry.EditorTools
{
    public static partial class FerrySceneBuilder
    {
        private static void AddRiverLandmarks(DockStop start, DockStop millDock, DockStop oldDock,
            Material timber, Material lampGlass)
        {
            Material siding = CreateLit("Shore_WeatheredWood", new Color(.35f, .39f, .37f), .21f);
            Material trim = CreateLit("Shore_PaintedWood", new Color(.30f, .43f, .44f), .25f);
            Material roof = CreateLit("Shore_Slate", new Color(.145f, .205f, .23f), .32f);
            Material stone = CreateLit("Shore_Foundation", new Color(.25f, .29f, .30f), .22f);

            Transform mill = DetailGroup("Windmill", millDock.transform, new Vector3(.3f, .71f, -12.2f));
            AddShoreHouse(mill, new Vector3(3.6f, 4.5f, 3.6f), siding, trim, roof, stone, lampGlass);
            var wheel = DetailGroup("Windmill sails", mill, new Vector3(0f, 4.8f, 2.1f));
            wheel.localRotation = Quaternion.Euler(0f, 0f, 22.5f);
            wheel.gameObject.AddComponent<MillSails>();
            Box("Axle block", mill, new Vector3(0f, 4.8f, 1.94f), new Vector3(.55f, .53f, .66f), stone);
            for (int i = 0; i < 4; i++)
            {
                var sail = DetailGroup("Sail", wheel, Vector3.zero);
                sail.localRotation = Quaternion.Euler(0f, 0f, i * 90f);
                Box("Spar", sail, new Vector3(0f, 1.46f, 0f), new Vector3(.13f, 2.82f, .14f), timber);
                Box("Sailcloth", sail, new Vector3(.36f, 2f, .015f), new Vector3(.66f, 1.53f, .045f), trim);
                Box("Outer slat", sail, new Vector3(.68f, 2f, .035f), new Vector3(.065f, 1.64f, .095f), timber);
                for (int slat = 0; slat < 5; slat++)
                    Box("Cross slat", sail, new Vector3(.35f, 1.21f + slat * .39f, .05f),
                        new Vector3(.74f, .058f, .083f), timber);
            }

            Transform shelter = DetailGroup("Ferryman shelter", start.transform, new Vector3(1.7f, .6f, -10.7f));
            AddShoreHouse(shelter, new Vector3(2.7f, 1.8f, 2.15f), trim, timber, roof, stone, lampGlass);
            Transform boathouse = DetailGroup("Old pier boathouse", oldDock.transform, new Vector3(-1.85f, .62f, -11.7f));
            AddShoreHouse(boathouse, new Vector3(5.2f, 2.6f, 3.4f), siding, trim, roof, stone, lampGlass);
            AddCrates(start.transform, timber, trim, 1f);
            AddCrates(millDock.transform, timber, trim, 1f);
            AddCrates(oldDock.transform, timber, trim, -1f);
        }

        private static void AddShoreHouse(Transform house, Vector3 size, Material wall, Material trim,
            Material roof, Material stone, Material glass)
        {
            float x = size.x * .5f;
            float z = size.z * .5f;
            float h = size.y;
            Box("Raised masonry", house, new Vector3(0f, .18f, 0f), new Vector3(size.x + .16f, .42f, size.z + .18f), stone);
            Box("Siding", house, new Vector3(0f, .32f + h * .5f, 0f), size, wall);
            float eaves = .32f + h;
            float slope = .61f;
            float cover = x + .29f;
            float roofSpan = Mathf.Sqrt(1f + slope * slope) * cover;
            for (int sign = -1; sign <= 1; sign += 2)
            {
                float angle = -sign * Mathf.Atan(slope) * Mathf.Rad2Deg;
                var half = Box("Slate roof", house, new Vector3(sign * cover * .5f, eaves + slope * (x - cover * .5f), 0f),
                    new Vector3(roofSpan + .08f, .12f, size.z + .68f), roof);
                half.localRotation = Quaternion.Euler(0f, 0f, angle);
                for (int board = 0; board < 5; board++)
                {
                    float offset = (board + .5f) * x / 5f;
                    float rise = slope * (x - offset);
                    Box("Gable board", house, new Vector3(sign * offset, eaves + rise * .5f - .035f, 0f),
                        new Vector3(x / 5f + .018f, rise + .07f, size.z), wall);
                }
                for (int end = -1; end <= 1; end += 2)
                    Box("Corner beam", house, new Vector3(sign * x, .32f + h * .5f, end * z),
                        new Vector3(.15f, h, .15f), trim);
            }
            Box("Ridge", house, new Vector3(0f, eaves + x * slope + .025f, 0f), new Vector3(.16f, .15f, size.z + .70f), trim);
            Box("Eave beam", house, new Vector3(0f, eaves - .04f, z + .01f), new Vector3(size.x, .14f, .15f), trim);
            Box("Front door", house, new Vector3(-.19f * size.x, .92f, z + .03f), new Vector3(.72f, 1.2f, .13f), trim);
            AddWindow(house, new Vector3(.21f * size.x, Mathf.Min(1.36f, h * .64f) + .32f, z + .035f), trim, glass);
            var flank = DetailGroup("Side window", house, new Vector3(x + .03f, Mathf.Min(1.45f, h * .64f) + .32f, .45f));
            flank.localRotation = Quaternion.Euler(0f, 90f, 0f);
            AddWindow(flank, Vector3.zero, trim, glass);
        }

        private static void AddWindow(Transform wall, Vector3 center, Material trim, Material glass)
        {
            Box("Window frame", wall, center, new Vector3(.77f, .82f, .12f), trim);
            Box("Warm window", wall, center + Vector3.forward * .065f, new Vector3(.59f, .65f, .026f), glass);
            Vector3 face = center + Vector3.forward * .086f;
            Box("Window mullion", wall, face, new Vector3(.055f, .65f, .032f), trim);
            Box("Window transom", wall, face, new Vector3(.59f, .055f, .032f), trim);
            Box("Window sill", wall, center + new Vector3(0f, -.41f, .062f), new Vector3(.89f, .095f, .25f), trim);
            var lamp = DetailGroup("Window light", wall, center + Vector3.forward * .44f).gameObject.AddComponent<Light>();
            lamp.type = LightType.Point;
            lamp.color = new Color(1f, .63f, .32f);
            lamp.intensity = 1.45f;
            lamp.range = 5.8f;
        }

        private static void AddCrates(Transform dock, Material wood, Material trim, float side)
        {
            Transform stack = DetailGroup("Supplies", dock, new Vector3(side * .60f, .57f, -5.9f));
            for (int i = 0; i < 2; i++)
            {
                var crate = DetailGroup("Crate", stack, new Vector3(0f, .28f + i * .53f, 0f));
                crate.localRotation = Quaternion.Euler(0f, i == 0 ? 9f : -12f, 0f);
                Box("Boards", crate, Vector3.zero, new Vector3(.54f, .53f, .60f), wood);
                for (int sideIndex = -1; sideIndex <= 1; sideIndex += 2)
                    Box("Corner band", crate, new Vector3(sideIndex * .23f, 0f, .31f), new Vector3(.075f, .54f, .073f), trim);
            }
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
