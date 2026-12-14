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
    /// Story 128: a park's pond is a round model with a bank of stones and water of its own that moves, and no tree
    /// stands on a pond: not in the layout the code makes, and not in the dressing prefab, where the trees that
    /// stood on one were moved straight out to its edge.
    /// </summary>
    public sealed class ParkPondTests
    {
        const string ConfigPath = "Assets/Game/Data/GameConfig.asset";
        const string WaterShader = "SkylineSquabble/PondWater";
        const int CitySeed = 20261110;

        // What the layout takes from its random: one number for each side of a block that may have a parked car
        // and two more for the car, four for a residential block's two trees, and in a park two for each of sixteen
        // spots and one more for each tree that is planted.
        const int SidesOfABlock = 4;
        const int NumbersForACar = 2;
        const int NumbersForAHomesTrees = 4;
        const int SpotsInAPark = 16;
        const int NumbersForASpot = 2;

        // How near two lengths in metres count as the same.
        const float Near = 0.001f;

        // The model's bank reaches the radius the trees are kept clear of, to within this; and it is round to this share.
        const float BankShortBy = 0.3f;
        const float RoundWithin = 0.03f;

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

        /// <summary>A random that counts the numbers taken from it.</summary>
        sealed class CountingRandom : System.Random
        {
            public int Taken;

            public CountingRandom(int seed)
                : base(seed)
            {
            }

            protected override double Sample()
            {
                Taken++;
                return base.Sample();
            }
        }

        static Vector2 Flat(Vector3 position)
        {
            return new Vector2(position.x, position.z);
        }

        static float Reach(Mesh mesh)
        {
            return mesh.vertices.Max(vertex => new Vector2(vertex.x, vertex.z).magnitude);
        }

        /// <summary>The middle of a park that has a pond: one without the Ferris wheel.</summary>
        static Vector2 PondPark(CityLayout city)
        {
            for (int j = 0; j < CityLayout.BlocksPerSide; j++)
            {
                for (int i = 0; i < CityLayout.BlocksPerSide; i++)
                {
                    Vector2 center = CityLayout.BlockCenter(i, j);
                    if (city.DistrictAt(i, j) == DistrictKind.Park && (center - CityLayout.FerrisWheelCenter).sqrMagnitude > 1f)
                    {
                        return center;
                    }
                }
            }

            Assert.Fail("the city has a park without the wheel");
            return Vector2.zero;
        }

        GameObject Dressing()
        {
            var root = new GameObject("TestDressing");
            _made.Add(root);
            return root;
        }

        static PondMarker AddPond(Transform parent, Vector2 at)
        {
            var pond = new GameObject("Pond");
            pond.transform.SetParent(parent, false);
            pond.transform.position = new Vector3(at.x, 0.24f, at.y);
            return pond.AddComponent<PondMarker>();
        }

        static TreeMarker AddTree(Transform parent, string name, Vector2 at)
        {
            var tree = new GameObject(name);
            tree.transform.SetParent(parent, false);
            tree.transform.position = new Vector3(at.x, 0.2f, at.y);
            return tree.AddComponent<TreeMarker>();
        }

        [Test]
        public void OffThePond_ASpotClearOfThePond_StaysWhereItWas()
        {
            // Arrange
            var pond = new Vector2(30f, -12f);
            Vector2 spot = pond + new Vector2(0f, CityDressingShapes.PondKeepOut + 0.5f);

            // Act
            Vector2 stands = CityDressingShapes.OffThePond(spot, pond);

            // Assert
            Assert.AreEqual(spot, stands);
        }

        [Test]
        public void OffThePond_ASpotOnThePond_IsMovedStraightOutToJustClearOfIt()
        {
            // Arrange
            var pond = new Vector2(30f, -12f);
            Vector2 spot = pond + new Vector2(-1.5f, 2f);

            // Act
            Vector2 stands = CityDressingShapes.OffThePond(spot, pond);

            // Assert: as far out as the bank and the room a trunk needs, on the line from the pond's middle.
            Assert.AreEqual(CityDressingShapes.PondKeepOut, (stands - pond).magnitude, Near);
            Assert.AreEqual(0f, Vector2.Angle(spot - pond, stands - pond), 0.01f);
            Assert.Greater(CityDressingShapes.PondKeepOut, CityDressingShapes.PondOuterRadius, "clear of the bank");
        }

        [Test]
        public void OffThePond_ASpotAtThePondsMiddle_IsMovedOutToo()
        {
            // Arrange
            var pond = new Vector2(30f, -12f);

            // Act
            Vector2 stands = CityDressingShapes.OffThePond(pond, pond);

            // Assert
            Assert.AreEqual(CityDressingShapes.PondKeepOut, (stands - pond).magnitude, Near);
        }

        [Test]
        public void Plan_MatchCity_NoTreeStandsOnAPond()
        {
            // Arrange
            var city = new CityLayout(CitySeed);

            // Act
            CityDressingPlan plan = CityDressingPlan.Make(city, null, _ => false, new System.Random(CitySeed + 1));

            // Assert
            List<DressingPiece> ponds = plan.Pieces.Where(piece => piece.Kind == DressingKind.Pond).ToList();
            Assert.Greater(ponds.Count, 0, "the city has ponds");
            var onPond = new List<string>();
            foreach (DressingPiece tree in plan.Pieces.Where(piece => piece.Kind == DressingKind.Tree))
            {
                foreach (DressingPiece pond in ponds)
                {
                    float apart = (Flat(tree.Position) - Flat(pond.Position)).magnitude;
                    if (apart < CityDressingShapes.PondKeepOut - Near)
                    {
                        onPond.Add("a tree " + apart.ToString("F2") + " m from the middle of the pond in block " + pond.Block);
                    }
                }
            }

            Assert.IsEmpty(onPond, string.Join("\n", onPond));
        }

        [Test]
        public void Plan_MatchCity_AParkWithAPondKeepsItsSixteenTrees()
        {
            // Arrange
            var city = new CityLayout(CitySeed);

            // Act
            CityDressingPlan plan = CityDressingPlan.Make(city, null, _ => false, new System.Random(CitySeed + 1));

            // Assert: a tree on the pond is moved, not left out.
            foreach (DressingPiece pond in plan.Pieces.Where(piece => piece.Kind == DressingKind.Pond))
            {
                Assert.AreEqual(SpotsInAPark, plan.Pieces.Count(piece => piece.Kind == DressingKind.Tree && piece.Block == pond.Block), "block " + pond.Block);
            }
        }

        [Test]
        public void Plan_MatchCity_TakesNoRandomNumberMoreOrLessForMovingATree()
        {
            // Arrange
            var city = new CityLayout(CitySeed);
            var random = new CountingRandom(CitySeed + 1);

            // Act
            CityDressingPlan plan = CityDressingPlan.Make(city, null, _ => false, random);

            // Assert: the towers drawn after the plan take their colours from the same random, so the plan takes
            // exactly what its pieces account for.
            int expected = plan.Pieces.Count(piece => piece.Kind == DressingKind.ParkedCar) * NumbersForACar;
            for (int j = 0; j < CityLayout.BlocksPerSide; j++)
            {
                for (int i = 0; i < CityLayout.BlocksPerSide; i++)
                {
                    var block = new Vector2Int(i, j);
                    DistrictKind district = city.DistrictAt(i, j);
                    if (district == DistrictKind.Park)
                    {
                        expected += (SpotsInAPark * NumbersForASpot) + plan.Pieces.Count(piece => piece.Kind == DressingKind.Tree && piece.Block == block);
                    }
                    else
                    {
                        expected += SidesOfABlock + (district == DistrictKind.Residential ? NumbersForAHomesTrees : 0);
                    }
                }
            }

            Assert.AreEqual(expected, random.Taken);
        }

        [Test]
        public void Model_TheBank_IsRoundAndStaysInsideTheRadiusTheTreesKeepClearOf()
        {
            // Arrange & Act: loading it also checks its vertex colours, without which the toon shader draws it black.
            Mesh bank = PropModels.Load(PondModel.File, PondModel.BankPart);
            _made.Add(bank);
            float reach = Reach(bank);

            // Assert
            Assert.LessOrEqual(reach, CityDressingShapes.PondOuterRadius + Near, "no stone past the radius");
            Assert.Greater(reach, CityDressingShapes.PondOuterRadius - BankShortBy, "the radius is the model's, not a larger guess");
            Assert.AreEqual(1f, bank.bounds.size.x / bank.bounds.size.z, RoundWithin, "round");
        }

        [Test]
        public void Model_TheWater_LiesInsideTheBankBelowItsTop()
        {
            // Arrange & Act
            Mesh bank = PropModels.Load(PondModel.File, PondModel.BankPart);
            Mesh water = PropModels.Load(PondModel.File, PondModel.WaterPart);
            _made.Add(bank);
            _made.Add(water);

            // Assert
            Assert.Less(Reach(water), Reach(bank), "under the bank, never out of it");
            Assert.Less(water.bounds.max.y, bank.bounds.max.y, "below the stones and the reeds");
            Assert.Greater(water.bounds.max.y, 0f, "above the pivot, where the old flat pond lay");
        }

        [Test]
        public void PondPrefab_AsItStands_HasTheModelItsWaterAndItsMarker()
        {
            // Arrange
            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PondModel.PrefabPath);
            Assert.IsNotNull(prefab, PondModel.PrefabPath + " is there: rebuild the project content first");

            // Act
            MeshFilter bank = prefab.GetComponent<MeshFilter>();
            Transform water = prefab.transform.Find(PondModel.WaterChild);

            // Assert
            Assert.IsNotNull(prefab.GetComponent<PondMarker>(), "the pond is marked, so trees can be kept off it");
            Assert.IsNotNull(bank);
            Assert.AreEqual(PondModel.BankPart, bank.sharedMesh.name, "the bank is the model");
            Assert.IsTrue(bank.sharedMesh.isReadable, "the game merges the bank into its area's mesh at startup");
            Assert.AreEqual("Toon", prefab.GetComponent<MeshRenderer>().sharedMaterial.name, "merged with the outlined pieces, as the trees are");
            Assert.IsNotNull(water, "the water is a part of its own");
            Assert.AreEqual(PondModel.WaterPart, water.GetComponent<MeshFilter>().sharedMesh.name);
            Assert.AreEqual(WaterShader, water.GetComponent<MeshRenderer>().sharedMaterial.shader.name, "drawn by the shader that moves it");
        }

        [Test]
        public void FindProblems_ATreeOnAPondAndOneBesideIt_FindsTheFirst()
        {
            // Arrange
            GameConfig config = AssetDatabase.LoadAssetAtPath<GameConfig>(ConfigPath);
            Assert.IsNotNull(config, "the balance asset is there: rebuild the project content first");
            Vector2 park = PondPark(config.City);
            GameObject root = Dressing();
            AddPond(root.transform, park);
            AddTree(root.transform, "TreeOnThePond", park + new Vector2(2f, 1f));
            AddTree(root.transform, "TreeBesideIt", park + new Vector2(CityDressingShapes.PondKeepOut + 1f, 0f));

            // Act
            List<CityDressing.Problem> problems = CityDressing.FindProblems(root.transform, config);

            // Assert
            Assert.AreEqual(1, problems.Count, string.Join("\n", problems.Select(problem => problem.Text)));
            StringAssert.Contains("TreeOnThePond", problems[0].Text);
            StringAssert.Contains("pond", problems[0].Text);
        }

        [Test]
        public void MoveTreesOffPonds_ATreeOnAPondAndOneBesideIt_MovesOnlyTheFirstStraightOutAndOnlyOnce()
        {
            // Arrange
            var park = new Vector2(40f, 80f);
            GameObject root = Dressing();
            PondMarker pond = AddPond(root.transform, park);
            Vector2 from = park + new Vector2(-3f, 0f);
            TreeMarker onPond = AddTree(root.transform, "TreeOnThePond", from);
            Vector2 beside = park + new Vector2(0f, CityDressingShapes.PondKeepOut + 1f);
            TreeMarker clear = AddTree(root.transform, "TreeBesideIt", beside);
            float height = onPond.transform.position.y;

            // Act
            List<string> moved = CityDressing.MoveTreesOffPonds(root.transform);
            List<string> again = CityDressing.MoveTreesOffPonds(root.transform);

            // Assert
            Assert.AreEqual(1, moved.Count, string.Join("\n", moved));
            StringAssert.Contains("TreeOnThePond", moved[0]);
            Assert.AreEqual(pond.KeepOut, (onPond.Spot - park).magnitude, Near, "just clear of the pond");
            Assert.AreEqual(0f, Vector2.Angle(from - park, onPond.Spot - park), 0.01f, "straight out from the pond's middle");
            Assert.AreEqual(height, onPond.transform.position.y, "at the height it stood at");
            Assert.AreEqual(beside, clear.Spot, "a tree clear of the pond stays");
            Assert.IsEmpty(again, "a second pass finds nothing to move");
        }

        [Test]
        public void BakedPrefab_AsItStands_NoTreeStandsOnAPond()
        {
            // Arrange
            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(CityDressingBaker.PrefabPath);
            Assert.IsNotNull(prefab, "CityDressing.prefab is there: rebuild the project content first");
            GameObject copy = Object.Instantiate(prefab);
            _made.Add(copy);

            // Act
            PondMarker[] ponds = copy.GetComponentsInChildren<PondMarker>();
            var onPond = new List<string>();
            foreach (TreeMarker tree in copy.GetComponentsInChildren<TreeMarker>())
            {
                foreach (PondMarker pond in ponds)
                {
                    if (CityDressing.OnPond(tree.Spot, pond))
                    {
                        onPond.Add("'" + tree.name + "' at " + tree.Spot + ", " + (tree.Spot - pond.Spot).magnitude.ToString("F2") + " m from the middle of the pond at " + pond.Spot);
                    }
                }
            }

            // Assert
            Assert.Greater(ponds.Length, 0, "the dressing's ponds are marked");
            Assert.IsEmpty(onPond, onPond.Count + " trees stand on a pond:\n" + string.Join("\n", onPond));
        }
    }
}
