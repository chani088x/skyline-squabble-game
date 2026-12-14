using NUnit.Framework;
using SkylineSquabble.EditorTools;
using SkylineSquabble.Presentation;
using UnityEngine;

namespace SkylineSquabble.Tests
{
    /// <summary>
    /// The podium the home screen's monster stands on, modelled in Blender (story 049,
    /// <c>tools/blender/podium.py</c>): it comes in upright with its top where the monster's feet are,
    /// and only its body and foot are marked to take the chosen monster's colour.
    /// </summary>
    public sealed class PodiumModelTests
    {
        static readonly Color32 Cream = new Color32(0xFB, 0xF8, 0xF3, 0xFF);
        static readonly Color32 Lilac = new Color32(0xE4, 0xDC, 0xEF, 0xFF);
        static readonly Color32 Star = new Color32(0xFF, 0xFF, 0xFF, 0xFF);

        Mesh _mesh;

        [SetUp]
        public void LoadPodium()
        {
            _mesh = PodiumModel.Load();
        }

        [TearDown]
        public void DropPodium()
        {
            Object.DestroyImmediate(_mesh);
        }

        [Test]
        public void Load_Exported_StandsUprightUnderTheOrigin()
        {
            // Arrange: done in SetUp.
            Bounds bounds = _mesh.bounds;

            // Act: nothing to do; the import is what is checked.

            // Assert: the top at the feet, the foot 1.4 m down, round about the y axis.
            Assert.AreEqual(0f, bounds.max.y, 0.02f, "top");
            Assert.AreEqual(-1.4f, bounds.min.y, 0.02f, "foot");
            Assert.AreEqual(2.68f, bounds.extents.x, 0.03f, "radius across");
            Assert.AreEqual(2.68f, bounds.extents.z, 0.03f, "radius front to back");
            Assert.AreEqual(0f, bounds.center.x, 0.02f);
            Assert.AreEqual(0f, bounds.center.z, 0.02f);
        }

        [Test]
        public void Load_Exported_OnlyBodyAndFootTakeTheChosenColour()
        {
            // Arrange
            Color32[] colours = _mesh.colors32;
            var marks = new System.Collections.Generic.List<Vector2>();
            _mesh.GetUVs(2, marks);
            int marked = 0;

            // Act
            for (int i = 0; i < colours.Length; i++)
            {
                bool tint = marks[i].x > 0.5f;
                marked += tint ? 1 : 0;

                // Assert: the top, its ring and the stars keep their colours.
                if (Same(colours[i], Cream) || Same(colours[i], Lilac) || Same(colours[i], Star))
                {
                    Assert.IsFalse(tint, "vertex " + i + " is the top or a star, which keep their colour");
                }
                else
                {
                    Assert.IsTrue(tint, "vertex " + i + " (" + colours[i] + ") is the body or foot, which take the colour");
                }
            }

            Assert.Greater(marked, 0);
            Assert.AreEqual(colours.Length, _mesh.vertexCount);
        }

        [Test]
        public void Load_Exported_CarriesOutlineNormals()
        {
            // Arrange
            var outline = new System.Collections.Generic.List<Vector3>();

            // Act
            _mesh.GetUVs(1, outline);

            // Assert: the toon shader's outline pass reads them.
            Assert.AreEqual(_mesh.vertexCount, outline.Count);
        }

        [Test]
        public void TintColours_MatchThePaintTheGameTurns()
        {
            Assert.AreEqual(PreviewCamera.PodiumBodyPaint, PodiumModel.TintColours[0]);
            Assert.AreEqual(PreviewCamera.PodiumFootPaint, PodiumModel.TintColours[1]);
        }

        static bool Same(Color32 a, Color32 b)
        {
            return Mathf.Abs(a.r - b.r) <= 6 && Mathf.Abs(a.g - b.g) <= 6 && Mathf.Abs(a.b - b.b) <= 6;
        }
    }
}
