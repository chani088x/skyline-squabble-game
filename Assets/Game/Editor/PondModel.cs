using System.Collections.Generic;
using SkylineSquabble.Presentation;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace SkylineSquabble.EditorTools
{
    /// <summary>
    /// The park's pond modelled in Blender (story 128, <c>tools/blender/park_pond.py</c>, source file
    /// <c>art/props/park_pond.blend</c>): a round bank of stones with lily pads and reeds, and its water as a part
    /// of its own, drawn by a shader that moves it.
    ///
    /// The model goes onto the Decor prefab every pond of the city's dressing is an instance of, so the ponds the
    /// team placed by hand keep their places. The trees that stood on a pond are moved off it once, by hand from
    /// the menu "Skyline Squabble/Move Trees Off Ponds": the dressing prefab is the team's, and a rebuild never
    /// changes it.
    /// </summary>
    public static class PondModel
    {
        /// <summary>The model's file, and the two objects in it.</summary>
        public const string File = "ParkPond";
        public const string BankPart = "ParkPond";
        public const string WaterPart = "ParkPondWater";

        /// <summary>The pond's Decor prefab, and the child of it that is the water.</summary>
        public const string PrefabPath = CityDressingBaker.DecorDir + "/Pond.prefab";
        public const string WaterChild = "Water";

        const string MeshesDir = CityDressingBaker.DecorDir + "/Meshes";
        const string ToonPath = "Assets/Game/Generated/Materials/Toon.mat";
        const string WaterMaterialPath = "Assets/Game/Generated/Materials/PondWater.mat";
        const string WaterShaderPath = "Assets/Game/Shaders/PondWater.shader";

        /// <summary>
        /// Puts the model on the pond's Decor prefab: the bank as the prefab's own mesh, merged at startup like the
        /// trees, the water as a child with its own material, and the marker the trees are kept clear of. Whatever
        /// else is on the prefab stays. Run by "Rebuild Project Content"; the prefab is saved only when it changes.
        /// </summary>
        public static void Apply(Material toon)
        {
            if (AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath) == null)
            {
                Debug.LogWarning("[PondModel] No " + PrefabPath + ": the city's dressing has not been baked.");
                return;
            }

            Mesh bank = SaveMesh(PropModels.Load(File, BankPart));
            Mesh water = SaveMesh(PropModels.Load(File, WaterPart));
            Material waterMaterial = WaterMaterial();
            GameObject root = PrefabUtility.LoadPrefabContents(PrefabPath);
            try
            {
                bool changed = SetMesh(root, bank, toon, ShadowCastingMode.On, true);
                Transform child = root.transform.Find(WaterChild);
                if (child == null)
                {
                    child = new GameObject(WaterChild).transform;
                    child.SetParent(root.transform, false);
                    changed = true;
                }

                // The water is flat and lit by nothing: it casts and takes no shadow.
                changed |= SetMesh(child.gameObject, water, waterMaterial, ShadowCastingMode.Off, false);
                if (root.GetComponent<PondMarker>() == null)
                {
                    root.AddComponent<PondMarker>();
                    changed = true;
                }

                if (changed)
                {
                    PrefabUtility.SaveAsPrefabAsset(root, PrefabPath);
                    Debug.Log("[PondModel] Put the pond's model on " + PrefabPath + ".");
                }
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(root);
            }
        }

        /// <summary>
        /// Moves the trees of the city's dressing that stand on a pond straight out to its edge, and saves the
        /// dressing when any moved. Returns a line for each tree moved: which, from where, to where.
        /// </summary>
        public static List<string> MoveTreesOffPonds()
        {
            GameObject root = PrefabUtility.LoadPrefabContents(CityDressingBaker.PrefabPath);
            try
            {
                List<string> moved = CityDressing.MoveTreesOffPonds(root.transform);
                foreach (string line in moved)
                {
                    Debug.Log("[PondModel] moved " + line);
                }

                if (moved.Count > 0)
                {
                    PrefabUtility.SaveAsPrefabAsset(root, CityDressingBaker.PrefabPath);
                }

                Debug.Log("[PondModel] " + moved.Count + " trees moved off the ponds in " + CityDressingBaker.PrefabPath + ".");
                return moved;
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(root);
            }
        }

        [MenuItem("Skyline Squabble/Move Trees Off Ponds")]
        static void MoveFromMenu()
        {
            if (AssetDatabase.LoadAssetAtPath<GameObject>(CityDressingBaker.PrefabPath) == null)
            {
                EditorUtility.DisplayDialog("Move Trees Off Ponds", "There is no " + CityDressingBaker.PrefabPath + " yet.", "OK");
                return;
            }

            List<string> moved = MoveTreesOffPonds();
            EditorUtility.DisplayDialog("Move Trees Off Ponds", moved.Count == 0 ? "No tree stands on a pond." : moved.Count + " trees were moved off the ponds; they are listed in the Console.", "OK");
        }

        /// <summary>Batch entry (-executeMethod): puts the model on the pond's prefab, without the rest of a rebuild.</summary>
        public static void ApplyBatch()
        {
            Apply(AssetDatabase.LoadAssetAtPath<Material>(ToonPath));
            AssetDatabase.SaveAssets();
        }

        /// <summary>Batch entry (-executeMethod): moves the trees off the ponds, as the menu does.</summary>
        public static void MoveTreesBatch()
        {
            MoveTreesOffPonds();
            AssetDatabase.SaveAssets();
        }

        static Material WaterMaterial()
        {
            Shader shader = AssetDatabase.LoadAssetAtPath<Shader>(WaterShaderPath);
            Material material = AssetDatabase.LoadAssetAtPath<Material>(WaterMaterialPath);
            if (material == null)
            {
                material = new Material(shader);
                AssetDatabase.CreateAsset(material, WaterMaterialPath);
            }
            else if (material.shader != shader)
            {
                material.shader = shader;
                EditorUtility.SetDirty(material);
            }

            return material;
        }

        /// <summary>Sets a part's mesh, material and shadows; true when any of them was something else.</summary>
        static bool SetMesh(GameObject part, Mesh mesh, Material material, ShadowCastingMode shadows, bool receives)
        {
            MeshFilter filter = part.GetComponent<MeshFilter>();
            if (filter == null)
            {
                filter = part.AddComponent<MeshFilter>();
            }

            MeshRenderer renderer = part.GetComponent<MeshRenderer>();
            if (renderer == null)
            {
                renderer = part.AddComponent<MeshRenderer>();
            }

            bool same = filter.sharedMesh == mesh && renderer.sharedMaterial == material && renderer.shadowCastingMode == shadows && renderer.receiveShadows == receives;
            filter.sharedMesh = mesh;
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = shadows;
            renderer.receiveShadows = receives;
            return !same;
        }

        /// <summary>Saves a mesh with the Decor pieces' own, over the one saved before so the prefab keeps pointing at it.</summary>
        static Mesh SaveMesh(Mesh mesh)
        {
            string path = MeshesDir + "/" + mesh.name + ".asset";
            Mesh existing = AssetDatabase.LoadAssetAtPath<Mesh>(path);
            if (existing == null)
            {
                AssetDatabase.CreateAsset(mesh, path);
                return mesh;
            }

            EditorUtility.CopySerialized(mesh, existing);
            Object.DestroyImmediate(mesh);
            return existing;
        }
    }
}
