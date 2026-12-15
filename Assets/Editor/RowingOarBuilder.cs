using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace Ferry.EditorTools
{
    public static class RowingOarBuilder
    {
        private const int RingSides = 12;
        private const string PrefabPath = "Assets/Prefabs/Ferry.prefab";
        private const string RightMeshPath = "Assets/Models/Ferry/RowingOar_R.asset";
        private const string LeftMeshPath = "Assets/Models/Ferry/RowingOar_L.asset";

        private struct Station
        {
            public float X;
            public float HalfY;
            public float HalfZ;
            public float EdgeZ;
            public float SpoonZ;
            public int SubmeshWithPrev;
        }

        [MenuItem("Ferry/Rebuild Sculpted Oars")]
        public static void BuildAndWireOars()
        {
            Directory.CreateDirectory("Assets/Models/Ferry");

            Mesh rightMesh = CreateOarMesh("RowingOar_R", 1f);
            Mesh leftMesh = CreateOarMesh("RowingOar_L", -1f);

            SaveOrUpdateMeshAsset(rightMesh, RightMeshPath);
            SaveOrUpdateMeshAsset(leftMesh, LeftMeshPath);

            Mesh rightAsset = AssetDatabase.LoadAssetAtPath<Mesh>(RightMeshPath);
            Mesh leftAsset = AssetDatabase.LoadAssetAtPath<Mesh>(LeftMeshPath);

            Material woodMat = AssetDatabase.LoadAssetAtPath<Material>("Assets/Materials/Boat_Wood.mat");
            Material leatherMat = AssetDatabase.LoadAssetAtPath<Material>("Assets/Materials/Glove_Leather.mat");
            Material darkWoodMat = AssetDatabase.LoadAssetAtPath<Material>("Assets/Materials/Boat_WoodDark.mat");
            Material metalMat = AssetDatabase.LoadAssetAtPath<Material>("Assets/Materials/Boat_Metal.mat");
            var mats = new[] { woodMat, leatherMat, darkWoodMat, metalMat };

            GameObject root = PrefabUtility.LoadPrefabContents(PrefabPath);
            try
            {
                WireSide(root.transform, "OarPivot_R", "Oar_R", rightAsset, mats);
                WireSide(root.transform, "OarPivot_L", "Oar_L", leftAsset, mats);

                var oarRowing = root.GetComponentInChildren<Ferry.Boat.OarRowing>(true);
                if (oarRowing != null)
                {
                    var so = new SerializedObject(oarRowing);
                    SerializedProperty prop = so.FindProperty("bladeDistance");
                    if (prop != null)
                    {
                        prop.floatValue = 1.32f;
                        so.ApplyModifiedPropertiesWithoutUndo();
                    }
                }

                PrefabUtility.SaveAsPrefabAsset(root, PrefabPath);
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(root);
            }

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            Debug.Log("[RowingOarBuilder] Сгенерированы и подключены скульптурные вёсла (RowingOar_L / RowingOar_R).");
        }

        private static void WireSide(
            Transform root,
            string pivotName,
            string oarName,
            Mesh mesh,
            Material[] mats)
        {
            Transform pivot = root.Find(pivotName);
            if (pivot == null)
            {
                foreach (Transform child in root.GetComponentsInChildren<Transform>(true))
                {
                    if (child.name == pivotName)
                    {
                        pivot = child;
                        break;
                    }
                }
            }

            if (pivot == null)
            {
                Debug.LogWarning($"[RowingOarBuilder] Не найден {pivotName}.");
                return;
            }

            Transform oar = pivot.Find(oarName);
            if (oar != null)
            {
                oar.localPosition = Vector3.zero;
                oar.localRotation = Quaternion.identity;
                oar.localScale = Vector3.one;

                if (oar.TryGetComponent(out MeshFilter mf))
                {
                    mf.sharedMesh = mesh;
                }

                if (oar.TryGetComponent(out MeshRenderer mr))
                {
                    mr.sharedMaterials = mats;
                }
            }

            Transform oldWrap = pivot.Find("OarGripWrap");
            if (oldWrap != null)
            {
                oldWrap.gameObject.SetActive(false);
            }
        }

        private static void SaveOrUpdateMeshAsset(Mesh mesh, string path)
        {
            Mesh existing = AssetDatabase.LoadAssetAtPath<Mesh>(path);
            if (existing != null)
            {
                EditorUtility.CopySerialized(mesh, existing);
                EditorUtility.SetDirty(existing);
                Object.DestroyImmediate(mesh);
            }
            else
            {
                AssetDatabase.CreateAsset(mesh, path);
            }
        }

        private static Mesh CreateOarMesh(string name, float side)
        {
            // Координата X вдоль весла (0 = уключина): -0.48..-0.25 рукоять, -0.06..+0.07 манжета, +0.96..+1.56 вертикальная лопасть.
            var stations = new List<Station>
            {
                Round(-0.480f, 0.0005f, 0),
                Round(-0.470f, 0.014f, 0),
                Round(-0.450f, 0.0155f, 0),
                Round(-0.448f, 0.019f, 1),
                Round(-0.415f, 0.016f, 1),
                Round(-0.375f, 0.015f, 1),
                Round(-0.335f, 0.016f, 1),
                Round(-0.295f, 0.015f, 1),
                Round(-0.250f, 0.0155f, 1),
                Round(-0.246f, 0.016f, 0),
                Round(-0.064f, 0.027f, 0),
                Round(-0.060f, 0.031f, 1),
                Round(-0.056f, 0.042f, 3),
                Round(-0.026f, 0.042f, 3),
                Round(-0.022f, 0.031f, 1),
                Round(0.066f, 0.031f, 1),
                Round(0.070f, 0.027f, 0),
                Round(0.520f, 0.024f, 0),
                Round(0.950f, 0.021f, 0),
                Blade(1.030f, 0.040f, 0.018f, 0.010f, 0.002f, 0),
                Blade(1.110f, 0.070f, 0.016f, 0.007f, 0.005f, 0),
                Blade(1.220f, 0.094f, 0.014f, 0.005f, 0.009f, 0),
                Blade(1.360f, 0.099f, 0.012f, 0.0045f, 0.012f, 0),
                Blade(1.365f, 0.099f, 0.012f, 0.0045f, 0.012f, 2),
                Blade(1.445f, 0.096f, 0.011f, 0.0045f, 0.012f, 2),
                Blade(1.450f, 0.096f, 0.011f, 0.0045f, 0.012f, 0),
                Blade(1.495f, 0.088f, 0.010f, 0.0045f, 0.011f, 0),
                Blade(1.500f, 0.088f, 0.010f, 0.0045f, 0.011f, 3),
                Blade(1.542f, 0.056f, 0.008f, 0.0040f, 0.007f, 3),
                Blade(1.558f, 0.002f, 0.002f, 0.0020f, 0.000f, 3),
            };

            int ringStride = RingSides + 1;
            var verts = new List<Vector3>(stations.Count * ringStride);
            var uvs = new List<Vector2>(stations.Count * ringStride);
            var subTris = new[]
            {
                new List<int>(),
                new List<int>(),
                new List<int>(),
                new List<int>()
            };

            for (int s = 0; s < stations.Count; s++)
            {
                Station st = stations[s];
                float worldX = st.X * side;
                for (int j = 0; j < ringStride; j++)
                {
                    float frac = (float)j / RingSides;
                    float theta = frac * Mathf.PI * 2f;
                    float cosT = Mathf.Cos(theta);
                    float sinT = Mathf.Sin(theta);

                    float y = cosT * st.HalfY;
                    float yMag = Mathf.Abs(cosT);
                    float localHalfZ = Mathf.Lerp(st.HalfZ, st.EdgeZ, yMag * yMag);
                    float z = sinT * localHalfZ - st.SpoonZ * (yMag * yMag);

                    verts.Add(new Vector3(worldX, y, z));
                    uvs.Add(new Vector2(st.X * 0.75f + 0.5f, frac));
                }
            }

            for (int s = 0; s < stations.Count - 1; s++)
            {
                List<int> tris = subTris[stations[s + 1].SubmeshWithPrev];
                int r0 = s * ringStride;
                int r1 = (s + 1) * ringStride;

                for (int j = 0; j < RingSides; j++)
                {
                    int a = r0 + j;
                    int b = r0 + j + 1;
                    int c = r1 + j + 1;
                    int d = r1 + j;

                    if (side >= 0f)
                    {
                        tris.Add(a);
                        tris.Add(b);
                        tris.Add(d);

                        tris.Add(b);
                        tris.Add(c);
                        tris.Add(d);
                    }
                    else
                    {
                        tris.Add(a);
                        tris.Add(d);
                        tris.Add(b);

                        tris.Add(b);
                        tris.Add(d);
                        tris.Add(c);
                    }
                }
            }

            var mesh = new Mesh { name = name };
            mesh.SetVertices(verts);
            mesh.SetUVs(0, uvs);
            mesh.subMeshCount = subTris.Length;
            for (int i = 0; i < subTris.Length; i++)
            {
                mesh.SetTriangles(subTris[i], i);
            }

            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            return mesh;
        }

        private static Station Round(float x, float r, int submesh)
        {
            return new Station
            {
                X = x,
                HalfY = r,
                HalfZ = r,
                EdgeZ = r,
                SpoonZ = 0f,
                SubmeshWithPrev = submesh
            };
        }

        private static Station Blade(float x, float halfY, float spineZ, float edgeZ, float spoonZ, int submesh)
        {
            return new Station
            {
                X = x,
                HalfY = halfY,
                HalfZ = spineZ,
                EdgeZ = edgeZ,
                SpoonZ = spoonZ,
                SubmeshWithPrev = submesh
            };
        }
    }
}
