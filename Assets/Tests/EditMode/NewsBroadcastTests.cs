using System.Collections.Generic;
using NUnit.Framework;
using SkylineSquabble.Presentation;
using UnityEngine;

namespace SkylineSquabble.Tests
{
    /// <summary>
    /// Story 132: the news helicopter and the towers' big screens. Where the helicopter flies, what its camera
    /// takes in, how often it draws and where a screen hangs are plain arithmetic, checked here without a scene.
    /// </summary>
    public sealed class NewsBroadcastTests
    {
        const float Near = 0.001f;
        const float NearDegrees = 0.01f;

        // A match of four: two apart on the east road, one at the far north, one seat down.
        static readonly Vector2 East = new Vector2(40f, 0f);
        static readonly Vector2 West = new Vector2(-20f, 0f);
        static readonly Vector2 North = new Vector2(10f, 90f);
        const float Healthy = 100f;
        const float Down = 0f;

        // The helicopter's round, as our teammate made it (a tenth of a turn in 36 s), flown above this game's towers.
        const float Radius = 100f;
        const float WidestRound = 260f;
        const float ReachApart = 60f;
        const float ReachAcrossTheMap = 250f;
        const float Altitude = 103f;
        const float DegreesPerSecond = 10f;
        const float FullTurn = 360f;
        const float QuarterTurn = 90f;

        // Following.
        const float Sharpness = 3f;
        const float Frame = 1f / 64f;

        // The camera's zoom.
        const float Distance = 143f;
        const float Margin = 14f;
        const float Narrowest = 14f;
        const float Widest = 50f;

        // The feed: eight pictures a second on a screen drawing 64 frames a second is one frame in eight.
        const float PicturesPerSecond = 8f;
        const int FramesInASecond = 64;
        const int PicturesInASecond = 8;

        // The towers: the tallest the city makes, the lowest, and one too narrow for the whole screen.
        const float Tallest = 85f;
        const float Lowest = 40f;
        const float Clearance = 18f;
        const float LowestFlight = 60f;
        const float TowerHalf = 7f;
        const float NarrowHalf = 5f;
        const float HeightShare = 0.72f;
        const float Off = 0.15f;
        const float WallBottom = 4.2f;
        const float FullSize = 1f;
        const float HalfSize = 0.5f;
        const float Half = 0.5f;
        const float JustOver = 0.5f;
        const float LowOnTheTower = 20f;
        const float LowWall = 4f;
        const int OneTier = 1;
        const int TwoTiers = 2;
        const int ThreeTiers = 3;
        const int StackSeed = 7;

        [Test]
        public void Middle_TwoLiving_IsHalfwayAndReachesBoth()
        {
            // Arrange
            Vector2[] places = { East, West };
            float[] health = { Healthy, Healthy };

            // Act
            bool any = NewsBroadcast.Middle(places, health, places.Length, out Vector2 middle, out float reach);

            // Assert
            Assert.IsTrue(any);
            Assert.AreEqual(10f, middle.x, Near);
            Assert.AreEqual(0f, middle.y, Near);
            Assert.AreEqual(30f, reach, Near, "the farther of the two from the middle");
        }

        [Test]
        public void Middle_OneDown_LeavesItOut()
        {
            // Arrange: the one in the north is down.
            Vector2[] places = { East, West, North };
            float[] health = { Healthy, Healthy, Down };

            // Act
            NewsBroadcast.Middle(places, health, places.Length, out Vector2 middle, out float reach);

            // Assert: as if it were not there.
            Assert.AreEqual(10f, middle.x, Near);
            Assert.AreEqual(0f, middle.y, Near);
            Assert.AreEqual(30f, reach, Near);
        }

        [Test]
        public void Middle_SeatsBeyondTheCount_AreNotRead()
        {
            // Arrange: a match of two; the arrays hold four seats, the last two left over from a match before.
            Vector2[] places = { East, West, North, North };
            float[] health = { Healthy, Healthy, Healthy, Healthy };
            const int Playing = 2;

            // Act
            NewsBroadcast.Middle(places, health, Playing, out Vector2 middle, out _);

            // Assert
            Assert.AreEqual(10f, middle.x, Near);
            Assert.AreEqual(0f, middle.y, Near);
        }

        [Test]
        public void Middle_NobodyLiving_SaysSo()
        {
            // Arrange
            Vector2[] places = { East, West };
            float[] health = { Down, Down };

            // Act
            bool any = NewsBroadcast.Middle(places, health, places.Length, out _, out _);

            // Assert
            Assert.IsFalse(any);
        }

        [Test]
        public void Round_MonstersTogether_IsItsOwnDistanceOut()
        {
            // Act
            float round = NewsBroadcast.Round(0f, Radius, WidestRound);

            // Assert
            Assert.AreEqual(Radius, round, Near);
        }

        [Test]
        public void Round_MonstersApart_GoesOutsideTheFurthestOne()
        {
            // Act
            float round = NewsBroadcast.Round(ReachApart, Radius, WidestRound);

            // Assert: as far outside the furthest monster as it is from two that stand together.
            Assert.AreEqual(ReachApart + Radius, round, Near);
        }

        [Test]
        public void Round_MonstersAcrossTheMap_IsNoWiderThanTheWidest()
        {
            // Act
            float round = NewsBroadcast.Round(ReachAcrossTheMap, Radius, WidestRound);

            // Assert
            Assert.AreEqual(WidestRound, round, Near);
        }

        [Test]
        public void Place_NoTurn_IsNorthOfTheMiddleAtItsAltitude()
        {
            // Arrange: our teammate's round starts north of what it films (sine across, cosine ahead).

            // Act
            Vector3 place = NewsBroadcast.Place(East, 0f, Radius, Altitude);

            // Assert
            Assert.AreEqual(East.x, place.x, Near);
            Assert.AreEqual(Altitude, place.y, Near);
            Assert.AreEqual(East.y + Radius, place.z, Near);
        }

        [Test]
        public void Place_QuarterTurn_IsEastOfTheMiddle()
        {
            // Act
            Vector3 place = NewsBroadcast.Place(East, QuarterTurn, Radius, Altitude);

            // Assert
            Assert.AreEqual(East.x + Radius, place.x, Near);
            Assert.AreEqual(East.y, place.z, Near);
        }

        [Test]
        public void Turn_OneSecond_GoesRoundByItsSpeed()
        {
            // Act
            float turned = NewsBroadcast.Turn(QuarterTurn, DegreesPerSecond, 1f);

            // Assert
            Assert.AreEqual(QuarterTurn + DegreesPerSecond, turned, NearDegrees);
        }

        [Test]
        public void Turn_PastAFullTurn_StartsOver()
        {
            // Arrange: five degrees short of a full turn.
            const float Short = 5f;

            // Act
            float turned = NewsBroadcast.Turn(FullTurn - Short, DegreesPerSecond, 1f);

            // Assert
            Assert.AreEqual(DegreesPerSecond - Short, turned, NearDegrees);
        }

        [Test]
        public void Follow_NoTime_StaysPut()
        {
            // Act
            Vector2 followed = NewsBroadcast.Follow(West, East, Sharpness, 0f);

            // Assert
            Assert.AreEqual(West.x, followed.x, Near);
            Assert.AreEqual(West.y, followed.y, Near);
        }

        [Test]
        public void Follow_OneFrame_GoesTowardsItWithoutPassingIt()
        {
            // Act
            Vector2 followed = NewsBroadcast.Follow(West, East, Sharpness, Frame);

            // Assert
            Assert.Greater(followed.x, West.x, "it moved");
            Assert.Less(followed.x, East.x, "it did not arrive in a frame");
        }

        [Test]
        public void Follow_TwoShortFramesOrOneLong_EndsInTheSamePlace()
        {
            // Arrange: the same time drawn as two frames and as one, as on a slow and a fast screen.

            // Act
            Vector2 twice = NewsBroadcast.Follow(NewsBroadcast.Follow(West, East, Sharpness, Frame), East, Sharpness, Frame);
            Vector2 once = NewsBroadcast.Follow(West, East, Sharpness, Frame * 2f);

            // Assert
            Assert.AreEqual(once.x, twice.x, Near);
            Assert.AreNotEqual(West.x, once.x, "it moved at all");
        }

        [Test]
        public void Follow_AVeryLongFrame_DoesNotPassIt()
        {
            // Arrange: a frame of ten seconds, as after the window was dragged.
            const float Stalled = 10f;

            // Act
            Vector2 followed = NewsBroadcast.Follow(West, East, Sharpness, Stalled);

            // Assert
            Assert.LessOrEqual(followed.x, East.x + Near);
            Assert.AreEqual(East.x, followed.x, 0.01f, "by then it is there");
        }

        [Test]
        public void Zoom_OneMonster_IsNarrowerThanAFightSpreadOut()
        {
            // Arrange
            const float Alone = 0f;
            const float SpreadOut = 30f;

            // Act
            float alone = NewsBroadcast.Zoom(Alone, Distance, Margin, Narrowest, Widest);
            float spread = NewsBroadcast.Zoom(SpreadOut, Distance, Margin, Narrowest, Widest);

            // Assert: twice the angle from the middle to the farthest monster and the margin round it.
            Assert.Less(alone, spread);
            Assert.AreEqual(2f * Mathf.Atan2(SpreadOut + Margin, Distance) * Mathf.Rad2Deg, spread, NearDegrees);
        }

        [Test]
        public void Zoom_AcrossTheWholeCity_StopsAtItsWidest()
        {
            // Arrange
            const float WholeCity = 280f;

            // Act
            float zoom = NewsBroadcast.Zoom(WholeCity, Distance, Margin, Narrowest, Widest);

            // Assert
            Assert.AreEqual(Widest, zoom, NearDegrees);
        }

        [Test]
        public void Zoom_RightOnTheMiddle_StopsAtItsNarrowest()
        {
            // Arrange: no margin at all would close the view to nothing.

            // Act
            float zoom = NewsBroadcast.Zoom(0f, Distance, 0f, Narrowest, Widest);

            // Assert
            Assert.AreEqual(Narrowest, zoom, NearDegrees);
        }

        [Test]
        public void FeedDue_ASecondOfFrames_DrawsItsPicturesAndNoMore()
        {
            // Arrange
            float waited = 0f;
            int drawn = 0;

            // Act
            for (int frame = 0; frame < FramesInASecond; frame++)
            {
                drawn += NewsBroadcast.FeedDue(ref waited, Frame, PicturesPerSecond) ? 1 : 0;
            }

            // Assert
            Assert.AreEqual(PicturesInASecond, drawn);
        }

        [Test]
        public void FeedDue_SwitchedOff_NeverDraws()
        {
            // Arrange
            float waited = 0f;
            int drawn = 0;

            // Act
            for (int frame = 0; frame < FramesInASecond; frame++)
            {
                drawn += NewsBroadcast.FeedDue(ref waited, Frame, 0f) ? 1 : 0;
            }

            // Assert
            Assert.AreEqual(0, drawn);
        }

        [Test]
        public void FeedDue_AfterAStall_DrawsOnceNotTheBacklog()
        {
            // Arrange: three seconds went by in one frame.
            const float Stalled = 3f;
            float waited = 0f;

            // Act
            bool first = NewsBroadcast.FeedDue(ref waited, Stalled, PicturesPerSecond);
            bool next = NewsBroadcast.FeedDue(ref waited, Frame, PicturesPerSecond);

            // Assert
            Assert.IsTrue(first);
            Assert.IsFalse(next, "the pictures missed are not made up for");
        }

        [Test]
        public void Altitude_AboveTheTallestTower_ByItsClearance()
        {
            // Act
            float altitude = NewsBroadcast.Altitude(Tallest, Clearance, LowestFlight);

            // Assert
            Assert.AreEqual(Tallest + Clearance, altitude, Near);
        }

        [Test]
        public void Altitude_OverALowCity_KeepsItsLowestFlight()
        {
            // Arrange
            const float LowCity = 24f;

            // Act
            float altitude = NewsBroadcast.Altitude(LowCity, Clearance, LowestFlight);

            // Assert
            Assert.AreEqual(LowestFlight, altitude, Near);
        }

        [Test]
        public void Outward_TowerEastOfTheMiddle_FacesEast()
        {
            // Arrange: farther east than north.
            var tower = new Vector2(55f, 43f);

            // Act
            Vector2 outward = NewsBroadcast.Outward(tower);

            // Assert
            Assert.AreEqual(Vector2.right, outward);
        }

        [Test]
        public void Outward_TowerSouthOfTheMiddle_FacesSouth()
        {
            // Arrange
            var tower = new Vector2(-6f, -55f);

            // Act
            Vector2 outward = NewsBroadcast.Outward(tower);

            // Assert
            Assert.AreEqual(Vector2.down, outward);
        }

        [Test]
        public void ScreenTier_OnAOneTierTower_IsItsWholeWallAboveTheLobby()
        {
            // Act
            int tier = NewsBroadcast.ScreenTier(Tallest, OneTier, Tallest * HeightShare, out float bottom, out float top);

            // Assert
            Assert.AreEqual(0, tier);
            Assert.AreEqual(TowerStack.LobbyHeight, bottom, Near);
            Assert.AreEqual(Tallest, top, Near);
        }

        [Test]
        public void ScreenTier_WantedInTheSecondOfThreeTiers_IsThatTierAboveTheLedgeBelow()
        {
            // Arrange: the bottom tier takes its share of the height, the second its share of what is left.
            float first = Tallest * TowerStack.TierShare;
            float second = (Tallest - first) * TowerStack.TierShare;

            // Act
            int tier = NewsBroadcast.ScreenTier(Tallest, ThreeTiers, Tallest * HeightShare, out float bottom, out float top);

            // Assert
            Assert.AreEqual(1, tier);
            Assert.AreEqual(first + TowerStack.CapHeight, bottom, Near);
            Assert.AreEqual(first + second, top, Near);
        }

        [Test]
        public void ScreenTier_WantedInTheTopTier_ReachesTheTowersTop()
        {
            // Arrange
            float first = Lowest * TowerStack.TierShare;

            // Act
            int tier = NewsBroadcast.ScreenTier(Lowest, TwoTiers, Lowest * HeightShare, out float bottom, out float top);

            // Assert
            Assert.AreEqual(1, tier);
            Assert.AreEqual(first + TowerStack.CapHeight, bottom, Near);
            Assert.AreEqual(Lowest, top, Near);
        }

        [Test]
        public void ScreenTier_WantedLow_IsTheBottomTierUpToItsLedge()
        {
            // Act
            int tier = NewsBroadcast.ScreenTier(Tallest, ThreeTiers, LowOnTheTower, out float bottom, out float top);

            // Assert
            Assert.AreEqual(0, tier);
            Assert.AreEqual(TowerStack.LobbyHeight, bottom, Near);
            Assert.AreEqual(Tallest * TowerStack.TierShare, top, Near);
        }

        [Test]
        public void ScreenTier_OfEveryTier_MatchesTheLedgesOfTheTowerAsStacked()
        {
            // Arrange: the tower as the city stacks it from its pieces; a ledge lies on top of each tier.
            var pieces = new List<TowerPiece>();
            TowerStack.Stack(Tallest, (byte)(ThreeTiers - 1), new Vector2(TowerHalf, TowerHalf), new System.Random(StackSeed), pieces);
            var ledges = new List<float>();
            foreach (TowerPiece piece in pieces)
            {
                if (piece.Kind == TowerPieceKind.Cap)
                {
                    ledges.Add(piece.Bottom);
                }
            }

            Assert.AreEqual(ThreeTiers, ledges.Count, "the stacked tower has a ledge on each tier");
            for (int i = 0; i < ledges.Count; i++)
            {
                float from = i == 0 ? 0f : ledges[i - 1];

                // Act: a height halfway up this tier.
                int tier = NewsBroadcast.ScreenTier(Tallest, ThreeTiers, (from + ledges[i]) * Half, out float bottom, out float top);

                // Assert
                Assert.AreEqual(i, tier, "the tier halfway between " + from + " and " + ledges[i]);
                Assert.AreEqual(ledges[i], top, Near, "the top of tier " + i);
                Assert.AreEqual(i == 0 ? TowerStack.LobbyHeight : from + TowerStack.CapHeight, bottom, Near, "the bottom of tier " + i);
            }
        }

        [Test]
        public void ScreenPlace_OnAWall_HangsOffItAtTheWantedHeight()
        {
            // Act
            Vector3 place = NewsBroadcast.ScreenPlace(TowerHalf, WallBottom, Tallest, FullSize, Vector2.right, Tallest * HeightShare, Off);

            // Assert: out from the east wall, not along it.
            Assert.AreEqual(TowerHalf + Off, place.x, Near);
            Assert.AreEqual(Tallest * HeightShare, place.y, Near);
            Assert.AreEqual(0f, place.z, Near);
        }

        [Test]
        public void ScreenPlace_TheOtherWay_HangsOnTheOppositeWall()
        {
            // Act
            Vector3 place = NewsBroadcast.ScreenPlace(TowerHalf, WallBottom, Lowest, FullSize, Vector2.down, Lowest * HeightShare, Off);

            // Assert
            Assert.AreEqual(0f, place.x, Near);
            Assert.AreEqual(-(TowerHalf + Off), place.z, Near);
        }

        [Test]
        public void ScreenPlace_WantedAboveTheWall_StaysUnderItsTop()
        {
            // Act
            Vector3 place = NewsBroadcast.ScreenPlace(TowerHalf, WallBottom, Lowest, FullSize, Vector2.right, Tallest, Off);

            // Assert: the casing's top is at the wall's.
            float top = place.y + (NewsBroadcast.ScreenHigh * Half) + NewsBroadcast.FrameBar;
            Assert.AreEqual(Lowest, top, Near);
        }

        [Test]
        public void ScreenPlace_WantedJustOverALedge_StaysAboveTheWallsBottom()
        {
            // Arrange: the wall of an upper tier, the wanted height a little over its bottom.
            const float bottom = 50f;

            // Act
            Vector3 place = NewsBroadcast.ScreenPlace(NarrowHalf, bottom, Tallest, FullSize, Vector2.right, bottom + JustOver, Off);

            // Assert: the casing's bottom is at the wall's, not in the tier below.
            float low = place.y - ((NewsBroadcast.ScreenHigh * Half) + NewsBroadcast.FrameBar);
            Assert.AreEqual(bottom, low, Near);
        }

        [Test]
        public void ScreenPlace_ShrunkCasing_KeepsItsSmallerSelfUnderTheTop()
        {
            // Act
            Vector3 place = NewsBroadcast.ScreenPlace(NarrowHalf, WallBottom, Lowest, HalfSize, Vector2.right, Tallest, Off);

            // Assert: the casing at half its size reaches half as far up from its middle.
            float top = place.y + (((NewsBroadcast.ScreenHigh * Half) + NewsBroadcast.FrameBar) * HalfSize);
            Assert.AreEqual(Lowest, top, Near);
        }

        [Test]
        public void ScreenScale_OnAWideWall_IsFullSize()
        {
            // Act
            float scale = NewsBroadcast.ScreenScale(TowerHalf, Tallest);

            // Assert
            Assert.AreEqual(1f, scale, Near);
        }

        [Test]
        public void ScreenScale_OnANarrowWall_ShrinksToFitIt()
        {
            // Act
            float scale = NewsBroadcast.ScreenScale(NarrowHalf, Tallest);

            // Assert: the casing, shrunk, is no wider than the wall.
            float wide = (NewsBroadcast.ScreenWide + (2f * NewsBroadcast.FrameBar)) * scale;
            Assert.Less(scale, 1f);
            Assert.LessOrEqual(wide, (NarrowHalf * 2f) + Near);
        }

        [Test]
        public void ScreenScale_OnALowWall_ShrinksToFitItsHeight()
        {
            // Act: a wall wide enough, but lower than the casing.
            float scale = NewsBroadcast.ScreenScale(TowerHalf, LowWall);

            // Assert: the casing, shrunk, is as high as the wall.
            float high = (NewsBroadcast.ScreenHigh + (2f * NewsBroadcast.FrameBar)) * scale;
            Assert.AreEqual(LowWall, high, Near);
        }

        [Test]
        public void FacePicture_SeenFromInFront_IsNotMirrored()
        {
            // Arrange: the sheet the picture shows on, facing +z. Someone in front of it looks along -z, so
            // their left is +x.
            Mesh face = NewsBroadcast.BuildFace();
            Vector3[] corners = face.vertices;
            Vector2[] picture = face.uv;

            // Act: the corner at the viewer's lower left, and the one at their upper right.
            int lowerLeft = -1;
            int upperRight = -1;
            for (int i = 0; i < corners.Length; i++)
            {
                if (corners[i].x > 0f && corners[i].y < 0f)
                {
                    lowerLeft = i;
                }

                if (corners[i].x < 0f && corners[i].y > 0f)
                {
                    upperRight = i;
                }
            }

            // Assert: the picture's own lower left and upper right are there, and the sheet is the opening's size.
            Assert.AreEqual(Vector2.zero, picture[lowerLeft]);
            Assert.AreEqual(Vector2.one, picture[upperRight]);
            Assert.AreEqual(NewsBroadcast.ScreenWide, face.bounds.size.x, Near);
            Assert.AreEqual(NewsBroadcast.ScreenHigh, face.bounds.size.y, Near);
            Assert.AreEqual(Vector3.forward, face.normals[0]);
            Object.DestroyImmediate(face);
        }
    }
}
