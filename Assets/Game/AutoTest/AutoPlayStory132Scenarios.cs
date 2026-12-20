#if AUTOTEST
using System.Collections;
using System.Collections.Generic;
using System.IO;
using SkylineSquabble.Gameplay;
using SkylineSquabble.Presentation;
using UnityEngine;

namespace SkylineSquabble.AutoTest
{
    /// <summary>
    /// Story 132: the news helicopter and the towers' big screens (our teammate's helicopter camera, in the game).
    /// "news-helicopter": nothing flies at home; in a match the helicopter is up above the tallest tower, goes
    /// round the middle of the monsters still up at our teammate's ten degrees a second, its own distance outside the
    /// furthest of them (wider with them apart, so that both stay in the picture), level with its nose to the fight,
    /// its rotors turning and its pod looking at the fight; every tower carries two screens that play the
    /// camera's picture, which shows the city and the monsters; the camera draws only the pictures its graphics
    /// quality allows, and fewer and smaller ones at low; a screen hangs on one tier of its tower, on that tier's
    /// wall; a tower pulled up carries its screens along, thrown and broken they are gone with it and come back
    /// when it stands again; one monster down leaves the round's middle on the other; back at home nothing is
    /// left of it. No audio listener is added.
    /// "news-cost": the time a frame takes with the feed drawing, with the feed stopped, and with none of it, and
    /// what one picture costs (the frames that drew one against those that did not); with "most" it fails when a
    /// picture costs more than that many milliseconds on the machine it runs on.
    /// </summary>
    public sealed partial class AutoPlayDriver
    {
        // The round is checked over this long, after this long to settle.
        const float NewsSettleSeconds = 1.5f;
        const float NewsRoundSeconds = 3f;

        // How near the round's speed, radius and middle have to be.
        const float NewsNearDegreesPerSecond = 1.5f;
        const float NewsNearRadius = 1.5f;
        const float NewsNearMiddle = 4f;

        // The two monsters are stood this far apart for a close fight and for a far one, on one road.
        const float NewsCloseApart = 40f;
        const float NewsFarApart = 200f;

        // The camera's angle of view is at least this much wider on the far one.
        const float NewsWiderView = 10f;

        // A monster is in the picture when the middle of its body is this far inside the picture's edges.
        const float NewsBodyHeight = 3f;
        const float NewsPictureEdge = 0.02f;

        // The height of the middle of the towers, for a picture of the whole.
        const float NewsCityHeart = 40f;

        // The helicopter is at least this far above the tallest tower.
        const float NewsLeastClearance = 10f;

        // How far the local monster is put from the other one, to move the round's middle.
        const float NewsFarAway = 120f;

        // A picture of the city has many colours: this many of 4096, counted over a grid of this many points a side.
        const int NewsLeastColours = 12;
        const int NewsColourGrid = 24;

        // The feed's rate is within this share of what its graphics quality asks.
        const float NewsRateSlack = 0.25f;

        // A broken tower is made to grow back after this long.
        const float NewsTowerGoneSeconds = 3f;

        // A screen is on its wall when it hangs no further off it than this, and its casing is within the wall
        // by this much.
        const float NewsOffTheWall = 0.5f;
        const float NewsWallSlack = 0.01f;

        // A tower in hand is carried along the road to here, and its screens are then this near the monster.
        const float NewsCarriedAlong = -60f;
        const float NewsCarriedNear = 12f;

        static readonly int NewsPictureId = Shader.PropertyToID("_BaseMap");

        void SelectStory132(string scenario, ref IEnumerator routine)
        {
            switch (scenario)
            {
                case "news-helicopter": routine = NewsHelicopterScenario(); break;
                case "news-cost": routine = NewsCostScenario(); break;
            }
        }

        static float NewsBearing(Vector3 place, Vector2 middle)
        {
            return Mathf.Atan2(place.x - middle.x, place.z - middle.y) * Mathf.Rad2Deg;
        }

        static int AudioListenerCount()
        {
            return FindObjectsByType<AudioListener>(FindObjectsInactive.Include, FindObjectsSortMode.None).Length;
        }

        /// <summary>How far the monster furthest from the middle of those still up is from it, as the rules have them.</summary>
        float ReachOfTheMonstersUp()
        {
            GameSimulation sim = Flow.Session.Simulation;
            Vector2 middle = MiddleOfTheMonstersUp();
            float reach = 0f;
            for (int slot = 0; slot < sim.PlayerCount; slot++)
            {
                if (sim.Monsters[slot].Health > 0f)
                {
                    reach = Mathf.Max(reach, Vector2.Distance(sim.Monsters[slot].Position, middle));
                }
            }

            return reach;
        }

        /// <summary>The round the helicopter should be on: its own distance outside the furthest monster.</summary>
        float NewsRoundWanted(NewsHelicopterView news)
        {
            return Mathf.Min(news.OrbitRadius + ReachOfTheMonstersUp(), news.WidestRound);
        }

        /// <summary>True once the round's middle and its width have come to where the monsters now stand.</summary>
        bool NewsRoundSettled(NewsHelicopterView news)
        {
            return Vector2.Distance(news.Middle, MiddleOfTheMonstersUp()) < NewsNearMiddle && Mathf.Abs(news.Radius - NewsRoundWanted(news)) < NewsNearRadius;
        }

        /// <summary>True when a monster's body is in the camera's picture, clear of its edges.</summary>
        static bool NewsInPicture(Camera feed, MonsterView monster, out Vector3 at)
        {
            at = feed.WorldToViewportPoint(monster.transform.position + (Vector3.up * NewsBodyHeight));
            return at.z > 0f && at.x > NewsPictureEdge && at.x < 1f - NewsPictureEdge && at.y > NewsPictureEdge && at.y < 1f - NewsPictureEdge;
        }

        /// <summary>The tower of the city's layout that a building's view draws: its height and its tiers.</summary>
        bool NewsTowerOf(BuildingView view, out StaticBlocker tower)
        {
            for (int i = 0; i < Layout.Length; i++)
            {
                if (View.BuildingAt(i) != view)
                {
                    continue;
                }

                foreach (StaticBlocker blocker in Flow.Config.City.Blockers)
                {
                    if (blocker.Kind == BlockerKind.Skyscraper && blocker.Center == Layout[i].Position)
                    {
                        tower = blocker;
                        return true;
                    }
                }
            }

            tower = default;
            return false;
        }

        /// <summary>The middle of the monsters still up, as the rules have them.</summary>
        Vector2 MiddleOfTheMonstersUp()
        {
            GameSimulation sim = Flow.Session.Simulation;
            Vector2 sum = Vector2.zero;
            int up = 0;
            for (int slot = 0; slot < sim.PlayerCount; slot++)
            {
                if (sim.Monsters[slot].Health > 0f)
                {
                    sum += sim.Monsters[slot].Position;
                    up++;
                }
            }

            return up > 0 ? sum / up : Vector2.zero;
        }

        /// <summary>The helicopter's picture as it is now, read back from the graphics card.</summary>
        static Texture2D ReadFeed(RenderTexture feed)
        {
            var copy = new Texture2D(feed.width, feed.height, TextureFormat.RGBA32, false);
            RenderTexture before = RenderTexture.active;
            RenderTexture.active = feed;
            copy.ReadPixels(new Rect(0f, 0f, feed.width, feed.height), 0, 0);
            copy.Apply();
            RenderTexture.active = before;
            return copy;
        }

        /// <summary>How many different colours a picture has, each channel rounded to sixteen steps, over a grid of points.</summary>
        static int ColoursIn(Texture2D picture)
        {
            var seen = new HashSet<int>();
            for (int row = 0; row < NewsColourGrid; row++)
            {
                for (int column = 0; column < NewsColourGrid; column++)
                {
                    Color32 colour = picture.GetPixel(
                        (int)((column + 0.5f) / NewsColourGrid * picture.width),
                        (int)((row + 0.5f) / NewsColourGrid * picture.height));
                    seen.Add(((colour.r >> 4) << 8) | ((colour.g >> 4) << 4) | (colour.b >> 4));
                }
            }

            return seen.Count;
        }

        /// <summary>Puts the game's camera where a picture is wanted from, the rig that follows the monster held off.</summary>
        IEnumerator LookFrom(Vector3 eye, Vector3 at, string shot)
        {
            View.CameraRig.Suspended = true;
            View.MainCamera.transform.SetPositionAndRotation(eye, Quaternion.LookRotation(at - eye, Vector3.up));
            yield return null;
            View.MainCamera.transform.SetPositionAndRotation(eye, Quaternion.LookRotation(at - eye, Vector3.up));
            yield return Screenshot(shot);
            View.CameraRig.Suspended = false;
        }

        IEnumerator NewsHelicopterScenario()
        {
            NewsHelicopterView news = View.News;
            Check(news != null, "the scene has the news helicopter's view");
            if (news == null)
            {
                yield break;
            }

            // At home nothing flies.
            yield return WaitSeconds(1f);
            Check(!news.Flying && (news.Helicopter == null || !news.Helicopter.gameObject.activeInHierarchy) && news.Screens.Count == 0, "at home there is no helicopter and no screen");
            int listeners = AudioListenerCount();

            yield return StartPassiveSingle();
            GameSimulation sim = Flow.Session.Simulation;
            Flow.Config.GroundItemMax = 0;
            View.Environment.SettleForTesting();
            yield return WaitUntil(() => news.Flying, 3f, "the helicopter takes off");
            Check(news.Flying && news.Helicopter != null && news.Helicopter.gameObject.activeInHierarchy, "the helicopter is up while the match is on screen");
            if (!news.Flying || news.Helicopter == null)
            {
                yield break;
            }

            NewsHelicopter helicopter = news.Helicopter;
            Transform body = helicopter.transform;

            // Two screens on each tower, on opposite walls, inside the wall and under its top, playing the picture.
            int towers = 0;
            float tallest = 0f;
            foreach (StaticBlocker blocker in Flow.Config.City.Blockers)
            {
                if (blocker.Kind == BlockerKind.Skyscraper)
                {
                    towers++;
                    tallest = Mathf.Max(tallest, blocker.Height);
                }
            }

            Check(towers == 8 && news.Screens.Count == towers * 2, "two screens on each of the eight towers: " + news.Screens.Count + " on " + towers);
            yield return WaitUntil(() => news.Feed != null && news.Pictures > 0, 2f, "the first picture");
            int onWalls = 0;
            int playing = 0;
            int stepped = 0;
            var facingSum = new Dictionary<BuildingView, Vector3>();
            var pieces = new List<TowerPiece>();
            var ledges = new List<float>();
            foreach (BroadcastScreen screen in news.Screens)
            {
                BuildingView hungOn = screen.Tower;
                if (hungOn == null || !NewsTowerOf(hungOn, out StaticBlocker stacked))
                {
                    continue;
                }

                // The tower as the city stacked it: a ledge on top of each tier, each tier narrower than the one below.
                float half = hungOn.Hitbox.size.x * 0.5f;
                TowerStack.Stack(stacked.Height, stacked.Variant, new Vector2(half, half), new System.Random(0), pieces);
                ledges.Clear();
                foreach (TowerPiece piece in pieces)
                {
                    if (piece.Kind == TowerPieceKind.Cap)
                    {
                        ledges.Add(piece.Bottom);
                    }
                }

                Vector3 local = hungOn.transform.InverseTransformPoint(screen.transform.position);
                int tier = 0;
                while (tier < ledges.Count - 1 && local.y > ledges[tier])
                {
                    tier++;
                }

                stepped += tier > 0 ? 1 : 0;
                float wallBottom = tier == 0 ? TowerStack.LobbyHeight : ledges[tier - 1] + TowerStack.CapHeight;
                float wallTop = ledges[tier];
                float wallHalf = half * Mathf.Pow(TowerStack.TierShrink, tier);
                float scale = screen.transform.localScale.x;
                float out1 = Mathf.Max(Mathf.Abs(local.x), Mathf.Abs(local.z));
                float along = Mathf.Min(Mathf.Abs(local.x), Mathf.Abs(local.z));
                float casingHalfHigh = ((NewsBroadcast.ScreenHigh * 0.5f) + NewsBroadcast.FrameBar) * scale;
                float casingHalfWide = ((NewsBroadcast.ScreenWide * 0.5f) + NewsBroadcast.FrameBar) * scale;
                Vector3 away = new Vector3(local.x, 0f, local.z).normalized;
                bool onWall = out1 >= wallHalf && out1 <= wallHalf + NewsOffTheWall && along < NewsWallSlack
                    && local.y + casingHalfHigh <= wallTop + NewsWallSlack && local.y - casingHalfHigh >= wallBottom - NewsWallSlack
                    && casingHalfWide <= wallHalf + NewsWallSlack
                    && Vector3.Dot(hungOn.transform.InverseTransformDirection(screen.transform.forward), away) > 0.999f;
                if (!onWall)
                {
                    Log("[news] a screen off its wall: tier " + tier + " of " + ledges.Count + ", " + out1.ToString("F2") + " m out from a wall " + wallHalf.ToString("F2") + " m out, "
                        + (local.y - casingHalfHigh).ToString("F1") + " to " + (local.y + casingHalfHigh).ToString("F1") + " m up a wall from " + wallBottom.ToString("F1") + " to " + wallTop.ToString("F1") + ", scale " + scale.ToString("F2"));
                }

                onWalls += onWall ? 1 : 0;
                Material shown = screen.Face.sharedMaterial;
                playing += shown != null && shown.GetTexture(NewsPictureId) == news.Feed && screen.Shown ? 1 : 0;
                facingSum.TryGetValue(hungOn, out Vector3 sum);
                facingSum[hungOn] = sum + screen.transform.forward;
            }

            int opposite = 0;
            foreach (KeyValuePair<BuildingView, Vector3> pair in facingSum)
            {
                opposite += pair.Value.magnitude < 0.01f ? 1 : 0;
            }

            Check(onWalls == news.Screens.Count, "every screen hangs flat on the wall of one tier of its tower, within that wall, looking away from it: " + onWalls + " of " + news.Screens.Count);
            Check(stepped > 0, "some of them hang on an upper, narrower tier: " + stepped);
            Check(opposite == towers, "a tower's two screens look opposite ways: " + opposite);
            Check(playing == news.Screens.Count, "every screen plays the helicopter's picture: " + playing);

            // The camera: into the picture, without the helicopter and the screens, and no second pair of ears.
            Camera feed = helicopter.Feed;
            Check(feed.targetTexture == news.Feed && (feed.cullingMask & (1 << NewsBroadcast.Layer)) == 0, "the camera draws into the picture and leaves out the helicopter and the screens");
            Check(body.gameObject.layer == NewsBroadcast.Layer && news.Screens[0].Face.gameObject.layer == NewsBroadcast.Layer, "the helicopter and the screens are on the layer the camera leaves out");
            Check(AudioListenerCount() == listeners, "no audio listener came with it: " + AudioListenerCount() + " (" + listeners + " before)");

            // Up above the tallest tower, going round the middle of the monsters at our teammate's speed.
            yield return WaitSeconds(NewsSettleSeconds);
            Check(body.position.y >= tallest + NewsLeastClearance && Mathf.Abs(body.position.y - news.Altitude) < 0.01f, "it flies above the tallest tower (" + tallest.ToString("F1") + " m): " + body.position.y.ToString("F1") + " m");
            Vector2 middleNow = MiddleOfTheMonstersUp();
            Check(Vector2.Distance(news.Middle, middleNow) < NewsNearMiddle, "its round's middle is the middle of the monsters: " + news.Middle.ToString("F1") + " against " + middleNow.ToString("F1"));
            float bearing = NewsBearing(body.position, news.Middle);
            float began = Time.time;
            yield return WaitSeconds(NewsRoundSeconds);
            float speed = Mathf.DeltaAngle(bearing, NewsBearing(body.position, news.Middle)) / (Time.time - began);
            float radius = Vector2.Distance(new Vector2(body.position.x, body.position.z), news.Middle);
            Log("[news] round: " + speed.ToString("F2") + " degrees a second, " + radius.ToString("F1") + " m out, " + body.position.y.ToString("F1") + " m up");
            Check(Mathf.Abs(speed - news.OrbitDegreesPerSecond) < NewsNearDegreesPerSecond, "it goes round at our teammate's ten degrees a second: " + speed.ToString("F2"));
            float roundWanted = NewsRoundWanted(news);
            Check(Mathf.Abs(radius - roundWanted) < NewsNearRadius && Mathf.Abs(news.Radius - radius) < 0.01f,
                "its round is its own distance outside the monster furthest from the middle: " + radius.ToString("F1") + " for " + roundWanted.ToString("F1") + " (the furthest is " + ReachOfTheMonstersUp().ToString("F1") + " m out)");
            Vector3 toMiddle = new Vector3(news.Middle.x - body.position.x, 0f, news.Middle.y - body.position.z).normalized;
            Check(Vector3.Dot(body.forward, toMiddle) > 0.999f && Mathf.Abs(body.up.y - 1f) < 0.001f, "it stays level, its nose to the fight");
            Vector3 toFight = (new Vector3(middleNow.x, news.LookAtHeight, middleNow.y) - helicopter.Pod.position).normalized;
            Check(Vector3.Dot(helicopter.Pod.forward, toFight) > 0.995f, "its camera pod looks at the fight");

            // The rotors turn: from one frame to the next each has turned about its own axis.
            Quaternion mainWas = helicopter.MainRotor.localRotation;
            Quaternion tailWas = helicopter.TailRotor.localRotation;
            Vector3 mainHub = helicopter.MainRotor.localPosition;
            yield return null;
            Check(Quaternion.Angle(mainWas, helicopter.MainRotor.localRotation) > 1f && Quaternion.Angle(tailWas, helicopter.TailRotor.localRotation) > 1f, "both rotors turn");
            Check(helicopter.MainRotor.localPosition == mainHub, "the main rotor turns in place");

            // The picture: the city and the monsters, not one colour; as many a second as the graphics quality asks.
            int level = Flow.Graphics.Level;
            int picturesWere = news.Pictures;
            float sinceWas = Time.unscaledTime;
            yield return WaitSeconds(3f);
            float rate = (news.Pictures - picturesWere) / (Time.unscaledTime - sinceWas);
            float asked = news.PicturesPerSecond[level];
            Log("[news] feed at quality " + level + ": " + rate.ToString("F1") + " pictures a second (asked " + asked.ToString("F0") + "), " + news.Feed.width + " x " + news.Feed.height + ", " + (1f / Time.smoothDeltaTime).ToString("F0") + " frames a second");
            Check(Mathf.Abs(rate - asked) <= asked * NewsRateSlack, "the camera draws the pictures its quality asks and no more: " + rate.ToString("F1") + " a second");
            Check(news.Feed.height == news.PictureRows[level] && Mathf.Abs((news.Feed.width / (float)news.Feed.height) - (16f / 9f)) < 0.02f, "the picture is 16 to 9 at its quality's size: " + news.Feed.width + " x " + news.Feed.height);
            // A close fight: the two on one road, not far apart. The round is tight and the camera closes in on both.
            int other = View.LocalSlot == 0 ? 1 : 0;
            MonsterView theirView = View.Monsters[other];
            SimMe.Position = RoadPoint(-NewsCloseApart * 0.5f);
            SimFoe.Position = RoadPoint(NewsCloseApart * 0.5f);
            yield return WaitUntil(() => NewsRoundSettled(news) && NewsInPicture(feed, MyView, out _) && NewsInPicture(feed, theirView, out _), 8f, "the round closes in on the two together");
            yield return WaitSeconds(1.5f);
            float closeRound = news.Radius;
            float closeView = feed.fieldOfView;
            Check(NewsRoundSettled(news), "with the two together its round is its own distance outside them: " + closeRound.ToString("F1") + " for " + NewsRoundWanted(news).ToString("F1"));
            bool mineIn = NewsInPicture(feed, MyView, out Vector3 mineAt);
            bool theirsIn = NewsInPicture(feed, theirView, out Vector3 theirsAt);
            Check(mineIn && theirsIn, "both monsters are in the picture: " + mineAt.ToString("F2") + " and " + theirsAt.ToString("F2"));
            Texture2D picture = ReadFeed(news.Feed);
            int colours = ColoursIn(picture);
            if (!string.IsNullOrEmpty(_evidenceDirectory))
            {
                File.WriteAllBytes(Path.Combine(_evidenceDirectory, "03-the-picture.png"), picture.EncodeToPNG());
            }

            Destroy(picture);
            Check(colours >= NewsLeastColours, "the picture shows the city, not one colour: " + colours + " colours");

            // Pictures for the eye, with the two still together: the helicopter close by, a screen from the air beside it.
            Vector3 beside = body.position + (body.right * 16f) + (body.forward * 22f) + (Vector3.up * 5f);
            yield return LookFrom(beside, body.position, "01-helicopter");
            BroadcastScreen first = news.Screens[0];
            Vector3 face = first.transform.position;
            yield return LookFrom(face + (first.transform.forward * 26f) + (first.transform.right * 7f) + (Vector3.up * -4f), face, "02-screen");

            // The whole from behind the helicopter: it in front, the fight's part of the city and its screens beyond.
            var heart = new Vector3(news.Middle.x, NewsCityHeart, news.Middle.y);
            Vector3 fromFight = body.position - heart;
            fromFight.y = 0f;
            fromFight.Normalize();
            Vector3 behind = body.position + (fromFight * 55f) + (Vector3.Cross(Vector3.up, fromFight) * 24f) + (Vector3.up * 18f);
            yield return LookFrom(behind, Vector3.Lerp(body.position, heart, 0.35f), "04-over-the-city");

            // Far apart: the round widens to stay outside both, and the camera opens up to keep them.
            SimMe.Position = RoadPoint(-NewsFarApart * 0.5f);
            SimFoe.Position = RoadPoint(NewsFarApart * 0.5f);
            yield return WaitUntil(() => NewsRoundSettled(news) && NewsInPicture(feed, MyView, out _) && NewsInPicture(feed, theirView, out _), 10f, "the round widens round the two apart");
            yield return WaitSeconds(1.5f);
            Log("[news] the round: " + closeRound.ToString("F1") + " m with the two " + NewsCloseApart.ToString("F0") + " m apart (view " + closeView.ToString("F1") + " degrees), "
                + news.Radius.ToString("F1") + " m with them " + NewsFarApart.ToString("F0") + " m apart (view " + feed.fieldOfView.ToString("F1") + " degrees)");
            Check(NewsRoundSettled(news) && news.Radius > closeRound + (NewsFarApart * 0.3f), "far apart, its round widens to stay outside both: " + news.Radius.ToString("F1") + " for " + NewsRoundWanted(news).ToString("F1"));
            mineIn = NewsInPicture(feed, MyView, out mineAt);
            theirsIn = NewsInPicture(feed, theirView, out theirsAt);
            Check(mineIn && theirsIn, "and both are still in the picture: " + mineAt.ToString("F2") + " and " + theirsAt.ToString("F2"));
            Check(feed.fieldOfView > closeView + NewsWiderView, "its camera opens up to keep them: " + closeView.ToString("F1") + " to " + feed.fieldOfView.ToString("F1") + " degrees");
            picture = ReadFeed(news.Feed);
            if (!string.IsNullOrEmpty(_evidenceDirectory))
            {
                File.WriteAllBytes(Path.Combine(_evidenceDirectory, "03b-the-picture-apart.png"), picture.EncodeToPNG());
            }

            Destroy(picture);

            // From the street, as a player sees it: down the road towards a tower, its screen above.
            // The tower north of the middle block: its screens are on its north and south walls, so one faces the
            // monster that stands up the road from it, and the view behind the monster that carries it.
            int tower = NearestTower(new Vector2(0f, CityLayout.Pitch));
            Vector2 foot = Layout[tower].Position;
            Vector2 outward = NewsBroadcast.Outward(foot);
            SimMe.Position = InsideArena(new Vector2(CityLayout.NearestRoad(foot.x + (outward.x * 95f)), CityLayout.NearestRoad(foot.y + (outward.y * 95f))));
            AimAt(foot);
            yield return WaitSeconds(1.6f);
            yield return Screenshot("05-from-the-street");

            // Low quality: fewer and smaller pictures.
            SetMatrixQuality(0);
            yield return WaitSeconds(1f);
            picturesWere = news.Pictures;
            sinceWas = Time.unscaledTime;
            yield return WaitSeconds(3f);
            float lowRate = (news.Pictures - picturesWere) / (Time.unscaledTime - sinceWas);
            float lowAsked = news.PicturesPerSecond[0];
            Log("[news] feed at quality 0: " + lowRate.ToString("F1") + " pictures a second (asked " + lowAsked.ToString("F0") + "), " + news.Feed.width + " x " + news.Feed.height);
            Check(lowAsked < asked && Mathf.Abs(lowRate - lowAsked) <= lowAsked * NewsRateSlack, "at low quality the camera draws fewer pictures: " + lowRate.ToString("F1") + " a second");
            Check(news.Feed.height == news.PictureRows[0] && news.PictureRows[0] < news.PictureRows[level], "and smaller ones: " + news.Feed.width + " x " + news.Feed.height);
            int stillPlaying = 0;
            foreach (BroadcastScreen screen in news.Screens)
            {
                stillPlaying += screen.Face.sharedMaterial.GetTexture(NewsPictureId) == news.Feed ? 1 : 0;
            }

            Check(stillPlaying == news.Screens.Count, "the screens play the smaller picture: " + stillPlaying);
            SetMatrixQuality(level);
            yield return WaitSeconds(0.5f);

            // A tower pulled up (raging, story 089) carries its screens along in the monster's hands.
            GameConfig game = Flow.Config;
            BuildingView towerView = View.BuildingAt(tower);
            SimMe.Position = BesideBuilding(tower);
            AimAt(foot);
            yield return WaitSeconds(0.6f);
            SimMe.Health = game.RageHealth;
            yield return WaitUntil(() => SimMe.IsRaging, 1f, "raging");
            yield return WaitSeconds(0.4f);
            SetActionButton(true);
            yield return WaitUntil(() => SimMe.HeldBuilding == tower, 8f, "the tower in hand");
            SetActionButton(false);
            SimMe.Position = RoadPoint(NewsCarriedAlong);
            AimAt(RoadPoint(NewsCarriedAlong + 26f));
            yield return WaitSeconds(1.4f);
            int carried = 0;
            foreach (BroadcastScreen screen in news.Screens)
            {
                Vector3 at = screen.transform.position;
                carried += screen.Tower == towerView && screen.Shown && screen.Frame.enabled
                    && Vector2.Distance(new Vector2(at.x, at.z), SimMe.Position) < NewsCarriedNear ? 1 : 0;
            }

            Check(SimMe.HeldBuilding == tower && carried == 2, "a tower in hand carries its two screens along, still playing: " + carried);
            yield return Screenshot("06-tower-in-hand");

            // Thrown and broken, its screens are gone with it; they come back when it stands again.
            yield return ThrowDownTheRoad(26f);
            yield return WaitUntil(() => View.ActiveThrowCount > 0, 2f, "the tower flies");
            yield return WaitUntil(() => View.ActiveThrowCount == 0, 4f, "the tower lands");
            yield return WaitUntil(() => sim.Buildings[tower].Phase == BuildingPhase.Regrowing && !View.IsStanding(tower), 2f, "the tower is gone");
            yield return null;
            yield return null;
            int hidden = 0;
            int others = 0;
            foreach (BroadcastScreen screen in news.Screens)
            {
                hidden += screen.Tower == towerView && !screen.Shown && !screen.Frame.enabled ? 1 : 0;
                others += screen.Tower != towerView && screen.Shown ? 1 : 0;
            }

            Check(hidden == 2 && others == news.Screens.Count - 2, "a tower gone hides its two screens and no others: " + hidden + " hidden, " + others + " shown");
            SimMe.Health = game.MaxHealth;
            SimFoe.Health = game.MaxHealth;
            sim.Buildings[tower].RegrowTimer = NewsTowerGoneSeconds;
            yield return WaitUntil(() => View.IsStanding(tower), NewsTowerGoneSeconds + 4f, "the tower stands again");
            yield return null;
            yield return null;
            int back = 0;
            foreach (BroadcastScreen screen in news.Screens)
            {
                back += screen.Tower == towerView && screen.Shown ? 1 : 0;
            }

            Check(View.IsStanding(tower) && back == 2, "its screens come back with it: " + back);

            // The round's middle follows the monsters: with the local one far off it is halfway between them.
            Vector2 theirs = sim.Monsters[other].Position;
            Vector2 far = InsideArena(theirs + ((theirs.sqrMagnitude > 1f ? -theirs.normalized : Vector2.right) * NewsFarAway));
            SimMe.Position = new Vector2(CityLayout.NearestRoad(far.x), CityLayout.NearestRoad(far.y));
            yield return WaitUntil(() => Vector2.Distance(news.Middle, MiddleOfTheMonstersUp()) < NewsNearMiddle, 6f, "the round's middle follows the monsters");
            Vector2 halfway = MiddleOfTheMonstersUp();
            Check(Vector2.Distance(news.Middle, halfway) < NewsNearMiddle && Vector2.Distance(halfway, SimMe.Position) > NewsFarAway * 0.3f, "with the monsters far apart its middle is halfway between them: " + news.Middle.ToString("F1") + " against " + halfway.ToString("F1"));

            // One down: the middle is the one still up.
            Vector2 mine = SimMe.Position;
            sim.Monsters[other].Health = 0f;
            yield return WaitUntil(() => Vector2.Distance(news.Middle, mine) < NewsNearMiddle && Mathf.Abs(news.Radius - news.OrbitRadius) < NewsNearRadius, 10f, "the round comes in on the monster still up");
            Check(Vector2.Distance(news.Middle, mine) < NewsNearMiddle, "with one monster down its middle is the one still up: " + news.Middle.ToString("F1") + " against " + mine.ToString("F1"));
            Check(Mathf.Abs(news.Radius - news.OrbitRadius) < NewsNearRadius, "and its round is back to its own distance: " + news.Radius.ToString("F1"));
            Check(news.Flying, "it stays up when the round is over");

            // Back at home nothing is left of it.
            Flow.ReturnToMenu();
            yield return WaitUntil(() => !news.Flying, 5f, "the helicopter lands");
            yield return WaitSeconds(0.5f);
            Check(!news.Flying && !helicopter.gameObject.activeInHierarchy && !feed.enabled && news.Screens.Count == 0, "back at home the helicopter is gone, its camera is off and no screen is left");
            Check(AudioListenerCount() == listeners, "still no audio listener of its own: " + AudioListenerCount());
        }

        /// <summary>
        /// What the broadcast costs: the mean time of a frame, and of the slowest frame in a hundred, over a few
        /// seconds each with the feed drawing, with the feed stopped (the helicopter and the screens still drawn),
        /// and with none of it, taken in turns so that a drift of the machine shows in all three alike.
        /// </summary>
        IEnumerator NewsCostScenario()
        {
            NewsHelicopterView news = View.News;
            yield return StartPassiveSingle();
            View.Environment.SettleForTesting();
            QualitySettings.vSyncCount = 0;
            Application.targetFrameRate = -1;
            if (Arg("--quality") != null)
            {
                SetMatrixQuality((int)PerfArg("--quality", GraphicsQuality.DefaultLevel));
            }

            yield return StandInTheOpen();
            yield return WaitUntil(() => news.Flying && news.Pictures > 0, 4f, "the helicopter is up");
            float seconds = PerfArg("--seconds", 5f);
            int rounds = (int)PerfArg("--rounds", 3f);
            float[] asked = (float[])news.PicturesPerSecond.Clone();
            string[] names = { "feed drawing", "feed stopped", "none of it" };
            var frames = new List<float>[names.Length];
            for (int i = 0; i < frames.Length; i++)
            {
                frames[i] = new List<float>(8192);
            }

            // With the feed drawing, the frames that drew a picture are also timed apart from those that did not:
            // the difference is what one picture costs.
            double pictureFrames = 0d;
            double plainFrames = 0d;
            int pictureCount = 0;
            int plainCount = 0;

            for (int round = 0; round < rounds; round++)
            {
                for (int state = 0; state < names.Length; state++)
                {
                    news.PicturesPerSecond = state == 0 ? asked : new float[asked.Length];
                    news.gameObject.SetActive(state != 2);
                    news.Helicopter.gameObject.SetActive(state != 2);
                    news.Helicopter.Feed.enabled = false;
                    foreach (BroadcastScreen screen in news.Screens)
                    {
                        screen.gameObject.SetActive(state != 2);
                    }

                    yield return WaitSeconds(1f);
                    float until = Time.unscaledTime + seconds;
                    int pictures = news.Pictures;
                    while (Time.unscaledTime < until)
                    {
                        // The time since the last frame began is that frame's, and the count went up in it if it
                        // drew a picture.
                        float took = Time.unscaledDeltaTime * 1000f;
                        frames[state].Add(took);
                        if (state == 0)
                        {
                            bool drew = news.Pictures != pictures;
                            pictures = news.Pictures;
                            pictureFrames += drew ? took : 0f;
                            plainFrames += drew ? 0f : took;
                            pictureCount += drew ? 1 : 0;
                            plainCount += drew ? 0 : 1;
                        }

                        yield return null;
                    }
                }
            }

            news.PicturesPerSecond = asked;
            news.gameObject.SetActive(true);
            news.Helicopter.gameObject.SetActive(true);
            foreach (BroadcastScreen screen in news.Screens)
            {
                screen.gameObject.SetActive(true);
            }

            for (int state = 0; state < names.Length; state++)
            {
                List<float> taken = frames[state];
                taken.Sort();
                float sum = 0f;
                foreach (float frame in taken)
                {
                    sum += frame;
                }

                float mean = sum / Mathf.Max(1, taken.Count);
                float slow = taken.Count > 0 ? taken[Mathf.Min(taken.Count - 1, (int)(taken.Count * 0.99f))] : 0f;
                Log("[news-cost] quality " + Flow.Graphics.Level + ", " + names[state] + ": " + mean.ToString("F3") + " ms a frame (" + (1000f / Mathf.Max(0.001f, mean)).ToString("F0") + " a second), slowest in a hundred "
                    + slow.ToString("F3") + " ms, over " + taken.Count + " frames");
            }

            double withPicture = pictureFrames / System.Math.Max(1, pictureCount);
            double without = plainFrames / System.Math.Max(1, plainCount);
            Log("[news-cost] quality " + Flow.Graphics.Level + ", one picture (" + news.Feed.width + " x " + news.Feed.height + "): " + (withPicture - without).ToString("F3") + " ms (a frame that draws one takes "
                + withPicture.ToString("F3") + " ms over " + pictureCount + " frames, one that does not " + without.ToString("F3") + " ms over " + plainCount + "), "
                + news.PicturesPerSecond[Flow.Graphics.Level].ToString("F0") + " pictures a second");
            Check(frames[0].Count > 0 && frames[1].Count > 0 && frames[2].Count > 0 && pictureCount > 0, "frames were timed in all three states, and pictures were drawn: " + pictureCount);
            float most = PerfArg("--most", 0f);
            if (most > 0f)
            {
                Check(withPicture - without <= most, "one picture costs no more than " + most.ToString("F2") + " ms at quality " + Flow.Graphics.Level + ": " + (withPicture - without).ToString("F3") + " ms");
            }
        }
    }
}
#endif
