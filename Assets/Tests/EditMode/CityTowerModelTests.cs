using System.Collections.Generic;
using NUnit.Framework;
using SkylineSquabble.EditorTools;
using SkylineSquabble.Presentation;
using UnityEngine;

namespace SkylineSquabble.Tests
{
    /// <summary>
    /// Story 092 step 2: the pieces the downtown towers are stacked from are Blender models
    /// (tools/blender/city_towers.py), each with a far-away model. They stand on the ground at the footprint's middle,
    /// are as high as <see cref="TowerStack"/> stacks them and as wide as their tier; their walls are white for the
    /// game to paint; the storeys light windows at night, near and far, each look its own; the far-away models are
    /// the cheaper ones.
    /// </summary>
    public sealed class CityTowerModelTests
    {
        const string File = "CityTowers";
        const string Far = "_LOD1";

        // How far out of a tier's wall a piece may reach: windows (0.12 m), the lobby's door in front of its glass
        // (0.24 m) and canopy over the street (1.4 m), a ledge (0.4 m).
        const float WindowDepth = 0.13f;
        const float CanopyReach = 1.45f;
        const float LedgeOut = 0.4f;
        const float SizeTolerance = 0.02f;
        const float OffMiddle = 0.05f;

        // The roof's machine room is 3.2 m across and 1.4 m high; its mast's light tops out at 8.05 m.
        const float RoofHalf = 1.6f;
        const float RoofTop = 8.05f;

        // White walls (city_towers.py WALL), as the game finds them to paint (MeshBuilder.Source.WithWhitePainted).
        const byte White = 250;

        readonly List<Object> _made = new List<Object>();

        [TearDown]
        public void DestroyCopies()
        {
            foreach (Object made in _made)
            {
                Object.DestroyImmediate(made);
            }

            _made.Clear();
        }

        Mesh Load(string piece)
        {
            Mesh mesh = PropModels.Load(File, piece);
            _made.Add(mesh);
            return mesh;
        }

        static IEnumerable<string> Storeys()
        {
            for (int tier = 0; tier < TowerStack.MaxTiers; tier++)
            {
                for (int look = 0; look < TowerStack.StoreyLooks; look++)
                {
                    yield return "Tower_" + tier + "_Storey_" + look;
                }
            }
        }

        static IEnumerable<string> Pieces()
        {
            yield return "Tower_Lobby";
            yield return "Tower_Roof";
            foreach (string storey in Storeys())
            {
                yield return storey;
            }

            for (int tier = 0; tier < TowerStack.MaxTiers; tier++)
            {
                yield return "Tower_" + tier + "_Band";
                yield return "Tower_" + tier + "_Cap";
            }
        }

        static int TierOf(string piece)
        {
            return piece[6] - '0';
        }

        /// <summary>How high a piece is modelled, and how far it may reach from the middle, at most and at least.</summary>
        static (float Height, float Reach, float Wall) SizeOf(string piece)
        {
            if (piece == "Tower_Lobby")
            {
                return (TowerStack.LobbyHeight, TowerStack.ModelHalf + CanopyReach, TowerStack.ModelHalf);
            }

            if (piece == "Tower_Roof")
            {
                return (RoofTop, RoofHalf, RoofHalf);
            }

            float half = TowerStack.TierHalf(TierOf(piece));
            if (piece.EndsWith("_Cap"))
            {
                return (TowerStack.CapHeight, half + LedgeOut, half + LedgeOut);
            }

            return piece.EndsWith("_Band") ? (1f, half, half) : (TowerStack.StoreyHeight, half + WindowDepth, half);
        }

        static int Count(Mesh mesh, System.Predicate<Color32> which)
        {
            int count = 0;
            foreach (Color32 colour in mesh.colors32)
            {
                count += which(colour) ? 1 : 0;
            }

            return count;
        }

        static bool IsWall(Color32 colour)
        {
            return colour.r >= White && colour.g >= White && colour.b >= White && colour.a == 255;
        }

        static bool Glows(Color32 colour)
        {
            return colour.a == 0;
        }

        [Test]
        public void EveryPiece_StandsOnTheGroundAsHighAndWideAsItsPlaceInTheTower()
        {
            foreach (string piece in Pieces())
            {
                foreach (bool far in new[] { false, true })
                {
                    // Arrange
                    Mesh mesh = Load(piece + (far ? Far : string.Empty));
                    (float height, float reach, float wall) = SizeOf(piece);

                    // Act
                    Bounds box = mesh.bounds;
                    float across = Mathf.Max(box.max.x, -box.min.x, box.max.z, -box.min.z);

                    // Assert
                    Assert.AreEqual(0f, box.min.y, SizeTolerance, mesh.name + " stands on its bottom");
                    Assert.AreEqual(height, box.max.y, SizeTolerance, mesh.name + " is as high as the tower stacks it");
                    Assert.Less(Mathf.Abs(box.center.x), OffMiddle, mesh.name + " is centred across");
                    Assert.Less(Mathf.Abs(box.center.z), OffMiddle, mesh.name + " is centred along");
                    Assert.LessOrEqual(across, reach + SizeTolerance, mesh.name + " reaches no further than its tier allows");
                    Assert.GreaterOrEqual(across, wall - SizeTolerance, mesh.name + " is as wide as its tier");
                }
            }
        }

        [Test]
        public void Walls_AreWhiteForTheGameToPaint()
        {
            foreach (string piece in Pieces())
            {
                foreach (bool far in new[] { false, true })
                {
                    // Arrange
                    Mesh mesh = Load(piece + (far ? Far : string.Empty));
                    bool walled = !piece.EndsWith("_Cap") && piece != "Tower_Roof";

                    // Act
                    int white = Count(mesh, IsWall);

                    // Assert: the walls are white; the ledges and the roof keep their own colours.
                    Assert.AreEqual(walled, white > 0, mesh.name + (walled ? " has white walls" : " has nothing white to paint"));
                }
            }
        }

        [Test]
        public void Storeys_LightTheirWindowsAtNightNearAndFarEachLookItsOwn()
        {
            for (int tier = 0; tier < TowerStack.MaxTiers; tier++)
            {
                for (int look = 0; look < TowerStack.StoreyLooks; look++)
                {
                    // Arrange
                    string storey = "Tower_" + tier + "_Storey_" + look;
                    Mesh near = Load(storey);
                    Mesh far = Load(storey + Far);

                    // Act: a lit window is a glowing face of 4 corners far away, of 5 faces near.
                    int nearGlowing = Count(near, Glows);
                    int farGlowing = Count(far, Glows);

                    // Assert
                    Assert.Greater(farGlowing, 0, far.name + " has windows lit at night");
                    Assert.AreEqual(0, farGlowing % 4, far.name + "'s lit windows are flat quads");
                    Assert.AreEqual(nearGlowing / 20, farGlowing / 4, storey + " lights the same windows near and far");
                    for (int other = 0; other < look; other++)
                    {
                        Assert.IsFalse(SameLitWindows(Load("Tower_" + tier + "_Storey_" + other + Far), far), storey + " lights other windows than look " + other);
                    }
                }
            }
        }

        /// <summary>True when two far-away storeys light windows in the same places.</summary>
        static bool SameLitWindows(Mesh one, Mesh other)
        {
            var places = new HashSet<Vector3Int>();
            foreach (Mesh mesh in new[] { one, other })
            {
                Vector3[] vertices = mesh.vertices;
                Color32[] colours = mesh.colors32;
                for (int i = 0; i < vertices.Length; i++)
                {
                    if (Glows(colours[i]))
                    {
                        Vector3Int place = Vector3Int.RoundToInt(vertices[i] * 10f);
                        if (mesh == one)
                        {
                            places.Add(place);
                        }
                        else if (!places.Contains(place))
                        {
                            return false;
                        }
                    }
                }
            }

            return Count(one, Glows) == Count(other, Glows);
        }

        [Test]
        public void FarAwayModels_AreCheaper()
        {
            foreach (string piece in Pieces())
            {
                // Arrange
                Mesh near = Load(piece);
                Mesh far = Load(piece + Far);

                // Act
                int nearTriangles = near.triangles.Length / 3;
                int farTriangles = far.triangles.Length / 3;

                // Assert
                Assert.Less(farTriangles, nearTriangles, far.name + " has fewer triangles than " + near.name);
            }
        }

        [Test]
        public void MastLight_GlowsAtNightNearAndFar()
        {
            foreach (bool far in new[] { false, true })
            {
                // Arrange
                Mesh roof = Load("Tower_Roof" + (far ? Far : string.Empty));

                // Act
                int glowing = Count(roof, Glows);

                // Assert
                Assert.Greater(glowing, 0, roof.name + "'s mast light glows at night");
            }
        }
    }
}
