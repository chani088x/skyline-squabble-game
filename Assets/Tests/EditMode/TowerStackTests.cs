using System.Collections.Generic;
using NUnit.Framework;
using SkylineSquabble.Presentation;
using UnityEngine;

namespace SkylineSquabble.Tests
{
    /// <summary>
    /// Story 092 step 2: a downtown tower is stacked from Blender pieces (<see cref="TowerStack"/>). The pieces fill
    /// the tower to its height with whole storeys, each tier on the ledge of the one below, the lobby at the foot and
    /// the roof on top; and the stacking takes exactly the random numbers the code-made windows took, so the city
    /// drawn after the towers is the same.
    /// </summary>
    public sealed class TowerStackTests
    {
        // Towers as CityLayout.FillDowntown lays them out: half-sizes from 6 to 7.5 m, heights from 40 to 85 m,
        // variants 0 to 2 (one to three tiers). The exact numbers are the point: both ends and a few between.
        static readonly float[] Heights = { 40f, 47.3f, 58.91f, 66.6f, 73.05f, 85f };
        static readonly float[] Halves = { 6f, 6.37f, 7.02f, 7.5f };
        static readonly byte[] Variants = { 0, 1, 2 };
        const int Seed = 92;
        const float Tolerance = 0.001f;

        /// <summary>
        /// The random numbers the code-made tower took for its windows (CityRuntime.AddSkyscraper and AddWindowGrid
        /// before story 092 step 2), the windows themselves left out: the contract the stacking keeps.
        /// </summary>
        static void CodeMadeWindowDraws(float height, byte variant, Vector2 halfSize, System.Random random)
        {
            int tiers = 1 + variant;
            float bottom = 0f;
            float remaining = height;
            Vector2 half = halfSize;
            for (int tier = 0; tier < tiers; tier++)
            {
                float tierHeight = tier == tiers - 1 ? remaining : remaining * 0.62f;
                float from = bottom + 2.2f;
                float to = bottom + tierHeight - 1f;
                for (float y = from; y < to; y += 2.8f)
                {
                    for (float x = -half.x + 1.4f; x <= half.x - 1.2f; x += 2.5f)
                    {
                        random.NextDouble();
                    }

                    for (float z = -half.y + 1.4f; z <= half.y - 1.2f; z += 2.5f)
                    {
                        random.NextDouble();
                    }
                }

                bottom += tierHeight;
                remaining -= tierHeight;
                half *= 0.72f;
            }
        }

        static IEnumerable<(float Height, byte Variant, Vector2 Half)> Towers()
        {
            foreach (float height in Heights)
            {
                foreach (byte variant in Variants)
                {
                    foreach (float half in Halves)
                    {
                        yield return (height, variant, new Vector2(half, half));
                    }
                }
            }
        }

        [Test]
        public void Stack_TakesTheRandomNumbersTheCodeMadeWindowsTook()
        {
            var pieces = new List<TowerPiece>();
            foreach ((float height, byte variant, Vector2 half) in Towers())
            {
                // Arrange
                var codeMade = new System.Random(Seed);
                var stacked = new System.Random(Seed);

                // Act
                CodeMadeWindowDraws(height, variant, half, codeMade);
                TowerStack.Stack(height, variant, half, stacked, pieces);

                // Assert: both have reached the same place in the city's numbers.
                Assert.AreEqual(codeMade.Next(), stacked.Next(), "a tower " + height + " m high, variant " + variant + ", half " + half.x);
            }
        }

        [Test]
        public void Stack_FillsEachTierToItsTopWithWholeStoreys()
        {
            var pieces = new List<TowerPiece>();
            foreach ((float height, byte variant, Vector2 half) in Towers())
            {
                // Arrange
                string tower = "a tower " + height + " m high, variant " + variant;

                // Act
                TowerStack.Stack(height, variant, half, new System.Random(Seed), pieces);

                // Assert: from the ground up, each piece starts where the one below ended.
                Assert.AreEqual(TowerPieceKind.Lobby, pieces[0].Kind, tower + " stands on its lobby");
                Assert.AreEqual(0f, pieces[0].Bottom, Tolerance, tower + "'s lobby is on the ground");
                float reached = TowerStack.LobbyHeight;
                int tier = 0;
                int caps = 0;
                for (int i = 1; i < pieces.Count - 1; i++)
                {
                    TowerPiece piece = pieces[i];
                    Assert.AreEqual(reached, piece.Bottom, Tolerance, tower + ": piece " + i + " (" + piece.Kind + ") starts where the one below ends");
                    Assert.AreEqual(tier, piece.Tier, tower + ": piece " + i + " is of tier " + tier);
                    switch (piece.Kind)
                    {
                        case TowerPieceKind.Storey:
                            Assert.AreEqual(1f, piece.Stretch, tower + ": a storey is never stretched");
                            reached += TowerStack.StoreyHeight;
                            break;
                        case TowerPieceKind.Band:
                            Assert.Less(piece.Stretch, TowerStack.StoreyHeight, tower + ": a band is lower than a storey (else it would be one)");
                            Assert.Greater(piece.Stretch, 0f, tower + ": a band has a height");
                            reached += piece.Stretch;
                            break;
                        case TowerPieceKind.Cap:
                            caps++;
                            tier++;
                            break;
                        default:
                            Assert.Fail(tower + ": a " + piece.Kind + " in the middle of the tower");
                            break;
                    }
                }

                TowerPiece roof = pieces[pieces.Count - 1];
                Assert.AreEqual(1 + variant, caps, tower + " has a ledge on each of its tiers");
                Assert.AreEqual(height, reached, Tolerance, tower + "'s walls reach its height");
                Assert.AreEqual(TowerPieceKind.Roof, roof.Kind, tower + " ends with its roof");
                Assert.AreEqual(height + TowerStack.CapHeight, roof.Bottom, Tolerance, tower + "'s roof stands on its top ledge");
            }
        }

        [Test]
        public void Stack_TiersAreTheCodeMadeTowersShares()
        {
            // Arrange
            var pieces = new List<TowerPiece>();
            const float height = 80f;

            // Act
            TowerStack.Stack(height, 2, new Vector2(7f, 7f), new System.Random(Seed), pieces);
            var ledges = pieces.FindAll(piece => piece.Kind == TowerPieceKind.Cap);

            // Assert: 0.62 of the height, then 0.62 of what is left, then the rest.
            Assert.AreEqual(3, ledges.Count);
            Assert.AreEqual(height * 0.62f, ledges[0].Bottom, Tolerance);
            Assert.AreEqual(height * 0.62f + (height * 0.38f * 0.62f), ledges[1].Bottom, Tolerance);
            Assert.AreEqual(height, ledges[2].Bottom, Tolerance);
        }

        [Test]
        public void Stack_GivesTheStoreysAllThreeLooks()
        {
            // Arrange
            var pieces = new List<TowerPiece>();
            var seen = new bool[TowerStack.StoreyLooks];

            // Act
            TowerStack.Stack(85f, 0, new Vector2(7f, 7f), new System.Random(Seed), pieces);
            foreach (TowerPiece piece in pieces)
            {
                if (piece.Kind == TowerPieceKind.Storey)
                {
                    seen[piece.Look] = true;
                }
            }

            // Assert
            Assert.IsTrue(System.Array.TrueForAll(seen, look => look), "an 85 m tower's storeys light their windows in all three ways");
        }

        [Test]
        public void TierHalf_ShrinksAsTheCodeMadeTowersDid()
        {
            // Arrange / Act / Assert: the bottom tier as wide as the huge class (7 m), each next 0.72 of it.
            Assert.AreEqual(7f, TowerStack.TierHalf(0), Tolerance);
            Assert.AreEqual(7f * 0.72f, TowerStack.TierHalf(1), Tolerance);
            Assert.AreEqual(7f * 0.72f * 0.72f, TowerStack.TierHalf(2), Tolerance);
        }
    }
}
