using System.Collections.Generic;
using NUnit.Framework;
using SkylineSquabble.AutoTest;
using UnityEngine;

namespace SkylineSquabble.Tests
{
    /// <summary>The search for surfaces that would z-fight (story 036): it must find them, and only them.</summary>
    public sealed class CoplanarFinderTests
    {
        const float SameGap = 0.001f;
        const float SmallestArea = 0.02f;
        const int Limit = 50;

        static readonly Color32 Red = new Color32(220, 40, 40, 255);
        static readonly Color32 Blue = new Color32(40, 60, 220, 255);

        /// <summary>A flat square facing up, as two triangles.</summary>
        static void AddFloor(CoplanarFinder finder, string owner, Vector2 middle, float size, float height, Color32 colour)
        {
            float half = size * 0.5f;
            var a = new Vector3(middle.x - half, height, middle.y - half);
            var b = new Vector3(middle.x - half, height, middle.y + half);
            var c = new Vector3(middle.x + half, height, middle.y + half);
            var d = new Vector3(middle.x + half, height, middle.y - half);
            finder.AddTriangle(owner, a, b, c, colour);
            finder.AddTriangle(owner, a, c, d, colour);
        }

        static float TotalArea(List<CoplanarFinder.Clash> clashes)
        {
            float area = 0f;
            foreach (CoplanarFinder.Clash clash in clashes)
            {
                area += clash.Area;
            }

            return area;
        }

        [Test]
        public void Find_TwoFloorsInOnePlaneOverlapping_ReportsTheSharedArea()
        {
            // Arrange: two 2 m squares, the second shifted by 1 m, so they share 1 m by 2 m.
            var finder = new CoplanarFinder();
            AddFloor(finder, "red", Vector2.zero, 2f, 0f, Red);
            AddFloor(finder, "blue", new Vector2(1f, 0f), 2f, 0f, Blue);

            // Act
            List<CoplanarFinder.Clash> clashes = finder.Find(SameGap, SmallestArea, Limit);

            // Assert
            Assert.IsNotEmpty(clashes);
            Assert.AreEqual(2f, TotalArea(clashes), 0.01f);
            Assert.IsFalse(clashes[0].SameColour);
            Assert.AreEqual(0f, clashes[0].Gap, 0.0001f);
            Assert.That(new[] { clashes[0].First, clashes[0].Second }, Is.EquivalentTo(new[] { "red", "blue" }));
        }

        [Test]
        public void Find_OneFloorAlone_ReportsNothing()
        {
            // Arrange: the two triangles of one square meet along their diagonal and share no area.
            var finder = new CoplanarFinder();
            AddFloor(finder, "red", Vector2.zero, 2f, 0f, Red);

            // Act
            List<CoplanarFinder.Clash> clashes = finder.Find(SameGap, SmallestArea, Limit);

            // Assert
            Assert.IsEmpty(clashes);
        }

        [Test]
        public void Find_FloorsSideBySide_ReportsNothing()
        {
            // Arrange: they touch along an edge only.
            var finder = new CoplanarFinder();
            AddFloor(finder, "red", Vector2.zero, 2f, 0f, Red);
            AddFloor(finder, "blue", new Vector2(2f, 0f), 2f, 0f, Blue);

            // Act
            List<CoplanarFinder.Clash> clashes = finder.Find(SameGap, SmallestArea, Limit);

            // Assert
            Assert.IsEmpty(clashes);
        }

        [Test]
        public void Find_FloorFiveCentimetresAboveAnother_IsNotTheSamePlane()
        {
            // Arrange: the gap the city leaves between its road and its paint.
            var finder = new CoplanarFinder();
            AddFloor(finder, "road", Vector2.zero, 2f, 0f, Red);
            AddFloor(finder, "paint", Vector2.zero, 1f, 0.05f, Blue);

            // Act
            List<CoplanarFinder.Clash> same = finder.Find(SameGap, SmallestArea, Limit);
            List<CoplanarFinder.Clash> within = finder.Find(0.06f, SmallestArea, Limit);

            // Assert
            Assert.IsEmpty(same);
            Assert.AreEqual(1f, TotalArea(within), 0.01f);
            Assert.AreEqual(0.05f, within[0].Gap, 0.001f);
        }

        [Test]
        public void Find_FloorAndCeilingInOnePlane_FaceOppositeWaysAndDoNotClash()
        {
            // Arrange: the top of one box and the underside of the one standing on it.
            var finder = new CoplanarFinder();
            AddFloor(finder, "top", Vector2.zero, 2f, 1f, Red);
            finder.AddTriangle("underside", new Vector3(-1f, 1f, -1f), new Vector3(1f, 1f, 1f), new Vector3(-1f, 1f, 1f), Blue);
            finder.AddTriangle("underside", new Vector3(-1f, 1f, -1f), new Vector3(1f, 1f, -1f), new Vector3(1f, 1f, 1f), Blue);

            // Act
            List<CoplanarFinder.Clash> clashes = finder.Find(SameGap, SmallestArea, Limit);

            // Assert
            Assert.IsEmpty(clashes);
        }

        [Test]
        public void Find_OverlapOfOneColour_IsMarkedAsNotVisible()
        {
            // Arrange
            var finder = new CoplanarFinder();
            AddFloor(finder, "first", Vector2.zero, 2f, 0f, Red);
            AddFloor(finder, "second", new Vector2(0.5f, 0.5f), 2f, 0f, Red);

            // Act
            List<CoplanarFinder.Clash> clashes = finder.Find(SameGap, SmallestArea, Limit);

            // Assert
            Assert.IsNotEmpty(clashes);
            Assert.IsTrue(clashes.TrueForAll(clash => clash.SameColour));
        }

        [Test]
        public void Find_LeavingOutOneColourOverlaps_StillFindsTheVisibleOneBehindThem()
        {
            // Arrange: more same-coloured overlaps than the limit, and one that can be seen.
            var finder = new CoplanarFinder();
            for (int i = 0; i < 12; i++)
            {
                AddFloor(finder, "red" + i, new Vector2(i * 0.1f, 0f), 2f, 0f, Red);
            }

            AddFloor(finder, "blue", new Vector2(40f, 0f), 2f, 0f, Blue);
            AddFloor(finder, "red far", new Vector2(41f, 0f), 2f, 0f, Red);

            // Act
            List<CoplanarFinder.Clash> all = finder.Find(SameGap, SmallestArea, 5, true);
            List<CoplanarFinder.Clash> visible = finder.Find(SameGap, SmallestArea, 5, false);

            // Assert
            Assert.AreEqual(5, all.Count, "listed together, the one-colour overlaps use up the limit");
            Assert.IsNotEmpty(visible);
            Assert.IsTrue(visible.TrueForAll(clash => !clash.SameColour));
            Assert.AreEqual(2f, TotalArea(visible), 0.01f);
            Assert.Greater(finder.SameColourPassedOver, 5);
        }

        [Test]
        public void Find_SlopedSurfacesInOnePlane_AreFoundToo()
        {
            // Arrange: two triangles on the same slope, one inside the other.
            var finder = new CoplanarFinder();
            finder.AddTriangle("large", new Vector3(0f, 0f, 0f), new Vector3(0f, 4f, 4f), new Vector3(4f, 0f, 0f), Red);
            finder.AddTriangle("small", new Vector3(0.5f, 0.5f, 0.5f), new Vector3(0.5f, 2f, 2f), new Vector3(2f, 0.5f, 0.5f), Blue);

            // Act
            List<CoplanarFinder.Clash> clashes = finder.Find(SameGap, SmallestArea, Limit);

            // Assert
            Assert.AreEqual(1, clashes.Count);
            Assert.Greater(clashes[0].Area, 1f);
        }

        [Test]
        public void Find_ManyOverlaps_StopsAtTheLimit()
        {
            // Arrange
            var finder = new CoplanarFinder();
            for (int i = 0; i < 20; i++)
            {
                AddFloor(finder, "floor" + i, new Vector2(i * 0.1f, 0f), 2f, 0f, i % 2 == 0 ? Red : Blue);
            }

            // Act
            List<CoplanarFinder.Clash> clashes = finder.Find(SameGap, SmallestArea, 5);

            // Assert
            Assert.AreEqual(5, clashes.Count);
        }
    }
}
