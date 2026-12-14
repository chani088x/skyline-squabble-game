#if AUTOTEST
using System.Collections;
using SkylineSquabble.App;
using SkylineSquabble.Gameplay;
using SkylineSquabble.Presentation;
using UnityEngine;

namespace SkylineSquabble.AutoTest
{
    /// <summary>
    /// Story 114 (feedback 2026-12-06): watching after a fall. "spectate" plays alone against the computer
    /// ("--players" 3 or 4, "touch=1" for the on-screen controller): the local monster is knocked out by the one
    /// farthest from it, and the view goes at once to that one, with the controls put away, two arrows and its name in
    /// its colour. The arrows (or the mouse buttons) step through the monsters standing, the view turns and zooms, and
    /// in a game of four the view moves on when the one watched falls. When the last one stands, the winner view
    /// takes over. "spectate-net-host" with two "spectate-net-client" (one "--role watch", one "--role knock") does
    /// the same for a guest in an online room of three.
    /// </summary>
    public sealed partial class AutoPlayDriver
    {
        const float WatchSettleSeconds = 0.6f;

        /// <summary>The followed monster stands this near the middle of the screen across, and the camera this near it.</summary>
        const float WatchedOnScreenSlack = 0.22f;
        const float WatchedFarthestView = 34f;

        /// <summary>How low on the screen the followed monster may stand, and how low when a building holds the camera in.</summary>
        const float WatchedLowest = 0.1f;
        const float WatchedLowestHeldIn = -0.25f;

        /// <summary>The camera counts as held in when it is nearer than this share of its own distance.</summary>
        const float WatchedHeldIn = 0.75f;

        const string WatcherName = "WATCHER";
        const string KnockerName = "KNOCKER";
        const string WatchHostName = "HOST";

        /// <summary>A blow that knocks anyone out at once.</summary>
        float KnockoutBlow => Flow.Config.MaxHealth * 3f;

        IEnumerator SpectateScenario()
        {
            int players = int.TryParse(Arg("--players"), out int wanted) ? Mathf.Clamp(wanted, 3, 4) : 3;
            bool touch = Ui.TouchActive;
            Flow.AiCreated += brain => brain.Passive = true;
            yield return WaitSeconds(1.5f);
            yield return ClickButton("Btn_SoloSetup");
            yield return WaitSeconds(0.3f);
            for (int more = 2; more < players; more++)
            {
                yield return ClickButton("Btn_SoloPlayersNext");
            }

            Check(Flow.Settings.SoloPlayers == players, "a game of " + players + " against the computer");
            yield return ClickButton("Btn_SoloStart");
            yield return WaitUntil(() => IsFighting, 15f, CheckerPhaseFighting);
            yield return WaitSeconds(1f);

            GameSimulation sim = Flow.Session.Simulation;
            int mine = View.LocalSlot;
            Check(sim.PlayerCount == players, "the game has " + players + ": " + sim.PlayerCount);
            Check(!View.Spectate.Active && View.CameraSlot == mine && Ui.CrosshairShown && !Ui.WatchArrowsShown, "standing, the view is its own, with the crosshair and no arrows");

            // Knocked out by the one farthest away, so the view's first pick is not simply the nearest.
            int knocker = StandingBy(sim, mine, true);
            int nearest = StandingBy(sim, mine, false);
            Check(knocker != nearest, "the knocker (" + knocker + ") is not the nearest (" + nearest + ")");
            yield return Screenshot("01-standing");
            sim.StrikeForTesting(mine, knocker, KnockoutBlow);
            yield return WaitSeconds(WatchSettleSeconds);
            Check(Latest.MatchPhase == MatchPhase.Fighting && Latest.Monster(mine).Health <= 0f, "knocked out, and the others fight on");
            Check(View.Spectate.Watched == knocker && View.CameraSlot == knocker, "the view went at once to the one that did it: " + View.Spectate.Watched);
            CheckFollows(knocker, "the knocker");
            CheckWatchHud(knocker, touch);
            CheckUiFitsScreen("watching");
            yield return Screenshot("02-watch-knocker");

            yield return WaitSeconds(3f);
            Check(Ui.WatchNameShown.Length == 0 && Ui.WatchArrowsShown, "the name goes after a moment; the arrows stay");

            // Next, and back.
            int next = StandingBeside(knocker, mine, 1);
            yield return StepWatch(true, touch);
            Check(View.Spectate.Watched == next, "the next standing one: " + View.Spectate.Watched + " (wanted " + next + ")");
            Check(Ui.WatchNameShown == Flow.DisplayName(next), "its name shows: " + Ui.WatchNameShown);
            CheckFollows(next, "the next one");
            yield return Screenshot("03-watch-next");
            yield return StepWatch(false, touch);
            Check(View.Spectate.Watched == knocker, "and back: " + View.Spectate.Watched);

            if (!touch)
            {
                // The view turns and zooms as it does in play.
                float yaw = Flow.LocalInput.Yaw;
                // The zoom is read rather than the distance: a building behind can hold the camera in either way.
                float zoom = View.CameraRig.ZoomFactor;
                _lookBurst = new Vector2(500f, 0f);
                yield return WaitSeconds(0.2f);
                _scrollBurst = 1f;
                yield return WaitSeconds(1.2f);
                Check(Mathf.Abs(Mathf.DeltaAngle(yaw, Flow.LocalInput.Yaw)) > 10f, "the mouse turns the view: " + yaw.ToString("F0") + " -> " + Flow.LocalInput.Yaw.ToString("F0"));
                Check(View.CameraRig.ZoomFactor < zoom - 0.01f, "and the wheel zooms: " + zoom.ToString("F2") + " -> " + View.CameraRig.ZoomFactor.ToString("F2"));
                Check(Mathf.Abs(View.CameraRig.ShownZoom - View.CameraRig.ZoomFactor) < 0.01f, "the view eases to it: " + View.CameraRig.ShownZoom.ToString("F2"));
                CheckFollows(knocker, "the knocker, turned");
                yield return Screenshot("04-turned-and-zoomed");
            }

            if (players > 3)
            {
                // The one watched falls: the view moves on to the next standing one by itself.
                int after = StandingBeside(knocker, mine, 1, knocker);
                sim.StrikeForTesting(knocker, knocker, KnockoutBlow);
                yield return WaitSeconds(WatchSettleSeconds);
                Check(Latest.MatchPhase == MatchPhase.Fighting, "two still fight");
                Check(View.Spectate.Watched == after, "the one watched fell: the view moved on to " + View.Spectate.Watched + " (wanted " + after + ")");
                Check(Ui.WatchNameShown == Flow.DisplayName(after), "with its name");
                CheckFollows(after, "the next one, after the fall");
                yield return Screenshot("05-moved-on");
            }

            // The one watched falls with one left standing: the round ends and the winner view takes over.
            int last = StandingBeside(View.Spectate.Watched, mine, 1, View.Spectate.Watched);
            sim.StrikeForTesting(View.Spectate.Watched, last, KnockoutBlow);
            yield return WaitUntil(() => Latest.MatchPhase == MatchPhase.Finished, 3f, "the last one standing");
            yield return WaitSeconds(1.5f);
            Check(Latest.Winner == last, "the last one standing won: " + Latest.Winner);
            Check(!View.Spectate.Active && !Ui.WatchArrowsShown, "nothing is watched once the round is over");
            Vector3 winner = View.MainCamera.WorldToViewportPoint(View.Monsters[last].transform.position + Vector3.up * 6f);
            Check(winner.z > 0f && Mathf.Abs(winner.x - 0.5f) < 0.3f && (View.MainCamera.transform.position - View.Monsters[last].transform.position).magnitude < 40f,
                "the winner view shows the winner: " + winner.ToString("F2"));
            yield return Screenshot("06-winner");
        }

        /// <summary>
        /// A guest in an online room of three. The host knocks the watcher out by the knocker's hand, with itself the
        /// nearer; the watcher's view goes to the knocker, steps to the host and back, and when the host knocks the
        /// knocker out too, shows the winner.
        /// </summary>
        IEnumerator SpectateNetHostScenario()
        {
            Flow.Settings.PlayerName = WatchHostName;
            yield return WaitSeconds(1.5f);
            yield return ClickButton("Btn_Host");
            yield return WaitUntil(() => Flow.State == AppState.Lobby, 8f, "the lobby");
            yield return WaitUntil(() => Flow.Session.PresentCount == 3, 40f, "two guests joined");
            Flow.SetRoomSize(3);
            yield return WaitSeconds(0.5f);
            yield return ClickButton("Btn_Ready");
            yield return WaitUntil(() => IsFighting, 40f, "the game of three");
            yield return WaitSeconds(2.5f);

            GameSimulation sim = Flow.Session.Simulation;
            int mine = View.LocalSlot;
            int watcher = SlotNamed(WatcherName);
            int knocker = SlotNamed(KnockerName);
            Check(sim.PlayerCount == 3 && watcher >= 0 && knocker >= 0, "three play: watcher " + watcher + ", knocker " + knocker);
            if (watcher < 0 || knocker < 0)
            {
                yield break;
            }

            // The host stands beside the watcher, so the nearest is not the one that knocks it out.
            Vector2 toward = (sim.Monsters[knocker].Position - sim.Monsters[watcher].Position).normalized;
            sim.Monsters[mine].Position = sim.Monsters[watcher].Position - (toward * (Flow.Config.MonsterRadius * 2.5f));
            yield return WaitSeconds(0.5f);
            Log("[watch] host " + mine + " at " + sim.Monsters[mine].Position + ", watcher " + watcher + " at " + sim.Monsters[watcher].Position + ", knocker " + knocker + " at " + sim.Monsters[knocker].Position);
            sim.StrikeForTesting(watcher, knocker, KnockoutBlow);
            yield return WaitSeconds(1f);
            Check(sim.Phase == MatchPhase.Fighting && sim.Monsters[watcher].Health <= 0f, "the watcher is down and two fight on");
            Check(!View.Spectate.Active, "the host, standing, watches nobody");

            // Time for the watcher to look round, then the round ends with the host the winner.
            yield return WaitSeconds(16f);
            sim.StrikeForTesting(knocker, mine, KnockoutBlow);
            yield return WaitUntil(() => Latest.MatchPhase == MatchPhase.Finished, 3f, "the host wins");
            yield return WaitSeconds(12f);
        }

        IEnumerator SpectateNetClientScenario()
        {
            bool watches = Arg("--role") == "watch";
            Flow.Settings.PlayerName = watches ? WatcherName : KnockerName;
            yield return WaitSeconds(1.5f);
            yield return JoinByAddress();
            yield return WaitUntil(() => Flow.State == AppState.Lobby && Flow.Session != null && Flow.Session.LocalSlot >= 0, 20f, "in the lobby");
            yield return WaitSeconds(watches ? 5f : 3f);
            yield return ClickButton("Btn_Ready");
            yield return WaitUntil(() => IsFighting, 40f, "the game of three");
            Check(Latest.Count == 3, "a game of three here too");
            int mine = View.LocalSlot;
            if (!watches)
            {
                yield return WaitUntil(() => Latest.MatchPhase == MatchPhase.Finished, 60f, "the round over");
                Check(!View.Spectate.Active, "standing to the end, it watched nobody");
                yield return WaitSeconds(2f);
                yield break;
            }

            yield return WaitUntil(() => Latest.Monster(mine).Health <= 0f, 40f, "knocked out by the host's hand");
            yield return WaitSeconds(WatchSettleSeconds + 0.4f);
            int knocker = SlotNamed(KnockerName);
            int host = SlotNamed(WatchHostName);
            Log("[watch] guest " + mine + " fell at " + Latest.Monster(mine).Position + "; host " + host + " at " + Latest.Monster(host).Position + ", knocker " + knocker + " at " + Latest.Monster(knocker).Position);
            Check(Latest.MatchPhase == MatchPhase.Fighting, "the other two fight on");
            Check(View.Spectate.Watched == knocker, "the guest's view went to the one that knocked it out: " + View.Spectate.Watched + " (knocker " + knocker + ", host " + host + ")");
            CheckFollows(knocker, "the knocker, on the guest's screen");
            CheckWatchHud(knocker, Ui.TouchActive);
            yield return Screenshot("01-guest-watches-knocker");

            yield return StepWatch(true, Ui.TouchActive);
            Check(View.Spectate.Watched == host, "next: the host: " + View.Spectate.Watched);
            CheckFollows(host, "the host, on the guest's screen");
            yield return Screenshot("02-guest-watches-host");
            yield return StepWatch(false, Ui.TouchActive);
            Check(View.Spectate.Watched == knocker, "and back to the knocker");
            Check(Latest.Monster(mine).Health <= 0f && Latest.MatchPhase == MatchPhase.Fighting, "the presses did nothing else");

            yield return WaitUntil(() => Latest.MatchPhase == MatchPhase.Finished, 40f, "the round over");
            yield return WaitSeconds(1.5f);
            Check(Latest.Winner == host, "the host won");
            Check(!View.Spectate.Active, "nothing is watched once the round is over");
            Vector3 winner = View.MainCamera.WorldToViewportPoint(View.Monsters[host].transform.position + Vector3.up * 6f);
            Check(winner.z > 0f && Mathf.Abs(winner.x - 0.5f) < 0.3f, "the winner view shows the host: " + winner.ToString("F2"));
            yield return Screenshot("03-guest-winner");
        }

        /// <summary>The standing monster other than <paramref name="self"/> farthest from it (or nearest).</summary>
        int StandingBy(GameSimulation sim, int self, bool farthest)
        {
            int best = -1;
            float bestDistance = farthest ? -1f : float.MaxValue;
            for (int slot = 0; slot < sim.PlayerCount; slot++)
            {
                if (slot == self || sim.Monsters[slot].Health <= 0f)
                {
                    continue;
                }

                float distance = (sim.Monsters[slot].Position - sim.Monsters[self].Position).sqrMagnitude;
                // Spawn places are drawn at random and two opponents can stand equally far away: of those, the
                // farthest is the later seat and the nearest the earlier, so the two picks still differ.
                if (farthest ? distance >= bestDistance : distance < bestDistance)
                {
                    bestDistance = distance;
                    best = slot;
                }
            }

            return best;
        }

        /// <summary>The first monster after <paramref name="from"/> in seat order, going round, that stands and is neither self nor <paramref name="skip"/>.</summary>
        int StandingBeside(int from, int self, int direction, int skip = -1)
        {
            int count = Latest.MonsterCount;
            for (int i = 1; i <= count; i++)
            {
                int slot = ((from + (direction * i)) % count + count) % count;
                if (slot != self && slot != skip && Latest.Monster(slot).Health > 0f)
                {
                    return slot;
                }
            }

            return -1;
        }

        int SlotNamed(string name)
        {
            for (int slot = 0; slot < Latest.MonsterCount; slot++)
            {
                if (Flow.DisplayName(slot) == name)
                {
                    return slot;
                }
            }

            return -1;
        }

        /// <summary>One press of a step: the arrow on the controller, or the mouse's right (next) or left (back) button.</summary>
        IEnumerator StepWatch(bool next, bool touch)
        {
            if (touch)
            {
                yield return ClickButton(next ? "Hud_WatchNext" : "Hud_WatchPrevious");
            }
            else
            {
                if (next)
                {
                    _rightButton = true;
                }
                else
                {
                    _leftButton = true;
                }

                yield return null;
                yield return null;
                _rightButton = false;
                _leftButton = false;
                yield return null;
                yield return null;
            }

            yield return WaitSeconds(0.4f);
        }

        /// <summary>The view rides behind the monster: near it, which stands in front near the middle across.</summary>
        void CheckFollows(int slot, string what)
        {
            Transform followed = View.Monsters[slot].transform;
            Vector3 seen = View.MainCamera.WorldToViewportPoint(followed.position + (Vector3.up * 5f));
            float distance = (View.MainCamera.transform.position - followed.position).magnitude;

            // A building behind the monster holds the camera in close over its shoulders, as it does in play: the
            // monster then stands at the foot of the screen, or just under it.
            bool heldIn = View.CameraRig.CurrentFollowDistance < View.CameraRig.FollowDistance * WatchedHeldIn;
            float lowest = heldIn ? WatchedLowestHeldIn : WatchedLowest;
            Check(seen.z > 0f && Mathf.Abs(seen.x - 0.5f) < WatchedOnScreenSlack && seen.y > lowest && seen.y < 0.95f && distance < WatchedFarthestView,
                "the view follows " + what + ": on screen " + seen.ToString("F2") + ", " + distance.ToString("F1") + " m away" + (heldIn ? ", the camera held in" : string.Empty));
        }

        /// <summary>The controls put away, the arrows up and the followed one's name in its player's colour.</summary>
        void CheckWatchHud(int slot, bool touch)
        {
            Check(!Ui.CrosshairShown && !IsShown("Hud_Crosshair"), "no crosshair");
            Check(Ui.WatchArrowsShown && IsShown("Hud_WatchPrevious") && IsShown("Hud_WatchNext"), "the two arrows");
            Check(Ui.WatchNameShown == Flow.DisplayName(slot), "the name of the one watched: " + Ui.WatchNameShown);
            Color colour = PlayerColors.Of(View.ColourOf(slot), Flow.Settings.ColorAssist);
            Check(((Vector4)(Ui.WatchNameColour - colour)).magnitude < 0.01f, "in its player's colour");
            if (touch)
            {
                Check(!IsShown("Touch_Action") && !IsShown("Touch_Jump") && !IsShown("Touch_Dash") && !IsShown("Touch_Slap") && !IsShown("Touch_StickZone"),
                    "the controller's buttons and stick are put away");
                Check(IsShown("Touch_Pause"), "the pause stays");
            }
            else
            {
                Check(!IsShown("Hud_DashPlate"), "the dash bar is put away");
            }
        }
    }
}
#endif
