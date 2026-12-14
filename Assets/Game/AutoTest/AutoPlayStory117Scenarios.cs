#if AUTOTEST
using System.Collections;
using SkylineSquabble.Gameplay;
using SkylineSquabble.Networking;
using SkylineSquabble.Presentation;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace SkylineSquabble.AutoTest
{
    /// <summary>
    /// Story 117: a joined player's own pull is foreseen on its machine. "pull-net-host" and "pull-net-client" play
    /// on this PC (the client takes "lag" and "jitter" in milliseconds, and both a "port"). The client:
    /// watches the host pull a building up, which must stay on the screen from the ground to the hand; pulls one up
    /// itself, where the ring must be up within two frames of the key and fill on every frame; lets one go half way,
    /// where the ring must go at once and not come back with the host's late word; and is refused one by the host
    /// (its monster is put nearer the building on its own screen than the host has it), where the ring comes up and
    /// is rolled back.
    /// </summary>
    public sealed partial class AutoPlayDriver
    {
        const string PullTag = "[pull-net] ";

        /// <summary>The ring is up within this many frames of the key: one for the input to be read, one to be drawn.</summary>
        const int PullRingFrames = 2;

        /// <summary>A ring this full is waiting for the host to hand the building over.</summary>
        const float PullRingFull = 0.999f;

        IEnumerator PullNetScenario(bool isHost)
        {
            float lag = PerfArg("--lag", 0f) / 1000f;
            float jitter = PerfArg("--jitter", 0f) / 1000f;
            yield return WaitSeconds(1.5f);
            if (isHost)
            {
                Flow.HostOnline();
            }
            else
            {
                yield return JoinByAddress();
                yield return WaitUntil(() => Flow.Session != null, 20f, "joined");
                if (Flow.Session != null)
                {
                    Flow.Session.LagSecondsForTesting = lag;
                    Flow.Session.LagJitterSecondsForTesting = jitter;
                }
            }

            yield return WaitUntil(() => IsFighting, 40f, CheckerPhaseFighting);
            if (!IsFighting)
            {
                yield break;
            }

            int cap = ApplyFrameCap();
            Log(PullTag + (isHost ? "host" : "client, lag " + (lag * 1000f).ToString("F0") + "+" + (jitter * 1000f).ToString("F0") + " ms each way") + ", frame cap " + cap);
            yield return isHost ? PullNetHost() : PullNetClient(lag);
        }

        /// <summary>Draws at most "fps" frames a second, as a player's screen does; with none given, as fast as it can.</summary>
        static int ApplyFrameCap()
        {
            int cap = Mathf.RoundToInt(PerfArg("--fps", 0f));
            QualitySettings.vSyncCount = 0;
            Application.targetFrameRate = cap > 0 ? cap : -1;
            return cap;
        }

        /// <summary>The ring round the crosshair, shown or not.</summary>
        static Image FindGrabRing()
        {
            foreach (Image image in Resources.FindObjectsOfTypeAll<Image>())
            {
                if (image.name == "Hud_GrabRing" && image.gameObject.scene.IsValid())
                {
                    return image;
                }
            }

            return null;
        }

        /// <summary>
        /// The host comes to stand by the client's monster, waits for it to look, pulls a building up and keeps it:
        /// the client watches. Then it stays while the client does its own pulls.
        /// </summary>
        IEnumerator PullNetHost()
        {
            GameSimulation sim = Flow.Session.Simulation;
            MonsterState mine = sim.Monsters[View.LocalSlot];
            MonsterState them = sim.Monsters[1 - View.LocalSlot];

            // The two start far apart: the host is put by the building nearest the client's monster but one, so the
            // nearest is left for the client.
            int nearest = -1;
            int second = -1;
            float nearestDistance = float.MaxValue;
            float secondDistance = float.MaxValue;
            for (int i = 0; i < Layout.Length; i++)
            {
                if (!View.IsStanding(i) || Layout[i].Size == BuildingSize.Huge)
                {
                    continue;
                }

                float distance = CollisionMath.DistanceToSquare(them.Position, Layout[i].Position, SpecAt(i).FootprintHalfSize);
                if (distance < nearestDistance)
                {
                    second = nearest;
                    secondDistance = nearestDistance;
                    nearest = i;
                    nearestDistance = distance;
                }
                else if (distance < secondDistance)
                {
                    second = i;
                    secondDistance = distance;
                }
            }

            Check(second >= 0, "host: a building near the client's monster to pull up");
            if (second < 0)
            {
                yield break;
            }

            Vector2 away = (Layout[second].Position - them.Position).normalized;
            mine.Position = Layout[second].Position + (away * (SpecAt(second).FootprintHalfSize + Flow.Config.MonsterRadius + 0.6f));
            yield return WaitSeconds(3f);
            yield return WalkBeside(second);
            SetActionButton(true);
            yield return WaitUntil(() => Me.Held == second || !IsFighting, 6f, "host: the building in hand");
            SetActionButton(false);
            Check(Me.Held == second, "host: pulled building " + second + " up for the client to watch");

            // It stays, building in hand, until the client is done and gone.
            yield return WaitUntil(() => Flow.Session == null || Flow.Session.NetworkManager == null || Flow.Session.NetworkManager.ConnectedClientsIds.Count <= 1 || !IsFighting, 80f, "host: the client finished");
            yield return WaitSeconds(0.5f);
        }

        IEnumerator PullNetClient(float lag)
        {
            Image ring = FindGrabRing();
            Check(ring != null, "client: the ring exists");
            if (ring == null)
            {
                yield break;
            }

            yield return PullNetWatchTheHost();
            if (!IsFighting)
            {
                yield break;
            }

            yield return PullNetHeldToTheEnd(ring, lag);
            if (!IsFighting)
            {
                yield break;
            }

            yield return PullNetLetGoHalfWay(ring);
            if (!IsFighting)
            {
                yield break;
            }

            yield return PullNetRefused(ring);
            Log(PullTag + "client done");
        }

        /// <summary>
        /// The host's pull as the client draws it: the building is on the screen on every frame from the ground to the
        /// hand, and it rises on every frame, not thirty times a second.
        /// </summary>
        IEnumerator PullNetWatchTheHost()
        {
            int host = 1 - View.LocalSlot;
            yield return WaitUntil(() => Latest.Monster(host).Grabbing != MonsterState.NoBuilding || !IsFighting, 30f, "client: the host starts its pull");
            int building = Latest.Monster(host).Grabbing;
            if (building == MonsterState.NoBuilding)
            {
                yield break;
            }

            BuildingView view = View.BuildingAt(building);
            Transform body = view.transform;
            AimAt(Layout[building].Position);
            float last = body.position.y;
            int rising = 0;
            int still = 0;
            int hidden = 0;
            int frames = 0;
            bool shot = false;
            float until = Time.realtimeSinceStartup + 6f;
            while (Time.realtimeSinceStartup < until && IsFighting && View.DrawnFrame.Monster(host).Held != building)
            {
                yield return null;
                frames++;
                hidden += view.Body.enabled ? 0 : 1;
                if (View.DrawnFrame.Monster(host).Grabbing == building)
                {
                    rising++;
                    still += Mathf.Abs(body.position.y - last) < 0.00001f ? 1 : 0;
                    if (!shot && View.DrawnFrame.Monster(host).GrabProgress > 0.5f)
                    {
                        shot = true;
                        yield return Screenshot("01-client-watches-the-hosts-pull");
                    }
                }

                last = body.position.y;
            }

            // A few frames more: in the hand, it is still drawn.
            for (int i = 0; i < 20; i++)
            {
                yield return null;
                frames++;
                hidden += view.Body.enabled ? 0 : 1;
            }

            Log(PullTag + "the host's pull on the client: " + frames + " frames, the building off the screen on " + hidden + ", rising on " + rising + ", stood still on " + still);
            Check(View.DrawnFrame.Monster(host).Held == building, "client: the host's building " + building + " reached its hand");
            Check(hidden == 0, "client: the host's building stayed on the screen from the ground to the hand (off it on " + hidden + " frames)");
            Check(rising >= 10 && still * 5 <= rising, "client: it rose on the frames between the host's states too (still on " + still + " of " + rising + ")");
        }

        /// <summary>The client's own pull, held to the end.</summary>
        IEnumerator PullNetHeldToTheEnd(Image ring, float lag)
        {
            int building = NearestStanding(BuildingSize.Large);
            if (building < 0 || EdgeDistance(building) > 60f)
            {
                building = NearestStanding();
            }

            yield return WalkBeside(building);
            NetSession session = Flow.Session;
            int foreseen = session.PullsForeseenForTesting;
            int rolledBack = session.PullRollBacksForTesting;
            Transform body = View.BuildingAt(building).transform;
            float home = body.position.y;
            Check(!ring.gameObject.activeInHierarchy, "client: no ring before the key");

            SetActionButton(true);
            int waited = 0;
            while (!ring.gameObject.activeInHierarchy && waited < 60)
            {
                yield return null;
                waited++;
            }

            Check(waited <= PullRingFrames, "client: the ring is up " + waited + " frames after the key (at most " + PullRingFrames + ")");
            Check(session.PullsForeseenForTesting == foreseen + 1, "client: the pull was foreseen on this machine");
            if (lag > 0.02f)
            {
                Check(Me.Grabbing == MonsterState.NoBuilding, "client: and that before any word of it from the host");
            }

            float last = ring.fillAmount;
            int filling = 0;
            int still = 0;
            int back = 0;
            int full = 0;
            bool shot = false;
            float until = Time.realtimeSinceStartup + 6f;
            while (Time.realtimeSinceStartup < until && IsFighting && Me.Held != building && ring.gameObject.activeInHierarchy)
            {
                yield return null;
                float now = ring.fillAmount;
                if (now >= PullRingFull)
                {
                    full++;
                }
                else
                {
                    filling++;
                    still += now == last ? 1 : 0;
                    back += now < last ? 1 : 0;
                }

                last = now;
                if (!shot && now > 0.5f)
                {
                    shot = true;
                    Check(body.position.y > home + 0.3f, "client: the building comes up with the ring: " + (body.position.y - home).ToString("F2") + " m");
                    yield return Screenshot("02-client-own-pull-half-way");
                    last = ring.fillAmount;
                }
            }

            yield return WaitUntil(() => Me.Held == building || !IsFighting, 2f, "client: the building in hand");
            SetActionButton(false);
            Log(PullTag + "own pull: ring after " + waited + " frames, filling on " + filling + ", stood still on " + still + ", went back on " + back + ", full and waiting for the host on " + full);
            Check(filling >= 10 && still == 0 && back == 0, "client: the ring filled on every frame (still on " + still + ", back on " + back + " of " + filling + ")");
            Check(Me.Held == building, "client: the host handed building " + building + " over");
            Check(session.PullRollBacksForTesting == rolledBack, "client: nothing was rolled back");
            yield return WaitSeconds(0.3f);
            Check(!ring.gameObject.activeInHierarchy, "client: the ring is gone with the building in hand");

            // Thrown away from the host, to have the hands free again.
            Vector2 awayFromHost = Me.Position + ((Me.Position - Latest.Monster(1 - View.LocalSlot).Position).normalized * 14f);
            AimAt(awayFromHost);
            yield return WaitSeconds(0.5f);
            yield return PulseLeftMouse();
            yield return WaitUntil(() => Me.Held == MonsterState.NoBuilding || !IsFighting, 5f, "client: the building thrown away");
            yield return WaitSeconds(1.2f);
        }

        /// <summary>The key let go half way: the ring goes at once and the host's late word of the pull does not bring it back.</summary>
        IEnumerator PullNetLetGoHalfWay(Image ring)
        {
            int building = NearestStanding(BuildingSize.Large);
            if (building < 0 || EdgeDistance(building) > 60f)
            {
                building = NearestStanding();
            }

            yield return WalkBeside(building);
            NetSession session = Flow.Session;
            int rolledBack = session.PullRollBacksForTesting;
            int cancels = Flow.Audio.TimesPlayed(AudioDirector.Cue.GrabCancel);
            Transform body = View.BuildingAt(building).transform;
            float home = body.position.y;

            SetActionButton(true);
            yield return WaitUntil(() => (ring.gameObject.activeInHierarchy && ring.fillAmount >= 0.4f) || !IsFighting, 3f, "client: the ring near half");
            float at = ring.fillAmount;
            SetActionButton(false);
            int waited = 0;
            while (ring.gameObject.activeInHierarchy && waited < 60)
            {
                yield return null;
                waited++;
            }

            Check(waited <= PullRingFrames, "client: let go at " + at.ToString("F2") + ", the ring is gone " + waited + " frames later (at most " + PullRingFrames + ")");
            int cameBack = 0;
            float highest = 0f;
            float until = Time.realtimeSinceStartup + 0.8f;
            while (Time.realtimeSinceStartup < until)
            {
                yield return null;
                cameBack += ring.gameObject.activeInHierarchy ? 1 : 0;
                highest = Mathf.Max(highest, body.position.y - home);
            }

            yield return Screenshot("03-client-let-go");
            Check(cameBack == 0, "client: the host's late word of the pull did not bring the ring back (shown again on " + cameBack + " frames)");
            Check(highest < 0.05f, "client: nor the building up again: " + highest.ToString("F2") + " m");
            Check(Me.Held == MonsterState.NoBuilding && Me.Grabbing == MonsterState.NoBuilding, "client: nothing in hand, and the host has stopped too");
            Check(Flow.Audio.TimesPlayed(AudioDirector.Cue.GrabCancel) == cancels + 1, "client: the cancel was heard once, not again with the host's word: " + (Flow.Audio.TimesPlayed(AudioDirector.Cue.GrabCancel) - cancels));
            Check(session.PullRollBacksForTesting == rolledBack, "client: letting go is not a roll-back");
        }

        /// <summary>
        /// A pull the host refuses: on its own screen the client's monster is put within reach of a building the host
        /// has it out of reach of. The ring comes up at the key and is rolled back when the host's answer comes.
        /// </summary>
        IEnumerator PullNetRefused(Image ring)
        {
            int building = NearestStanding();
            yield return WalkUntil(() => Layout[building].Position, () => EdgeDistance(building) <= Reach + 2.6f, 25f, "near building " + building);
            StopMoving();
            _lookHeight = SpecAt(building).Height * 0.5f;
            AimAt(Layout[building].Position);
            yield return WaitSeconds(0.8f);
            float distance = EdgeDistance(building);
            if (distance <= Reach + 0.5f)
            {
                // Too near already: step back out of reach.
                Vector2 back = Me.Position + ((Me.Position - Layout[building].Position).normalized * 6f);
                yield return WalkUntil(() => back, () => EdgeDistance(building) >= Reach + 1.2f, 6f, "out of reach of building " + building);
                StopMoving();
                AimAt(Layout[building].Position);
                yield return WaitSeconds(0.8f);
                distance = EdgeDistance(building);
            }

            Check(distance > Reach + 0.5f, "client: the host has the monster out of reach: " + distance.ToString("F1") + " m from the wall, reach " + Reach.ToString("F1"));
            NetSession session = Flow.Session;
            int foreseen = session.PullsForeseenForTesting;
            int rolledBack = session.PullRollBacksForTesting;
            int cancels = Flow.Audio.TimesPlayed(AudioDirector.Cue.GrabCancel);
            Transform body = View.BuildingAt(building).transform;
            float home = body.position.y;

            Vector2 toward = (Layout[building].Position - Me.Position).normalized;
            session.OffsetPredictionForTesting(toward * (distance - (Reach - 1.2f)));
            SetActionButton(true);
            int waited = 0;
            while (!ring.gameObject.activeInHierarchy && waited < 30)
            {
                yield return null;
                waited++;
            }

            Check(ring.gameObject.activeInHierarchy && session.PullsForeseenForTesting == foreseen + 1, "client: the ring came up at the key, foreseen (" + waited + " frames)");
            int shown = 0;
            float until = Time.realtimeSinceStartup + 2f;
            while (Time.realtimeSinceStartup < until && ring.gameObject.activeInHierarchy)
            {
                yield return null;
                shown++;
            }

            Log(PullTag + "refused pull: the ring was up for " + shown + " frames before it was rolled back");
            Check(!ring.gameObject.activeInHierarchy, "client: the ring was taken back");
            Check(session.PullRollBacksForTesting == rolledBack + 1, "client: the host refused and the pull was rolled back: " + (session.PullRollBacksForTesting - rolledBack));
            SetActionButton(false);
            yield return WaitSeconds(0.6f);
            yield return Screenshot("04-client-refused");
            Check(Me.Held == MonsterState.NoBuilding && Me.Grabbing == MonsterState.NoBuilding && View.IsStanding(building), "client: the building stands and nothing is in hand");
            Check(Mathf.Abs(body.position.y - home) < 0.05f, "client: and it is back in the ground: " + (body.position.y - home).ToString("F2") + " m");
            Check(Flow.Audio.TimesPlayed(AudioDirector.Cue.GrabCancel) == cancels + 1, "client: the cancel was heard once: " + (Flow.Audio.TimesPlayed(AudioDirector.Cue.GrabCancel) - cancels));
            Check(!ring.gameObject.activeInHierarchy && session.PullStageForTesting == PullStage.None, "client: nothing is foreseen afterwards");
        }

        // ---- "act-net-host" and "act-net-client": the dash, the throw, the hammer and the water gun at the press.

        const string ActTag = "[act-net] ";

        /// <summary>Shown within this many frames of the key: one for the input to be read, one to be drawn.</summary>
        const int ActFrames = 2;

        /// <summary>
        /// Story 117, the rest of what a joined player's own keys do: the dash bar empties at the key and fills on
        /// every frame, the dash is drawn for as long as it lasts here; a building thrown leaves the hand and flies at
        /// the key; the hammer swings and the water gun squirts at the key, once each, and the time ring of what is in
        /// hand moves on every frame. The host stands by and hands the client a hammer and then a water gun.
        /// </summary>
        IEnumerator ActNetScenario(bool isHost)
        {
            float lag = PerfArg("--lag", 0f) / 1000f;
            float jitter = PerfArg("--jitter", 0f) / 1000f;
            yield return WaitSeconds(1.5f);
            if (isHost)
            {
                Flow.HostOnline();
            }
            else
            {
                yield return JoinByAddress();
                yield return WaitUntil(() => Flow.Session != null, 20f, "joined");
                if (Flow.Session != null)
                {
                    Flow.Session.LagSecondsForTesting = lag;
                    Flow.Session.LagJitterSecondsForTesting = jitter;
                }
            }

            yield return WaitUntil(() => IsFighting, 40f, CheckerPhaseFighting);
            if (!IsFighting)
            {
                yield break;
            }

            Flow.Config.GroundItemMax = 0;
            int cap = ApplyFrameCap();
            Log(ActTag + (isHost ? "host" : "client, lag " + (lag * 1000f).ToString("F0") + "+" + (jitter * 1000f).ToString("F0") + " ms each way") + ", frame cap " + cap);
            yield return isHost ? ActNetHost() : ActNetClient(lag);
        }

        IEnumerator ActNetHost()
        {
            GameSimulation sim = Flow.Session.Simulation;
            MonsterState them = sim.Monsters[1 - View.LocalSlot];
            System.Func<bool> gone = () => Flow.Session == null || Flow.Session.NetworkManager == null || Flow.Session.NetworkManager.ConnectedClientsIds.Count <= 1 || !IsFighting;

            // The client dashes and throws two buildings with empty hands first; the second thrown, it is handed a
            // hammer and, that one thrown away, a water gun.
            for (int thrown = 0; thrown < 2; thrown++)
            {
                yield return WaitUntil(() => them.HeldBuilding != MonsterState.NoBuilding || gone(), 60f, "host: the client has a building in hand");
                yield return WaitUntil(() => (them.HeldBuilding == MonsterState.NoBuilding && them.Action == MonsterAction.Free) || gone(), 30f, "host: the client threw it");
            }

            yield return WaitSeconds(3f);
            foreach (GroundItemKind kind in new[] { GroundItemKind.Hammer, GroundItemKind.WaterGun })
            {
                if (gone())
                {
                    yield break;
                }

                sim.SpawnGroundItem(kind, them.Position);
                yield return WaitUntil(() => them.Weapon == (int)kind || gone(), 5f, "host: the client picked the " + kind + " up");
                Check(them.Weapon == (int)kind, "host: the client holds the " + kind);
                yield return WaitUntil(() => them.Weapon == MonsterState.NoItem || gone(), Flow.Config.HandItemSeconds + 5f, "host: the client is done with the " + kind);
                yield return WaitSeconds(1f);
            }

            yield return WaitUntil(gone, 60f, "host: the client finished");
            yield return WaitSeconds(0.5f);
        }

        IEnumerator ActNetClient(float lag)
        {
            yield return WaitSeconds(2f);
            yield return ActNetDash(lag);
            if (!IsFighting)
            {
                yield break;
            }

            yield return ActNetThrow(lag);
            if (!IsFighting)
            {
                yield break;
            }

            yield return ActNetThrowTakenBack();
            if (!IsFighting)
            {
                yield break;
            }

            yield return ActNetHammer(lag);
            if (!IsFighting)
            {
                yield break;
            }

            yield return ActNetWater(lag);
            Log(ActTag + "client done");
        }

        /// <summary>The cooldown the HUD's dash bar is drawn from, in seconds.</summary>
        float DashBarSeconds => MineForeseen.DashCooldown;

        /// <summary>
        /// The local monster as this machine draws it and as the HUD reads it: the host's newest state with what is
        /// foreseen here put in. (<see cref="GameView.DrawnFrame"/> is the picture before that is put in.)
        /// </summary>
        MonsterSnapshot MineForeseen => View.LatestForeseen.Monster(View.LocalSlot);

        /// <summary>
        /// The dash: the bar empties within two frames of the key, fills on every frame, the dash is drawn for as long
        /// as it lasts and heard once; pressed again on the frame the bar is full, the host takes that dash too.
        /// </summary>
        IEnumerator ActNetDash(float lag)
        {
            NetSession session = Flow.Session;
            GameConfig config = Flow.Config;
            int local = View.LocalSlot;
            int refusals = session.DashRefusalsForTesting;
            int heard = Flow.Audio.TimesPlayed(AudioDirector.Cue.Dash);
            Check(DashBarSeconds <= 0f && Me.DashCooldown <= 0f, "client: the dash is free before the key");

            SetKey(Key.W, true);
            yield return WaitSeconds(0.3f);
            SetKey(Key.LeftShift, true);
            int waited = 0;
            while (DashBarSeconds <= 0f && waited < 60)
            {
                yield return null;
                waited++;
            }

            SetKey(Key.LeftShift, false);
            float first = DashBarSeconds;
            Check(waited <= ActFrames && first > config.DashCooldownSeconds - 0.1f, "client: the dash bar empties " + waited + " frames after the key (at most " + ActFrames + "), " + first.ToString("F2") + " s to go");
            if (lag > 0.02f)
            {
                Check(Me.DashCooldown <= 0f, "client: and that before any word of it from the host");
            }

            float last = first;
            int frames = 0;
            int still = 0;
            int back = 0;
            float dashing = 0f;
            bool shot = false;
            float started = Time.realtimeSinceStartup;
            while (DashBarSeconds > 0f && frames < 6000 && IsFighting)
            {
                yield return null;
                float now = DashBarSeconds;
                frames++;
                still += now == last ? 1 : 0;
                back += now > last ? 1 : 0;
                dashing += MineForeseen.Dashing ? Time.unscaledDeltaTime : 0f;
                last = now;
                if (!shot && now < config.DashCooldownSeconds * 0.5f)
                {
                    shot = true;
                    yield return Screenshot("01-client-dash-bar-half-way");
                    last = DashBarSeconds;
                }
            }

            // Pressed again on the very frame the bar is full: the host must take it.
            SetKey(Key.LeftShift, true);
            float took = Time.realtimeSinceStartup - started;
            yield return null;
            yield return null;
            SetKey(Key.LeftShift, false);
            Log(ActTag + "dash: bar after " + waited + " frames, filling on " + frames + ", stood still on " + still + ", went back on " + back + ", full after " + took.ToString("F2") + " s (cooldown " + config.DashCooldownSeconds.ToString("F2")
                + "), drawn dashing for " + (dashing * 1000f).ToString("F0") + " ms (lasts " + (config.DashSeconds * 1000f).ToString("F0") + "), round trip " + (session.LeadSecondsForTesting * 1000f).ToString("F0") + " ms, corrections " + session.DashCorrectionsForTesting);
            Check(frames >= 20 && still == 0 && back == 0, "client: the dash bar filled on every frame (still on " + still + ", back on " + back + " of " + frames + ")");
            Check(Mathf.Abs(took - config.DashCooldownSeconds) < 0.25f, "client: it was full " + took.ToString("F2") + " s after the key (cooldown " + config.DashCooldownSeconds.ToString("F2") + " s)");
            Check(Mathf.Abs(dashing - config.DashSeconds) < 0.06f, "client: the dash was drawn for as long as it lasts here: " + (dashing * 1000f).ToString("F0") + " ms of " + (config.DashSeconds * 1000f).ToString("F0"));
            yield return WaitSeconds(0.6f);
            SetKey(Key.W, false);
            Check(session.DashRefusalsForTesting == refusals, "client: the host refused neither dash: " + (session.DashRefusalsForTesting - refusals));
            Check(Me.DashCooldown > 0f && DashBarSeconds > 0f, "client: the dash pressed as the bar filled was taken by the host: its cooldown runs, " + Me.DashCooldown.ToString("F2") + " s");
            Check(Flow.Audio.TimesPlayed(AudioDirector.Cue.Dash) == heard + 2, "client: each dash was heard once, not again with the host's word: " + (Flow.Audio.TimesPlayed(AudioDirector.Cue.Dash) - heard) + " for 2");
            yield return WaitSeconds(config.DashCooldownSeconds);
        }

        /// <summary>
        /// The throw: within two frames of the key the building is out of the hand and in flight, before the host
        /// has said anything; the host's word names that flight and draws no second one; it comes down with the
        /// host's landing and is heard once.
        /// </summary>
        IEnumerator ActNetThrow(float lag)
        {
            NetSession session = Flow.Session;
            int local = View.LocalSlot;
            int building = NearestStanding();
            yield return WalkBeside(building);
            SetActionButton(true);
            yield return WaitUntil(() => Me.Held == building || !IsFighting, 8f, "client: building " + building + " in hand");
            SetActionButton(false);
            if (Me.Held != building)
            {
                yield break;
            }

            Vector2 target = Me.Position + ((Me.Position - Latest.Monster(1 - local).Position).normalized * 14f);
            AimAt(target);
            yield return WaitSeconds(0.8f);
            int thrown = View.ForeseenThrows;
            int named = View.ForeseenThrowsNamed;
            int rolledBack = session.ThrowRollBacksForTesting;
            int heard = Flow.Audio.TimesPlayed(AudioDirector.Cue.Throw);
            int actions = View.Monsters[local].ActionCount;

            SetActionButton(true);
            int waited = 0;
            while (View.ForeseenThrows == thrown && waited < 60)
            {
                yield return null;
                waited++;
            }

            float pressed = Time.realtimeSinceStartup;
            SetActionButton(false);
            Check(waited <= ActFrames, "client: the throw is shown " + waited + " frames after the key (at most " + ActFrames + ")");
            yield return null;
            Check(MineForeseen.Held == MonsterState.NoBuilding && View.IsFlyingForTesting(building), "client: the building is out of the hand and in flight");
            Check(View.Monsters[local].ActionCount == actions + 1, "client: and the arm throws");
            if (lag > 0.02f)
            {
                Check(Me.Held == building, "client: all that before any word of it from the host");
            }

            int inHand = 0;
            bool shot = false;
            float until = Time.realtimeSinceStartup + 5f;
            while (Time.realtimeSinceStartup < until && View.IsFlyingForTesting(building) && IsFighting)
            {
                yield return null;
                inHand += MineForeseen.Held == building ? 1 : 0;
                if (!shot && Time.realtimeSinceStartup - pressed > 0.2f)
                {
                    shot = true;
                    yield return Screenshot("02-client-throw-in-flight");
                }
            }

            float flew = Time.realtimeSinceStartup - pressed;
            Check(!View.IsFlyingForTesting(building), "client: it came down, " + flew.ToString("F2") + " s after the key");
            yield return WaitSeconds(0.6f);
            Log(ActTag + "throw: shown after " + waited + " frames, in flight for " + flew.ToString("F2") + " s, back in the hand on " + inHand + " frames, named " + (View.ForeseenThrowsNamed - named) + " of " + (View.ForeseenThrows - thrown));
            Check(View.ForeseenThrows == thrown + 1 && View.ForeseenThrowsNamed == named + 1, "client: the host's word named the flight shown, and drew no second one");
            Check(inHand == 0, "client: the building was never drawn back in the hand (on " + inHand + " frames)");
            Check(session.ThrowRollBacksForTesting == rolledBack, "client: nothing was taken back");
            Check(Flow.Audio.TimesPlayed(AudioDirector.Cue.Throw) == heard + 1, "client: the throw was heard once: " + (Flow.Audio.TimesPlayed(AudioDirector.Cue.Throw) - heard));
            Check(View.Monsters[local].ActionCount == actions + 1, "client: and thrown once: " + (View.Monsters[local].ActionCount - actions));
            Check(Me.Held == MonsterState.NoBuilding && Me.Action == (byte)MonsterAction.Free, "client: the host has thrown it too");
            StopMoving();
        }

        /// <summary>
        /// A throw the host does not make (the press is lost on the way): the building flies at the key, and is back
        /// in the hand once the host's states have passed the press with the building still held. The next throw goes.
        /// </summary>
        IEnumerator ActNetThrowTakenBack()
        {
            NetSession session = Flow.Session;
            int local = View.LocalSlot;
            yield return WaitSeconds(1.2f);
            int building = NearestStanding();
            yield return WalkBeside(building);
            SetActionButton(true);
            yield return WaitUntil(() => Me.Held == building || !IsFighting, 8f, "client: building " + building + " in hand");
            SetActionButton(false);
            if (Me.Held != building)
            {
                yield break;
            }

            Vector2 target = Me.Position + ((Me.Position - Latest.Monster(1 - local).Position).normalized * 14f);
            AimAt(target);
            yield return WaitSeconds(0.8f);
            int thrown = View.ForeseenThrows;
            int named = View.ForeseenThrowsNamed;
            int rolledBack = session.ThrowRollBacksForTesting;

            session.LoseNextActionForTesting = true;
            SetActionButton(true);
            int waited = 0;
            while (View.ForeseenThrows == thrown && waited < 60)
            {
                yield return null;
                waited++;
            }

            // Looked at on the frame it is shown: with no delay the host's next state takes it back a frame or two later.
            SetActionButton(false);
            Check(waited <= ActFrames && View.IsFlyingForTesting(building) && MineForeseen.Held == MonsterState.NoBuilding, "client: the throw the host will not make is shown at the key all the same (" + waited + " frames)");
            int flying = 0;
            float until = Time.realtimeSinceStartup + 2f;
            while (Time.realtimeSinceStartup < until && View.IsFlyingForTesting(building))
            {
                yield return null;
                flying++;
            }

            Log(ActTag + "throw taken back: in flight for " + flying + " frames before the host's states showed it still in hand");
            Check(session.ThrowRollBacksForTesting == rolledBack + 1, "client: the host did not throw, and the throw was taken back: " + (session.ThrowRollBacksForTesting - rolledBack));
            Check(!View.IsFlyingForTesting(building) && MineForeseen.Held == building && Me.Held == building, "client: the building is back in the hand");
            Check(View.ForeseenThrowsNamed == named, "client: no word of a throw came from the host");
            yield return WaitSeconds(0.4f);
            yield return Screenshot("05-client-throw-taken-back");

            // The next press goes through: thrown at the key, and by the host.
            thrown = View.ForeseenThrows;
            SetActionButton(true);
            yield return null;
            yield return null;
            yield return null;
            SetActionButton(false);
            Check(View.ForeseenThrows == thrown + 1 && View.IsFlyingForTesting(building), "client: the next throw is shown at the key");
            yield return WaitUntil(() => (Me.Held == MonsterState.NoBuilding && !View.IsFlyingForTesting(building)) || !IsFighting, 5f, "client: the host threw it and it came down");
            yield return WaitSeconds(0.5f);
            Check(View.ForeseenThrowsNamed == named + 1 && session.ThrowRollBacksForTesting == rolledBack + 1, "client: that one the host made, and nothing more was taken back");
            StopMoving();
        }

        /// <summary>The time ring of what is in hand moves on every frame, not ten times a second.</summary>
        IEnumerator ActNetHandRing(string what)
        {
            float last = Ui.HandTimeFill;
            int frames = 0;
            int still = 0;
            int back = 0;
            float until = Time.realtimeSinceStartup + 1f;
            while (Time.realtimeSinceStartup < until)
            {
                yield return null;
                float now = Ui.HandTimeFill;
                frames++;
                still += now == last ? 1 : 0;
                back += now > last ? 1 : 0;
                last = now;
            }

            Log(ActTag + "time ring of the " + what + ": " + frames + " frames, stood still on " + still + ", went back on " + back);
            Check(Ui.HandTimeShown && frames >= 20 && still * 10 <= frames && back == 0, "client: the time ring of the " + what + " moved on every frame (still on " + still + ", back on " + back + " of " + frames + ")");
        }

        /// <summary>The hammer: it swings within two frames of the key, once, and the host counts the swing.</summary>
        IEnumerator ActNetHammer(float lag)
        {
            int local = View.LocalSlot;
            yield return WaitUntil(() => Me.Weapon == (int)GroundItemKind.Hammer || !IsFighting, 25f, "client: the hammer in hand");
            if (Me.Weapon != (int)GroundItemKind.Hammer)
            {
                yield break;
            }

            yield return WaitSeconds(0.4f);
            yield return ActNetHandRing("hammer");
            MonsterView body = View.Monsters[local];
            for (int swing = 0; swing < 3 && Me.Weapon == (int)GroundItemKind.Hammer && Me.WeaponUses > 1; swing++)
            {
                int actions = body.ActionCount;
                int uses = Me.WeaponUses;
                SetActionButton(true);
                int waited = 0;
                while (body.ActionCount == actions && waited < 60)
                {
                    yield return null;
                    waited++;
                }

                SetActionButton(false);
                Check(waited <= ActFrames, "client: the hammer swings " + waited + " frames after the key (at most " + ActFrames + ")");
                if (lag > 0.02f)
                {
                    Check(Me.WeaponUses == uses, "client: and that before any word of it from the host");
                }

                if (swing == 0)
                {
                    yield return WaitSeconds(0.12f);
                    yield return Screenshot("03-client-hammer-swing");
                }

                yield return WaitSeconds(Flow.Config.HammerCooldownSeconds + 0.4f);
                Check(body.ActionCount == actions + 1, "client: one swing, not a second with the host's word: " + (body.ActionCount - actions));
                Check(Me.WeaponUses == uses - 1, "client: the host counted the swing: " + uses + " to " + Me.WeaponUses);
            }

            yield return PulseKey(Key.Q);
            yield return WaitUntil(() => Me.Weapon == MonsterState.NoItem || !IsFighting, 4f, "client: the hammer thrown away");
        }

        /// <summary>
        /// The water gun: a stream leaves it within two frames of the key; the host's word names that stream and
        /// draws no second one, and it is heard once.
        /// </summary>
        IEnumerator ActNetWater(float lag)
        {
            int local = View.LocalSlot;
            yield return WaitUntil(() => Me.Weapon == (int)GroundItemKind.WaterGun || !IsFighting, 25f, "client: the water gun in hand");
            if (Me.Weapon != (int)GroundItemKind.WaterGun)
            {
                yield break;
            }

            HeldWeaponsView weapons = View.HeldWeapons;
            _lookHeight = 0f;
            AimAt(Me.Position + ((Me.Position - Latest.Monster(1 - local).Position).normalized * 9f));
            yield return WaitSeconds(0.8f);
            yield return ActNetHandRing("water gun");
            for (int shot = 0; shot < 3 && Me.Weapon == (int)GroundItemKind.WaterGun && Me.WeaponUses > 1; shot++)
            {
                int foreseen = weapons.ForeseenShots;
                int named = weapons.ForeseenShotsNamed;
                int drawn = weapons.DropsDrawn;
                int heard = Flow.Audio.TimesPlayed(AudioDirector.Cue.Squirt);
                int uses = Me.WeaponUses;
                SetActionButton(true);
                int waited = 0;
                while (weapons.ForeseenShots == foreseen && waited < 60)
                {
                    yield return null;
                    waited++;
                }

                SetActionButton(false);
                Check(waited <= ActFrames && weapons.DropsInFlight >= 1, "client: a stream leaves the gun " + waited + " frames after the key (at most " + ActFrames + ")");
                if (lag > 0.02f)
                {
                    Check(Me.WeaponUses == uses, "client: and that before any word of it from the host");
                }

                if (shot == 0)
                {
                    yield return WaitSeconds(0.08f);
                    yield return Screenshot("04-client-water-at-the-key");
                }

                yield return WaitSeconds(Flow.Config.WaterIntervalSeconds + 0.5f);
                Check(weapons.ForeseenShotsNamed == named + 1, "client: the host's word named the stream shown: " + (weapons.ForeseenShotsNamed - named));
                Check(weapons.DropsDrawn == drawn + 1, "client: one stream, not a second with the host's word: " + (weapons.DropsDrawn - drawn));
                Check(Flow.Audio.TimesPlayed(AudioDirector.Cue.Squirt) == heard + 1, "client: and heard once: " + (Flow.Audio.TimesPlayed(AudioDirector.Cue.Squirt) - heard));
                Check(Me.WeaponUses == uses - 1, "client: the host counted the shot: " + uses + " to " + Me.WeaponUses);
            }

            yield return WaitSeconds(1.2f);
            Check(weapons.DropsInFlight == 0, "client: no stream is left hanging: " + weapons.DropsInFlight);
            yield return PulseKey(Key.Q);
            yield return WaitUntil(() => Me.Weapon == MonsterState.NoItem || !IsFighting, 4f, "client: the water gun thrown away");
        }
    }
}
#endif
