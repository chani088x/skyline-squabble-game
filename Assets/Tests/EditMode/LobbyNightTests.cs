using System.Collections.Generic;
using NUnit.Framework;
using SkylineSquabble.Presentation;
using UnityEngine;

namespace SkylineSquabble.Tests
{
    /// <summary>
    /// Story 060 (the user, 2026-11-30: the lobby's signs and lamps lit in the evening): the bulbs round the
    /// signs take turns, stand round the board, and the lamp heads are found from the street's vertices.
    /// </summary>
    public sealed class LobbyNightTests
    {
        const float Rest = 0.3f;

        [Test]
        public void ChaseLevel_OneGroupAtATime_IsTheBrightOne()
        {
            // Arrange
            const int Groups = 3;

            // Act
            var bright = new int[Groups];
            for (int step = 0; step < 6; step++)
            {
                for (int group = 0; group < Groups; group++)
                {
                    if (LobbyNight.ChaseLevel(group, Groups, step + 0.5f, false, Rest) == 1f)
                    {
                        bright[group]++;
                    }
                }
            }

            // Assert: over six steps each group was the bright one twice.
            Assert.AreEqual(new[] { 2, 2, 2 }, bright);
        }

        [Test]
        public void ChaseLevel_NotTheBrightOne_StaysAtRest()
        {
            // Arrange
            const float Step = 0.5f;

            // Act
            float second = LobbyNight.ChaseLevel(1, 3, Step, false, Rest);
            float third = LobbyNight.ChaseLevel(2, 3, Step, false, Rest);

            // Assert
            Assert.AreEqual(Rest, second);
            Assert.AreEqual(Rest, third);
        }

        [Test]
        public void ChaseLevel_ReducedMotion_AllGroupsSteadyAndLit()
        {
            // Arrange
            const bool Steady = true;

            // Act
            float[] levels = { LobbyNight.ChaseLevel(0, 3, 1.5f, Steady, Rest), LobbyNight.ChaseLevel(1, 3, 1.5f, Steady, Rest), LobbyNight.ChaseLevel(2, 3, 7.2f, Steady, Rest) };

            // Assert
            Assert.AreEqual(new[] { 1f, 1f, 1f }, levels);
        }

        [Test]
        public void BulbPlaces_Board_HasACornerBulbAtEachCornerAndNoGapWiderThanTheSpacing()
        {
            // Arrange
            const float Width = 4f;
            const float Height = 1.5f;
            const float Spacing = 0.6f;

            // Act
            List<Vector2> places = LobbyNight.BulbPlaces(Width, Height, Spacing);

            // Assert
            foreach (Vector2 corner in new[] { new Vector2(-2f, -0.75f), new Vector2(-2f, 0.75f), new Vector2(2f, 0.75f), new Vector2(2f, -0.75f) })
            {
                Assert.IsTrue(places.Exists(p => (p - corner).sqrMagnitude < 0.0001f), "a bulb at " + corner);
            }

            for (int i = 0; i < places.Count; i++)
            {
                float gap = Vector2.Distance(places[i], places[(i + 1) % places.Count]);
                Assert.LessOrEqual(gap, Spacing + 0.0001f, "gap after bulb " + i);
            }
        }

        [Test]
        public void BulbPlaces_EveryBulb_StandsOnTheBoardsEdge()
        {
            // Arrange
            const float Width = 3f;
            const float Height = 2f;

            // Act
            List<Vector2> places = LobbyNight.BulbPlaces(Width, Height, 0.5f);

            // Assert
            foreach (Vector2 place in places)
            {
                bool onSide = Mathf.Abs(Mathf.Abs(place.x) - (Width * 0.5f)) < 0.0001f || Mathf.Abs(Mathf.Abs(place.y) - (Height * 0.5f)) < 0.0001f;
                Assert.IsTrue(onSide, place + " is on the edge");
            }
        }

        [Test]
        public void BulbPlaces_NoBoard_NoBulbs()
        {
            // Arrange, Act
            List<Vector2> places = LobbyNight.BulbPlaces(0f, 1f, 0.5f);

            // Assert
            Assert.AreEqual(0, places.Count);
        }

        [Test]
        public void Clumps_TwoLampHeads_FindsEachHeadsMiddle()
        {
            // Arrange: the vertices of two small balls, ten metres apart.
            var points = new List<Vector3>();
            foreach (Vector3 middle in new[] { new Vector3(0f, 5.4f, 0f), new Vector3(10f, 5.4f, 0f) })
            {
                points.Add(middle + new Vector3(0.4f, 0f, 0f));
                points.Add(middle + new Vector3(-0.4f, 0f, 0f));
                points.Add(middle + new Vector3(0f, 0.4f, 0f));
                points.Add(middle + new Vector3(0f, -0.4f, 0f));
            }

            // Act
            List<Vector3> heads = LobbyNight.Clumps(points, 1.2f);

            // Assert
            Assert.AreEqual(2, heads.Count);
            Assert.Less(Vector3.Distance(heads[0], new Vector3(0f, 5.4f, 0f)), 0.001f);
            Assert.Less(Vector3.Distance(heads[1], new Vector3(10f, 5.4f, 0f)), 0.001f);
        }
    }
}
