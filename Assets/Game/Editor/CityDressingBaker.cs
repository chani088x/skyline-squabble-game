using System.Collections.Generic;
using System.IO;
using SkylineSquabble.Gameplay;
using SkylineSquabble.Presentation;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace SkylineSquabble.EditorTools
{
    /// <summary>
    /// Bakes the city's ground and dressing into CityDressing.prefab (story 061), once, from the code that
    /// used to make it at startup (<see cref="CityDressingPlan"/>, <see cref="CityDressingShapes"/>). After
    /// that the prefab belongs to the team: it is edited by hand, baking never overwrites it, and
    /// "Rebuild Project Content" only places it in the Main and Training scenes.
    ///
    /// Each lamp, tree, traffic light, parked car, pond and block ground is an instance of a Decor prefab in
    /// <see cref="DecorDir"/>, grouped by district and block; the ground, the road paint (by area) and the
    /// coast are meshes of their own. Saving the prefab in the prefab editor checks it, and so does the menu
    /// "Skyline Squabble/Check City Dressing".
    /// </summary>
    [InitializeOnLoad]
    public static class CityDressingBaker
    {
        /// <summary>The baked dressing.</summary>
        public const string PrefabPath = "Assets/Game/Prefabs/CityDressing.prefab";

        /// <summary>The pieces the dressing is made of, one prefab each.</summary>
        public const string DecorDir = "Assets/Game/Prefabs/Decor";

        const string DecorMeshesDir = DecorDir + "/Meshes";
        const string CityMeshesDir = "Assets/Game/Prefabs/CityDressingMeshes";
        const string ConfigPath = "Assets/Game/Data/GameConfig.asset";
        const string CoursePath = "Assets/Game/Data/TrainingCourse.asset";
        const string ToonPath = "Assets/Game/Generated/Materials/Toon.mat";
        const string ToonFlatPath = "Assets/Game/Generated/Materials/ToonFlat.mat";

        static CityDressingBaker()
        {
            PrefabStage.prefabSaved += CheckSaved;
        }

        [MenuItem("Skyline Squabble/Bake City Dressing")]
        static void BakeFromMenu()
        {
            if (AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath) != null)
            {
                EditorUtility.DisplayDialog(
                    "Bake City Dressing",
                    PrefabPath + " is already there. It is edited by hand now, so baking never overwrites it. To bake it again from code, delete it first.",
                    "OK");
                return;
            }

            Bake(AssetDatabase.LoadAssetAtPath<GameConfig>(ConfigPath), AssetDatabase.LoadAssetAtPath<CourseLayout>(CoursePath), AssetDatabase.LoadAssetAtPath<Material>(ToonPath), AssetDatabase.LoadAssetAtPath<Material>(ToonFlatPath));
            AssetDatabase.SaveAssets();
        }

        [MenuItem("Skyline Squabble/Check City Dressing")]
        static void CheckFromMenu()
        {
            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath);
            if (prefab == null)
            {
                EditorUtility.DisplayDialog("Check City Dressing", "There is no " + PrefabPath + " yet.", "OK");
                return;
            }

            List<string> problems = Check(prefab);
            foreach (string problem in problems)
            {
                Debug.LogWarning("[CityDressing] " + problem);
            }

            EditorUtility.DisplayDialog("Check City Dressing", problems.Count == 0 ? "Every piece stands clear of the buildings, structures and traffic lanes." : problems.Count + " pieces are in the way; they are listed in the Console.", "OK");
        }

        /// <summary>The dressing prefab, baked first if it is not there yet (a new checkout, or after it was deleted to bake again).</summary>
        public static GameObject EnsureBaked(GameConfig config, Material toon, Material toonFlat)
        {
            GameObject existing = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath);
            return existing != null ? existing : Bake(config, AssetDatabase.LoadAssetAtPath<CourseLayout>(CoursePath), toon, toonFlat);
        }

        /// <summary>What is in the way in a dressing prefab: each piece on a building lot, in a structure or in a traffic lane.</summary>
        public static List<string> Check(GameObject prefab)
        {
            GameObject copy = Object.Instantiate(prefab);
            try
            {
                CityDressing dressing = copy.GetComponent<CityDressing>();
                var problems = new List<string>();
                foreach (CityDressing.Problem problem in CityDressing.FindProblems(copy.transform, dressing != null ? dressing.Config : null))
                {
                    problems.Add(problem.Text);
                }

                return problems;
            }
            finally
            {
                Object.DestroyImmediate(copy);
            }
        }

        static void CheckSaved(GameObject saved)
        {
            CityDressing dressing = saved != null ? saved.GetComponent<CityDressing>() : null;
            if (dressing == null)
            {
                return;
            }

            List<CityDressing.Problem> problems = CityDressing.FindProblems(saved.transform, dressing.Config);
            foreach (CityDressing.Problem problem in problems)
            {
                Debug.LogWarning("[CityDressing] " + problem.Text, problem.Piece);
            }

            if (problems.Count > 0)
            {
                Debug.LogWarning("[CityDressing] " + problems.Count + " pieces are in the way of the buildings, structures or traffic; they are boxed in red in the Scene view.");
            }
        }

        /// <summary>Bakes the dressing as the code laid it out for the match city (no course) and saves it as the prefab.</summary>
        static GameObject Bake(GameConfig config, CourseLayout course, Material toon, Material toonFlat)
        {
            EnsureFolder(DecorDir);
            EnsureFolder(DecorMeshesDir);
            EnsureFolder(CityMeshesDir);
            var decor = new Decor(toon, toonFlat);

            var root = new GameObject("CityDressing");
            CityDressing dressing = root.AddComponent<CityDressing>();
            dressing.Config = config;
            dressing.Course = course;

            var ground = new MeshBuilder();
            CityDressingShapes.Ground(ground);
            AddMeshObject(root.transform, "Ground", SaveCityMesh(ground.ToMesh("Ground")), toonFlat, ShadowCastingMode.Off);

            var coast = new MeshBuilder();
            CityDressingShapes.Coast(coast);
            AddMeshObject(root.transform, "Coast", SaveCityMesh(coast.ToMesh("Coast")), toon, ShadowCastingMode.On);

            Transform streets = Group(root.transform, "Streets");
            var paint = new MeshBuilder[CityRuntime.ChunksPerSide, CityRuntime.ChunksPerSide];
            CityDressingShapes.RoadPaint((x, z) =>
            {
                int i = Area(x);
                int j = Area(z);
                return paint[i, j] ??= new MeshBuilder();
            });
            Transform paintGroup = Group(streets, "Road Paint");
            for (int j = 0; j < CityRuntime.ChunksPerSide; j++)
            {
                for (int i = 0; i < CityRuntime.ChunksPerSide; i++)
                {
                    if (paint[i, j] != null && !paint[i, j].IsEmpty)
                    {
                        string name = "RoadPaint_" + i + "_" + j;
                        AddMeshObject(paintGroup, name, SaveCityMesh(paint[i, j].ToMesh(name)), toonFlat, ShadowCastingMode.On);
                    }
                }
            }

            Transform trafficLights = Group(streets, "Traffic Lights");
            var districts = new Dictionary<DistrictKind, Transform>();
            var blocks = new Dictionary<Vector2Int, Transform>();
            CityLayout city = config.City;
            CityDressingPlan plan = CityDressingPlan.Make(city, null, _ => false, new System.Random(config.CitySeed + 1));
            foreach (DressingPiece piece in plan.Pieces)
            {
                Transform parent = trafficLights;
                if (piece.Block.x >= 0)
                {
                    if (!blocks.TryGetValue(piece.Block, out parent))
                    {
                        DistrictKind district = city.DistrictAt(piece.Block.x, piece.Block.y);
                        if (!districts.TryGetValue(district, out Transform districtGroup))
                        {
                            districtGroup = Group(root.transform, district.ToString());
                            districts.Add(district, districtGroup);
                        }

                        parent = Group(districtGroup, "Block " + piece.Block.x + "," + piece.Block.y);
                        blocks.Add(piece.Block, parent);
                    }
                }

                var instance = (GameObject)PrefabUtility.InstantiatePrefab(decor.For(piece), parent);
                instance.transform.SetLocalPositionAndRotation(piece.Position, Quaternion.Euler(0f, piece.Yaw, 0f));
                instance.transform.localScale = Vector3.one * piece.Scale;
            }

            GameObject prefab = PrefabUtility.SaveAsPrefabAsset(root, PrefabPath);
            Object.DestroyImmediate(root);
            Debug.Log("[CityDressingBaker] Baked " + PrefabPath + ": " + plan.Pieces.Count + " pieces.");
            return prefab;
        }

        /// <summary>The Decor prefabs, each made the first time it is needed and kept as it is after that.</summary>
        sealed class Decor
        {
            readonly Material _toon;
            readonly Material _toonFlat;
            readonly Dictionary<string, GameObject> _made = new Dictionary<string, GameObject>();

            public Decor(Material toon, Material toonFlat)
            {
                _toon = toon;
                _toonFlat = toonFlat;
            }

            public GameObject For(DressingPiece piece)
            {
                switch (piece.Kind)
                {
                    case DressingKind.Lamp:
                        return Get("StreetLamp", CityDressingShapes.Lamp, _toonFlat, typeof(LampMarker), typeof(KeepOnCourse));
                    case DressingKind.Tree:
                        return Get("Tree", CityDressingShapes.Tree, _toon, typeof(TreeMarker));
                    case DressingKind.TrafficLight:
                        return Get("TrafficLight", CityDressingShapes.TrafficLight, _toonFlat, typeof(KeepOnCourse));
                    case DressingKind.Pond:
                        return Get("Pond", CityDressingShapes.Pond, _toonFlat, typeof(PondMarker));
                    case DressingKind.ParkedCar:
                        Color body = CityDressingShapes.CarColors[piece.Variant];
                        return Get("ParkedCar_" + CityDressingShapes.CarColorNames[piece.Variant], builder => CityDressingShapes.Car(builder, body), _toonFlat);
                    default:
                        var district = (DistrictKind)piece.Variant;
                        return Get("BlockGround_" + district, builder => CityDressingShapes.BlockGround(builder, district), _toonFlat, typeof(KeepOnCourse));
                }
            }

            GameObject Get(string name, System.Action<MeshBuilder> shape, Material material, params System.Type[] markers)
            {
                if (_made.TryGetValue(name, out GameObject made))
                {
                    return made;
                }

                string path = DecorDir + "/" + name + ".prefab";
                GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
                if (prefab == null)
                {
                    var builder = new MeshBuilder();
                    shape(builder);
                    Mesh mesh = SaveMesh(builder.ToMesh(name), DecorMeshesDir);
                    var piece = new GameObject(name);
                    AddMeshTo(piece, mesh, material, ShadowCastingMode.On);
                    foreach (System.Type marker in markers)
                    {
                        piece.AddComponent(marker);
                    }

                    prefab = PrefabUtility.SaveAsPrefabAsset(piece, path);
                    Object.DestroyImmediate(piece);
                }

                _made.Add(name, prefab);
                return prefab;
            }
        }

        static int Area(float value)
        {
            return Mathf.Clamp(Mathf.FloorToInt((value - CityRuntime.ChunkOrigin) / CityRuntime.ChunkSpan), 0, CityRuntime.ChunksPerSide - 1);
        }

        static Transform Group(Transform parent, string name)
        {
            var group = new GameObject(name).transform;
            group.SetParent(parent, false);
            return group;
        }

        static void AddMeshObject(Transform parent, string name, Mesh mesh, Material material, ShadowCastingMode shadows)
        {
            var part = new GameObject(name);
            part.transform.SetParent(parent, false);
            AddMeshTo(part, mesh, material, shadows);
        }

        static void AddMeshTo(GameObject target, Mesh mesh, Material material, ShadowCastingMode shadows)
        {
            target.AddComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = target.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = shadows;
        }

        static Mesh SaveCityMesh(Mesh mesh)
        {
            return SaveMesh(mesh, CityMeshesDir);
        }

        static Mesh SaveMesh(Mesh mesh, string folder)
        {
            string path = folder + "/" + mesh.name + ".asset";
            Mesh existing = AssetDatabase.LoadAssetAtPath<Mesh>(path);
            if (existing == null)
            {
                AssetDatabase.CreateAsset(mesh, path);
                return mesh;
            }

            EditorUtility.CopySerialized(mesh, existing);
            return existing;
        }

        static void EnsureFolder(string folder)
        {
            if (!AssetDatabase.IsValidFolder(folder))
            {
                string parent = Path.GetDirectoryName(folder).Replace('\\', '/');
                EnsureFolder(parent);
                AssetDatabase.CreateFolder(parent, Path.GetFileName(folder));
            }
        }
    }
}
