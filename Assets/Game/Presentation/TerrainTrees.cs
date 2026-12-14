using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace SkylineSquabble.Presentation
{
    /// <summary>
    /// Draws the trees of the terrain it sits on as a few merged meshes, and tells the terrain to draw none.
    ///
    /// The terrain drew its trees one by one on the main thread: with about a thousand planted that was some 440
    /// draws and 0.4 ms of every frame (measured 2026-12-07), for trees that never move. Merged by patches of
    /// ground they are the same trees in the same places, drawn in a handful of calls and still left out patch
    /// by patch when the camera looks away. The terrain keeps its tree data, which is what this is made from.
    /// </summary>
    [RequireComponent(typeof(Terrain))]
    public sealed class TerrainTrees : MonoBehaviour
    {
        /// <summary>The side of one merged patch of trees, in metres.</summary>
        public float PatchSize = 175f;

        /// <summary>
        /// Whether a tree is turned by its planted rotation. The terrain turns only trees that have levels of
        /// detail; the game's have none, so they all stood one way, and they still do.
        /// </summary>
        public bool TurnTrees;

        /// <summary>How many trees were merged.</summary>
        public int TreeCount { get; private set; }

        /// <summary>How many patches they were merged into.</summary>
        public int PatchCount { get; private set; }

        Transform _root;
        float _terrainTreeDistance = -1f;

        void Awake()
        {
            Merge();
        }

        /// <summary>Builds the patches from the terrain's planted trees and stops the terrain drawing them.</summary>
        public void Merge()
        {
            var terrain = GetComponent<Terrain>();
            TerrainData data = terrain.terrainData;
            if (data == null || _root != null)
            {
                return;
            }

            TreePrototype[] prototypes = data.treePrototypes;
            var meshes = new Mesh[prototypes.Length];
            var materials = new Material[prototypes.Length];
            var scales = new Vector3[prototypes.Length];
            for (int i = 0; i < prototypes.Length; i++)
            {
                GameObject prefab = prototypes[i].prefab;
                MeshFilter filter = prefab != null ? prefab.GetComponent<MeshFilter>() : null;
                MeshRenderer renderer = prefab != null ? prefab.GetComponent<MeshRenderer>() : null;
                if (filter == null || renderer == null || filter.sharedMesh == null || !filter.sharedMesh.isReadable)
                {
                    // A tree this cannot merge stays the terrain's to draw: all of them do.
                    return;
                }

                meshes[i] = filter.sharedMesh;
                materials[i] = renderer.sharedMaterial;
                scales[i] = prefab.transform.localScale;
            }

            Vector3 origin = transform.position;
            Vector3 size = data.size;
            var patches = new Dictionary<(int X, int Z, int Material), List<CombineInstance>>();
            TreeInstance[] trees = data.treeInstances;
            foreach (TreeInstance tree in trees)
            {
                int kind = tree.prototypeIndex;
                if (kind < 0 || kind >= meshes.Length)
                {
                    continue;
                }

                Vector3 position = origin + Vector3.Scale(tree.position, size);
                Quaternion turn = TurnTrees ? Quaternion.AngleAxis(tree.rotation * Mathf.Rad2Deg, Vector3.up) : Quaternion.identity;
                Vector3 scale = Vector3.Scale(scales[kind], new Vector3(tree.widthScale, tree.heightScale, tree.widthScale));
                var key = (Mathf.FloorToInt(position.x / PatchSize), Mathf.FloorToInt(position.z / PatchSize), kind == 0 || materials[kind] == materials[0] ? 0 : kind);
                if (!patches.TryGetValue(key, out List<CombineInstance> patch))
                {
                    patches[key] = patch = new List<CombineInstance>();
                }

                patch.Add(new CombineInstance { mesh = meshes[kind], transform = Matrix4x4.TRS(position, turn, scale) });
                TreeCount++;
            }

            _root = new GameObject("TerrainTrees").transform;
            _root.SetParent(transform, false);
            _root.position = Vector3.zero;
            foreach (KeyValuePair<(int X, int Z, int Material), List<CombineInstance>> patch in patches)
            {
                var mesh = new Mesh { name = "TerrainTrees_" + patch.Key.X + "_" + patch.Key.Z, indexFormat = IndexFormat.UInt32 };
                mesh.CombineMeshes(patch.Value.ToArray(), true, true, false);
                mesh.UploadMeshData(true);
                var part = new GameObject(mesh.name) { layer = gameObject.layer };
                part.transform.SetParent(_root, false);
                part.AddComponent<MeshFilter>().sharedMesh = mesh;
                MeshRenderer renderer = part.AddComponent<MeshRenderer>();
                renderer.sharedMaterial = materials[patch.Key.Material];
                renderer.shadowCastingMode = ShadowCastingMode.Off;
                PatchCount++;
            }

            _terrainTreeDistance = terrain.treeDistance;
            terrain.treeDistance = 0f;
        }

        /// <summary>Hands the trees back to the terrain to draw, or takes them again; for comparing the two.</summary>
        public void DrawMerged(bool merged)
        {
            if (_root == null)
            {
                return;
            }

            _root.gameObject.SetActive(merged);
            GetComponent<Terrain>().treeDistance = merged ? 0f : _terrainTreeDistance;
        }

        void OnDestroy()
        {
            if (_root == null)
            {
                return;
            }

            foreach (MeshFilter filter in _root.GetComponentsInChildren<MeshFilter>())
            {
                Destroy(filter.sharedMesh);
            }

            var terrain = GetComponent<Terrain>();
            if (terrain != null && _terrainTreeDistance >= 0f)
            {
                terrain.treeDistance = _terrainTreeDistance;
            }
        }
    }
}
