using System.Collections.Generic;
using NUnit.Framework;
using SkylineSquabble.EditorTools;
using SkylineSquabble.Gameplay;
using UnityEngine;

namespace SkylineSquabble.Tests
{
    /// <summary>
    /// Story 092: the liftable buildings are Blender models (tools/blender/city_buildings.py), one per weight class
    /// and look, each with a far-away model. They stand on the ground at the middle of the collision box GameConfig
    /// gives their class, face +Z like the code-made ones did, and the far-away model is the cheaper one.
    /// </summary>
    public sealed class CityBuildingModelTests
    {
        const string File = "CityBuildings";
        const int Looks = 3;

        // How far a part may stand out of the collision box, as on the code-made buildings: roof eaves and awnings
        // out of the footprint (the code-made awnings reached 0.75 m, the sloping Blender ones 0.85 m), a roof tank
        // or mast over the top (they reached 1 m).
        const float Overhang = 0.9f;
        const float OverTheTop = 1.1f;

        // On the ground: the lowest point, and how far off the footprint's middle the model may sit.
        const float Ground = 0.01f;
        const float OffMiddle = 0.8f;

        // The door's colour (city_buildings.py DOOR, A9744F), the awning's white stripes (AWNING_WHITE), and how
        // close a vertex colour must be to count.
        static readonly Color32 DoorColour = new Color32(0xA9, 0x74, 0x4F, 0xFF);
        static readonly Color32 AwningWhite = new Color32(0xFF, 0xFF, 0xFF, 0xFF);
        const int ColourTolerance = 6;

        // The shops wear a striped awning over a shop window at their front instead of a door, as the code-made ones
        // did; the one-floor shop has no windows above it, so nothing of it lights up at night.
        static readonly string[] Shops = { "Building_Small_1", "Building_Medium_1" };
        const string OneFloorShop = "Building_Small_1";

        static readonly BuildingSize[] Sizes = { BuildingSize.Small, BuildingSize.Medium, BuildingSize.Large };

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

        Mesh Load(BuildingSize size, int look, bool far)
        {
            Mesh mesh = PropModels.Load(File, "Building_" + size + "_" + look + (far ? "_LOD1" : string.Empty));
            _made.Add(mesh);
            return mesh;
        }

        static BuildingSpec SpecOf(BuildingSize size)
        {
            GameConfig config = ScriptableObject.CreateInstance<GameConfig>();
            BuildingSpec spec = config.SpecOf(size);
            Object.DestroyImmediate(config);
            return spec;
        }

        static bool IsColour(Color32 colour, Color32 wanted)
        {
            return Mathf.Abs(colour.r - wanted.r) <= ColourTolerance
                && Mathf.Abs(colour.g - wanted.g) <= ColourTolerance
                && Mathf.Abs(colour.b - wanted.b) <= ColourTolerance;
        }

        static bool IsDoor(Color32 colour)
        {
            return IsColour(colour, DoorColour);
        }

        [Test]
        public void EveryModel_StandsOnTheGroundInItsCollisionBox()
        {
            foreach (BuildingSize size in Sizes)
            {
                BuildingSpec spec = SpecOf(size);
                for (int look = 0; look < Looks; look++)
                {
                    foreach (bool far in new[] { false, true })
                    {
                        // Arrange
                        Mesh mesh = Load(size, look, far);
                        string name = mesh.name;

                        // Act
                        Bounds box = mesh.bounds;

                        // Assert
                        Assert.AreEqual(0f, box.min.y, Ground, name + " stands on the ground");
                        Assert.Less(Mathf.Abs(box.center.x), OffMiddle, name + " is centred across its footprint");
                        Assert.Less(Mathf.Abs(box.center.z), OffMiddle, name + " is centred along its footprint");
                        float reach = spec.FootprintHalfSize + Overhang;
                        Assert.LessOrEqual(Mathf.Max(box.max.x, -box.min.x), reach, name + " fits its footprint across");
                        Assert.LessOrEqual(Mathf.Max(box.max.z, -box.min.z), reach, name + " fits its footprint along");
                        Assert.LessOrEqual(box.max.y, spec.Height + OverTheTop, name + " is no taller than its box");
                        Assert.Greater(box.max.y, spec.Height * 0.8f, name + " fills its box's height");
                    }
                }
            }
        }

        [Test]
        public void EveryBuilding_FacesForwardWithItsDoorOrShopFront()
        {
            foreach (BuildingSize size in Sizes)
            {
                for (int look = 0; look < Looks; look++)
                {
                    // Arrange
                    Mesh mesh = Load(size, look, false);
                    bool shop = System.Array.IndexOf(Shops, mesh.name) >= 0;
                    Color32 front = shop ? AwningWhite : DoorColour;
                    string part = shop ? "awning" : "door";
                    Vector3[] vertices = mesh.vertices;
                    Color32[] colours = mesh.colors32;

                    // Act
                    int found = 0;
                    float sum = 0f;
                    for (int i = 0; i < vertices.Length; i++)
                    {
                        if (IsColour(colours[i], front))
                        {
                            found++;
                            sum += vertices[i].z;
                        }
                    }

                    // Assert
                    Assert.Greater(found, 0, mesh.name + " has its " + part);
                    Assert.Greater(sum / found, 0f, mesh.name + "'s " + part + " is on its front (+Z)");
                }
            }
        }

        [Test]
        public void FarAwayModel_IsCheaperAndHasNoDoorOrLitWindows()
        {
            foreach (BuildingSize size in Sizes)
            {
                for (int look = 0; look < Looks; look++)
                {
                    // Arrange
                    Mesh near = Load(size, look, false);
                    Mesh far = Load(size, look, true);

                    // Act
                    int nearTriangles = near.triangles.Length / 3;
                    int farTriangles = far.triangles.Length / 3;
                    bool nearGlows = System.Array.Exists(near.colors32, colour => colour.a == 0);
                    bool farGlows = System.Array.Exists(far.colors32, colour => colour.a == 0);
                    bool farDoor = System.Array.Exists(far.colors32, IsDoor);

                    // Assert
                    Assert.Less(farTriangles, nearTriangles, far.name + " has fewer triangles than " + near.name);
                    Assert.AreEqual(near.name != OneFloorShop, nearGlows, near.name + (near.name != OneFloorShop ? " has windows lit at night" : " has no windows to light"));
                    Assert.IsFalse(farGlows, far.name + " has no lit windows");
                    Assert.IsFalse(farDoor, far.name + " has no door");
                }
            }
        }
    }
}
