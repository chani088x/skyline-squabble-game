using System.Collections.Generic;
using NUnit.Framework;
using SkylineSquabble.EditorTools;
using SkylineSquabble.Presentation;
using UnityEngine;

namespace SkylineSquabble.Tests
{
    /// <summary>
    /// Story 092 step 3: the driving car, the harbour container and the plaza fountain are Blender models
    /// (tools/blender/city_street.py). The car keeps inside its collider with its head lamps in front and its body
    /// white for each car's tint; the container fills one place of a stack, its walls white for the game to paint,
    /// its doors in front; the fountain stands inside its blocker with water in its basin.
    /// </summary>
    public sealed class CityStreetModelTests
    {
        const string File = "CityStreet";
        const float SizeTolerance = 0.02f;

        // TrafficSystem.Spawn's collider: 1.6 x 1.3 x 3.1 m from 0.05 m up. The wheels stand on the ground under it.
        const float CarHalfWidth = 0.8f;
        const float CarTop = 1.35f;
        const float CarHalfLength = 1.55f;

        // The lamps are on the car's ends: from this far out along it.
        const float LampFrom = 1.4f;

        // The fountain's blocker reaches 5 m from its middle (CityLayout plaza).
        const float FountainReach = 5f;

        // White walls, as the game finds them to paint (MeshBuilder.Source.WithWhitePainted).
        const byte White = 250;

        // city_street.py: METAL (the container doors' locking bars), WATER.
        static readonly Color32 Metal = new Color32(0x7A, 0x80, 0x99, 0xFF);
        static readonly Color32 Water = new Color32(0x7C, 0xCB, 0xF2, 0xFF);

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

        static bool IsWhite(Color32 colour)
        {
            return colour.r >= White && colour.g >= White && colour.b >= White && colour.a == 255;
        }

        static bool Same(Color32 one, Color32 other)
        {
            return one.r == other.r && one.g == other.g && one.b == other.b && one.a == other.a;
        }

        [Test]
        public void Car_StaysInsideItsColliderOnTheGround()
        {
            // Arrange
            Mesh car = Load("Street_Car");

            // Act
            Bounds box = car.bounds;

            // Assert
            Assert.AreEqual(0f, box.min.y, SizeTolerance, "the wheels stand on the ground");
            Assert.LessOrEqual(box.max.y, CarTop + SizeTolerance, "no higher than the collider");
            Assert.LessOrEqual(Mathf.Max(box.max.x, -box.min.x), CarHalfWidth + SizeTolerance, "no wider than the collider");
            Assert.LessOrEqual(Mathf.Max(box.max.z, -box.min.z), CarHalfLength + SizeTolerance, "no longer than the collider");
            Assert.Greater(box.size.z, box.size.x, "longer than wide, along z as the traffic drives it");
        }

        [Test]
        public void Car_LightsHeadLampsInFrontAndRedTailLampsBehindAtNight()
        {
            // Arrange
            Mesh car = Load("Street_Car");
            Vector3[] vertices = car.vertices;
            Color32[] colours = car.colors32;
            int front = 0;
            int back = 0;
            int elsewhere = 0;

            // Act
            for (int i = 0; i < vertices.Length; i++)
            {
                if (colours[i].a != 0)
                {
                    continue;
                }

                bool red = colours[i].r > 200 && colours[i].g < 120;
                if (vertices[i].z > LampFrom && !red)
                {
                    front++;
                }
                else if (vertices[i].z < -LampFrom && red)
                {
                    back++;
                }
                else
                {
                    elsewhere++;
                }
            }

            // Assert
            Assert.Greater(front, 0, "pale head lamps glow in front (+z)");
            Assert.Greater(back, 0, "red tail lamps glow behind");
            Assert.AreEqual(0, elsewhere, "nothing else glows");
        }

        [Test]
        public void Car_BodyIsWhiteForEachCarsTint()
        {
            // Arrange
            Mesh car = Load("Street_Car");

            // Act: by surface, not by corners (the round body shares its corners, the flat parts do not).
            float white = WhiteShareOfSurface(car);

            // Assert: the body and the cabin are most of the car's surface.
            Assert.Greater(white, 0.5f, "the body is white for the car's tint: " + white.ToString("P0") + " of its surface");
        }

        /// <summary>How much of a mesh's surface is white.</summary>
        static float WhiteShareOfSurface(Mesh mesh)
        {
            Vector3[] vertices = mesh.vertices;
            Color32[] colours = mesh.colors32;
            int[] triangles = mesh.triangles;
            float white = 0f;
            float all = 0f;
            for (int i = 0; i + 2 < triangles.Length; i += 3)
            {
                int a = triangles[i];
                int b = triangles[i + 1];
                int c = triangles[i + 2];
                float area = Vector3.Cross(vertices[b] - vertices[a], vertices[c] - vertices[a]).magnitude * 0.5f;
                all += area;
                white += IsWhite(colours[a]) && IsWhite(colours[b]) && IsWhite(colours[c]) ? area : 0f;
            }

            return all > 0f ? white / all : 0f;
        }

        [Test]
        public void Container_FillsOnePlaceOfAStackWithItsDoorsInFront()
        {
            // Arrange
            Mesh container = Load("Street_Container");
            Vector3 size = CityRuntime.ContainerModelSize;
            Vector3[] vertices = container.vertices;
            Color32[] colours = container.colors32;
            int bars = 0;
            int barsBehind = 0;

            // Act
            Bounds box = container.bounds;
            for (int i = 0; i < vertices.Length; i++)
            {
                if (Same(colours[i], Metal))
                {
                    bars++;
                    barsBehind += vertices[i].z < size.z * 0.4f ? 1 : 0;
                }
            }

            // Assert
            Assert.AreEqual(0f, box.min.y, SizeTolerance, "it stands on its bottom");
            Assert.AreEqual(size.y, box.max.y, SizeTolerance, "it is as high as a layer of the stack");
            Assert.AreEqual(size.x, box.size.x, SizeTolerance, "it is as wide as its place");
            Assert.AreEqual(size.z, box.size.z, SizeTolerance, "it is as deep as the stack");
            Assert.AreEqual(0f, box.center.x, SizeTolerance, "it is centred across its pivot");
            Assert.AreEqual(0f, box.center.z, SizeTolerance, "it is centred along its pivot");
            Assert.Greater(WhiteShareOfSurface(container), 0.5f, "its walls are white for the game to paint");
            Assert.Greater(bars, 0, "its doors have locking bars");
            Assert.AreEqual(0, barsBehind, "the doors are on its front end (+z)");
        }

        [Test]
        public void Fountain_StandsInsideItsBlockerWithWaterInItsBasin()
        {
            // Arrange
            Mesh fountain = Load("Street_Fountain");
            int water = 0;

            // Act
            Bounds box = fountain.bounds;
            foreach (Color32 colour in fountain.colors32)
            {
                water += Same(colour, Water) ? 1 : 0;
            }

            // Assert
            Assert.AreEqual(0f, box.min.y, SizeTolerance, "it stands on the ground");
            Assert.LessOrEqual(Mathf.Max(box.max.x, -box.min.x, box.max.z, -box.min.z), FountainReach + SizeTolerance, "it keeps inside its blocker");
            Assert.Greater(box.max.y, 3f, "it stands above the blocker's 3 m, its jet on top");
            Assert.Greater(water, 0, "it has water");
            Assert.IsFalse(System.Array.Exists(fountain.colors32, IsWhite), "nothing of it is white: the game does not paint it");
        }
    }
}
