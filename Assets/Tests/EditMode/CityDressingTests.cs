using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using SkylineSquabble.EditorTools;
using SkylineSquabble.Gameplay;
using SkylineSquabble.Presentation;
using UnityEditor;
using UnityEngine;

namespace SkylineSquabble.Tests
{
    /// <summary>
    /// Story 061: the city's ground and dressing as a prefab the team edits by hand. The plan the prefab
    /// was baked from lays out what the code did; pieces merge into area meshes turned the right way; a
    /// training course hides what stands in its blocks; and the check catches a piece in the way.
    /// </summary>
    public sealed class CityDressingTests
    {
        const string ConfigPath = "Assets/Game/Data/GameConfig.asset";

        /// <summary>Ten road lines each way meet at a hundred crossings, each with one traffic light.</summary>
        const int Crossings = 100;

        const int Blocks = CityLayout.BlocksPerSide * CityLayout.BlocksPerSide;
        const int LampsPerBlock = 8;

        readonly List<Object> _made = new List<Object>();

        [TearDown]
        public void TearDown()
        {
            foreach (Object made in _made)
            {
                Object.DestroyImmediate(made);
            }

            _made.Clear();
        }

        static CityDressingPlan MatchPlan(CourseLayout course = null)
        {
            var city = new CityLayout(20261110);
            return CityDressingPlan.Make(city, course, _ => false, new System.Random(20261110 + 1));
        }

        static int Count(CityDressingPlan plan, DressingKind kind)
        {
            return plan.Pieces.Count(piece => piece.Kind == kind);
        }

        [Test]
        public void Plan_MatchCity_HasALightAtEveryCrossingAGroundAndEightLampsInEveryBlock()
        {
            // Arrange & Act
            CityDressingPlan plan = MatchPlan();

            // Assert
            Assert.AreEqual(Crossings, Count(plan, DressingKind.TrafficLight));
            Assert.AreEqual(Blocks, Count(plan, DressingKind.BlockGround));
            Assert.AreEqual(Blocks * LampsPerBlock, Count(plan, DressingKind.Lamp));
            Assert.Greater(Count(plan, DressingKind.Tree), 0);
            Assert.Greater(Count(plan, DressingKind.ParkedCar), 0);
        }

        [Test]
        public void Plan_SameSeed_LaysOutTheSameAndLeavesTheRandomWhereItWas()
        {
            // Arrange
            var city = new CityLayout(20261110);
            var first = new System.Random(7);
            var second = new System.Random(7);

            // Act
            CityDressingPlan a = CityDressingPlan.Make(city, null, _ => false, first);
            CityDressingPlan b = CityDressingPlan.Make(city, null, _ => false, second);

            // Assert: the towers drawn after the plan take the same numbers either way.
            CollectionAssert.AreEqual(a.Pieces.Select(piece => piece.Position).ToList(), b.Pieces.Select(piece => piece.Position).ToList());
            Assert.AreEqual(first.Next(), second.Next());
        }

        [Test]
        public void Plan_CourseClearsABlock_ItsLampsStayAndItsTreesGo()
        {
            // Arrange
            var course = ScriptableObject.CreateInstance<CourseLayout>();
            _made.Add(course);
            CityDressingPlan open = MatchPlan();
            Vector2Int block = open.Pieces.First(piece => piece.Kind == DressingKind.Tree).Block;
            course.ClearBlocks = new[] { block };

            // Act
            CityDressingPlan cleared = MatchPlan(course);

            // Assert
            Assert.AreEqual(LampsPerBlock, cleared.Pieces.Count(piece => piece.Block == block && piece.Kind == DressingKind.Lamp));
            Assert.AreEqual(0, cleared.Pieces.Count(piece => piece.Block == block && piece.Kind == DressingKind.Tree));
        }

        [Test]
        public void AddMesh_TurnedAQuarter_TurnsItsPositionsNormalsAndOutlineNormals()
        {
            // Arrange: a box a metre to the +x of its pivot.
            var piece = new MeshBuilder();
            piece.AddBox(new Vector3(1f, 0f, 0f), Vector3.one * 0.5f, Color.white);
            Mesh mesh = piece.ToMesh("Piece");
            _made.Add(mesh);
            MeshBuilder.Source source = MeshBuilder.Source.Read(mesh);
            var merged = new MeshBuilder();

            // Act: turned a quarter about the vertical, +x goes to -z.
            merged.AddMesh(source, Matrix4x4.TRS(Vector3.zero, Quaternion.Euler(0f, 90f, 0f), Vector3.one));
            Mesh result = merged.ToMesh("Merged");
            _made.Add(result);

            // Assert
            Assert.That(result.bounds.center.z, Is.EqualTo(-1f).Within(0.001f));
            Assert.That(result.bounds.center.x, Is.EqualTo(0f).Within(0.001f));
            var outline = new List<Vector3>();
            result.GetUVs(1, outline);
            Vector3[] normals = result.normals;
            Vector3[] vertices = result.vertices;
            for (int i = 0; i < vertices.Length; i++)
            {
                Vector3 outward = (vertices[i] - result.bounds.center).normalized;
                Assert.Greater(Vector3.Dot(outline[i], outward), 0.9f, "the outline pushes out of the turned box");
                Assert.Greater(Vector3.Dot(normals[i], outward), 0f, "the face normals point out of the turned box");
            }
        }

        [Test]
        public void AddMesh_Mirrored_KeepsItsFacesOutward()
        {
            // Arrange
            var piece = new MeshBuilder();
            piece.AddBox(Vector3.zero, Vector3.one, Color.white);
            Mesh mesh = piece.ToMesh("Piece");
            _made.Add(mesh);
            var merged = new MeshBuilder();

            // Act
            merged.AddMesh(MeshBuilder.Source.Read(mesh), Matrix4x4.Scale(new Vector3(-1f, 1f, 1f)));
            Mesh result = merged.ToMesh("Merged");
            _made.Add(result);

            // Assert: every triangle winds so that it faces the way its vertices' normals do.
            int[] triangles = result.triangles;
            Vector3[] vertices = result.vertices;
            Vector3[] normals = result.normals;
            for (int i = 0; i < triangles.Length; i += 3)
            {
                Vector3 face = Vector3.Cross(vertices[triangles[i + 1]] - vertices[triangles[i]], vertices[triangles[i + 2]] - vertices[triangles[i]]);
                Assert.Greater(Vector3.Dot(face, normals[triangles[i]]), 0f);
            }
        }

        [Test]
        public void InClearedBlock_InsideTheBlockOrOnItsRoad_TellsThemApart()
        {
            // Arrange
            var course = ScriptableObject.CreateInstance<CourseLayout>();
            _made.Add(course);
            course.ClearBlocks = new[] { new Vector2Int(6, 5) };
            Vector2 center = CityLayout.BlockCenter(6, 5);

            // Act & Assert: the lamps stand on the sidewalk, the parked cars on the road.
            Assert.IsTrue(CityDressing.InClearedBlock(course, center));
            Assert.IsTrue(CityDressing.InClearedBlock(course, center + new Vector2(14.2f, 8f)));
            Assert.IsFalse(CityDressing.InClearedBlock(course, center + new Vector2(16.1f, 0f)));
            Assert.IsFalse(CityDressing.InClearedBlock(course, CityLayout.BlockCenter(5, 5)));
            Assert.IsFalse(CityDressing.InClearedBlock(null, center));
        }

        [Test]
        public void OverlapsCourse_PieceAcrossAFence_IsInTheWay()
        {
            // Arrange
            var course = ScriptableObject.CreateInstance<CourseLayout>();
            var config = ScriptableObject.CreateInstance<GameConfig>();
            _made.Add(course);
            _made.Add(config);
            course.Fences = new[] { new StaticBlocker { Center = new Vector2(64f, 60f), HalfSize = new Vector2(0.5f, 36.5f), Height = 3f } };

            // Act & Assert
            Assert.IsTrue(CityDressing.OverlapsCourse(config, course, new Bounds(new Vector3(63.9f, 0.8f, 40f), new Vector3(1.5f, 1.5f, 3f))));
            Assert.IsFalse(CityDressing.OverlapsCourse(config, course, new Bounds(new Vector3(66f, 0.8f, 40f), new Vector3(1.5f, 1.5f, 3f))));
        }

        [Test]
        public void FindProblems_TreeOnABuildingLotInALaneAndInTheOpen_FindsTheFirstTwo()
        {
            // Arrange
            GameConfig config = AssetDatabase.LoadAssetAtPath<GameConfig>(ConfigPath);
            Assert.IsNotNull(config, "the balance asset is there: rebuild the project content first");
            BuildingPlacement lot = config.BuildLayout()[0];
            var root = new GameObject("TestDressing");
            _made.Add(root);
            AddTree(root.transform, new Vector3(lot.Position.x, 0.2f, lot.Position.y));
            AddTree(root.transform, new Vector3(CityLayout.Pitch * 0.5f, 0.2f, CityLayout.BlockCenter(0, 0).y));
            Vector2 open = OpenSpot(config);
            AddTree(root.transform, new Vector3(open.x, 0.2f, open.y));

            // Act
            List<CityDressing.Problem> problems = CityDressing.FindProblems(root.transform, config);

            // Assert
            Assert.AreEqual(2, problems.Count, string.Join("\n", problems.Select(problem => problem.Text)));
            StringAssert.Contains("building lot", problems[0].Text);
            StringAssert.Contains("traffic lanes", problems[1].Text);
        }

        [Test]
        public void BakedPrefab_AsItStands_HasNothingInTheWay()
        {
            // Arrange
            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(CityDressingBaker.PrefabPath);
            Assert.IsNotNull(prefab, "CityDressing.prefab is there: rebuild the project content first");

            // Act
            List<string> problems = CityDressingBaker.Check(prefab);

            // Assert
            Assert.IsEmpty(problems, string.Join("\n", problems));
        }

        [Test]
        public void BakedPrefab_EveryPiece_HasNoColliderAndALampMarkerOnEachLamp()
        {
            // Arrange
            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(CityDressingBaker.PrefabPath);
            Assert.IsNotNull(prefab);

            // Act
            int colliders = prefab.GetComponentsInChildren<Collider>(true).Length;
            int lamps = prefab.GetComponentsInChildren<LampMarker>(true).Length;
            int trees = prefab.GetComponentsInChildren<TreeMarker>(true).Length;

            // Assert
            Assert.AreEqual(0, colliders);
            Assert.Greater(lamps, 0);
            Assert.Greater(trees, 0);
            Assert.IsNotNull(prefab.GetComponent<CityDressing>().Config);
        }

        void AddTree(Transform parent, Vector3 at)
        {
            var tree = new MeshBuilder();
            CityDressingShapes.Tree(tree);
            Mesh mesh = tree.ToMesh("Tree");
            _made.Add(mesh);
            var piece = new GameObject("Tree");
            piece.transform.SetParent(parent, false);
            piece.transform.position = at;
            piece.AddComponent<MeshFilter>().sharedMesh = mesh;
            piece.AddComponent<MeshRenderer>();
        }

        /// <summary>The middle of a plaza block's ring of trees: no building, structure or lane there.</summary>
        static Vector2 OpenSpot(GameConfig config)
        {
            CityLayout city = config.City;
            for (int j = 0; j < CityLayout.BlocksPerSide; j++)
            {
                for (int i = 0; i < CityLayout.BlocksPerSide; i++)
                {
                    if (city.DistrictAt(i, j) == DistrictKind.Plaza)
                    {
                        float radians = 2f / 8f * Mathf.PI * 2f;
                        return CityLayout.BlockCenter(i, j) + (new Vector2(Mathf.Cos(radians), Mathf.Sin(radians)) * CityDressingPlan.PlazaTreeRadius);
                    }
                }
            }

            return Vector2.zero;
        }
    }
}
