#if AUTOTEST
using System.Collections;
using SkylineSquabble.AI;
using SkylineSquabble.App;
using SkylineSquabble.Gameplay;
using SkylineSquabble.Networking;
using SkylineSquabble.Presentation;
using SkylineSquabble.UI;
using UnityEngine;

namespace SkylineSquabble.AutoTest
{
    /// <summary>
    /// Story 074: a monster pulls a defence tank up and fires its five shells. Alone: aim at a tank, pull it
    /// up, see the shells left, hit a still opponent five times for ten each, watch the tank break in hand
    /// and come back on its route. The computer opponent does it too. And in a LAN match the client's
    /// monster takes a tank and its shells hurt the host's.
    /// </summary>
    public sealed partial class AutoPlayDriver
    {
        /// <summary>How far a tank is put from the monster that is to pull it up.</summary>
        const float TankBeside = 6f;

        IEnumerator DefenceGrabScenario()
        {
            yield return StartDefenceMatch();
            DefenceConfig defence = Force.Config;
            GameConfig game = Flow.Config;
            defence.RespawnSeconds = 4f;
            int mine = View.LocalSlot;
            DefenceTank tank = Force.Tanks[0];
            Force.BenchAllExcept(tank);
            HideMonsters();
            Vector2 stand = RoadPoint(0f);
            SimMe.Position = stand;
            tank.PlaceForTesting(stand + (Vector2.right * TankBeside), 0f);
            tank.HoldPosition = true;
            tank.Calm();

            // Looking along the road toward the tank: facing away, the camera behind would have it underfoot.
            yield return StandInTheOpen(Vector2.right);
            SimMe.Position = stand;

            // Aimed at, the tank is what the action button would pull up.
            AimAt(tank.Position);
            yield return WaitSeconds(0.6f);
            Check(Ui.Offered == GameUI.OfferedAction.Grab && Ui.OfferedTank == tank.Id, "aiming at a tank in reach offers to pull it up: " + Ui.Offered + " " + Ui.OfferedTank
                + " (crosshair at " + Flow.LocalInput.LastAim + ", " + TankTargeting.AimDistance(Flow.LocalInput.LastAim, tank.Position, game.TankHalfLength).ToString("F2") + " m off the tank)");

            // The tank the grab would take is outlined like a building (story 096).
            Check(tank.Targeted, "the tank the crosshair is on is outlined");
            yield return Screenshot("00-tank-outlined");
            yield return PulseLeftMouse();
            yield return WaitUntil(() => SimMe.HeldTank == tank.Id, 2f, "pulled the tank up");
            Check(SimMe.HeldTank == tank.Id && SimMe.TankShots == game.TankShots, "the tank is in hand with " + SimMe.TankShots + " shells");
            yield return WaitSeconds(0.3f);
            Check(tank.CarriedBy == mine && tank.State == AlertState.Disabled, "the tank stops and rides in the monster's hands");
            Check(IsShown("Hud_TankShots") && UiText("Hud_TankShots") == string.Format(Strings.TankShotsFormat, game.TankShots), "the HUD shows the shells left: " + UiText("Hud_TankShots"));
            Check(Ui.Offered == GameUI.OfferedAction.Shoot, "with a tank in hand the action button shoots");
            float myHealth = SimMe.Health;

            // The opponent stands still 25 m down the road; five shells at it.
            Vector2 target = stand + (Vector2.left * 25f);
            SimFoe.Position = target;
            AimAt(target);
            yield return WaitSeconds(0.7f);
            yield return Screenshot("01-tank-in-hand");
            float foeBefore = SimFoe.Health;
            int hits = 0;
            for (int shot = 0; shot < game.TankShots; shot++)
            {
                SimFoe.Position = target;
                float before = SimFoe.Health;
                yield return PulseLeftMouse();
                yield return WaitSeconds(game.TankShotIntervalSeconds + 0.8f);
                hits += Mathf.Abs((before - SimFoe.Health) - game.TankShotDamage) < 0.01f ? 1 : 0;
                if (shot == 1)
                {
                    yield return Screenshot("02-shell-on-its-way");
                }
            }

            Log("[tank-grab] the opponent went from " + foeBefore.ToString("F0") + " to " + SimFoe.Health.ToString("F0") + "; " + hits + " shells hit for " + game.TankShotDamage);
            Check(hits == game.TankShots, "each shell hurt the still opponent " + game.TankShotDamage + ": " + hits + " of " + game.TankShots);
            Check(SimMe.HeldTank == MonsterState.NoTank && tank.Hidden && tank.CarriedBy < 0, "the fifth shell breaks the tank in hand");
            Check(Mathf.Abs(SimMe.Health - myHealth) < 0.01f, "breaking it hurt its holder nothing: " + (myHealth - SimMe.Health));
            Check(!IsShown("Hud_TankShots"), "the shells left go from the HUD with the tank");
            yield return Screenshot("03-tank-broken");

            // It comes back on its route after its time.
            _lookTarget = null;
            yield return WaitUntil(() => !tank.Hidden && tank.State == AlertState.Patrol, defence.RespawnSeconds + 4f, "the broken tank comes back on its route");
            Check(!tank.Hidden && tank.CarriedBy < 0, "the tank is back, whole, after " + defence.RespawnSeconds + " s");
        }

        IEnumerator DefenceAiTankScenario()
        {
            // The computer opponent left to play: it goes for a tank beside it.
            yield return WaitSeconds(1f);
            yield return ClickButton("Btn_Single");
            yield return WaitUntil(() => IsFighting, 12f, CheckerPhaseFighting);
            yield return WaitUntil(() => Force.NavMeshReady && Force.Deployed, 20f, "the defence force is deployed");
            int theirs = 1 - View.LocalSlot;
            int shotsByAi = 0;
            View.EventRaised += simEvent => shotsByAi += simEvent.Kind == SimEventKind.ShotFired && simEvent.Monster == theirs ? 1 : 0;
            DefenceTank tank = Force.Tanks[0];
            Force.BenchAllExcept(tank);
            HideMonsters();
            Vector2 stand = RoadPoint(0f);
            SimFoe.Position = stand;
            SimMe.Position = stand + (Vector2.left * 40f);
            tank.PlaceForTesting(stand + (Vector2.right * TankBeside), 0f);
            tank.HoldPosition = true;
            tank.Calm();
            yield return WaitUntil(() => SimFoe.HeldTank == tank.Id, 12f, "the computer opponent pulls the tank up");
            Check(SimFoe.HeldTank == tank.Id, "the computer opponent took the tank beside it");
            yield return WaitUntil(() => shotsByAi >= 2, 10f, "the computer opponent fires it");
            Log("[tank-grab] the computer opponent fired " + shotsByAi + " shells; the player's monster has " + SimMe.Health.ToString("F0"));
            Check(shotsByAi >= 2, "the computer opponent fires the tank at the player: " + shotsByAi + " shells");
            yield return Screenshot("04-computer-opponent-fires");
        }

        IEnumerator DefenceGrabNetScenario(bool isHost)
        {
            yield return WaitSeconds(1.5f);
            yield return isHost ? ClickButton("Btn_Host") : JoinByAddress();
            yield return WaitUntil(() => IsFighting, 40f, CheckerPhaseFighting);
            DefenceForce force = Flow.Defence;
            yield return WaitUntil(() => force.NavMeshReady && force.Deployed, 25f, "the defence force is out");
            yield return WaitSeconds(1f);
            if (isHost)
            {
                yield return DefenceGrabNetHost(force);
            }
            else
            {
                yield return DefenceGrabNetClient(force);
            }
        }

        IEnumerator DefenceGrabNetHost(DefenceForce force)
        {
            int theirs = 1 - View.LocalSlot;
            GameSimulation sim = Flow.Session.Simulation;
            MonsterState them = sim.Monsters[theirs];
            DefenceTank tank = force.Tanks[0];
            force.BenchAllExcept(tank);
            HideMonsters();
            Vector2 stand = RoadPoint(0f);
            Vector2 mark = stand + (Vector2.left * 25f);
            tank.PlaceForTesting(stand + (Vector2.right * TankBeside), 0f);
            tank.HoldPosition = true;
            tank.Calm();
            int shotsByClient = 0;
            View.EventRaised += simEvent => shotsByClient += simEvent.Kind == SimEventKind.ShotFired && simEvent.Monster == theirs ? 1 : 0;

            // The client's monster beside the tank until it holds it; the host's own stands still down the road.
            float until = Time.realtimeSinceStartup + 25f;
            while (Time.realtimeSinceStartup < until && them.HeldTank != tank.Id)
            {
                them.Position = stand;
                SimMe.Position = mark;
                yield return null;
            }

            Check(them.HeldTank == tank.Id, "the client's monster pulled the tank up");
            float before = SimMe.Health;
            until = Time.realtimeSinceStartup + 20f;
            while (Time.realtimeSinceStartup < until && shotsByClient < Flow.Config.TankShots)
            {
                SimMe.Position = mark;
                yield return null;
            }

            yield return WaitSeconds(1.5f);
            float lost = before - SimMe.Health;
            Log("[tank-grab] host: the client fired " + shotsByClient + " shells; the host's monster lost " + lost.ToString("F0"));
            Check(shotsByClient == Flow.Config.TankShots, "the client fired all its tank's shells: " + shotsByClient);
            Check(lost >= Flow.Config.TankShotDamage - 0.01f && Mathf.Abs(lost % Flow.Config.TankShotDamage) < 0.01f, "the client's shells hurt the host's monster " + Flow.Config.TankShotDamage + " each: " + lost);
            Check(them.HeldTank == MonsterState.NoTank && tank.Hidden, "the fifth shell broke the tank in the client's hands");
            yield return Screenshot("05-host-after-the-client-fired");
            yield return WaitSeconds(4f);
        }

        IEnumerator DefenceGrabNetClient(DefenceForce force)
        {
            int mine = View.LocalSlot;
            int theirs = 1 - mine;

            // Wait for the host to bring a tank beside this monster.
            int near = -1;
            float until = Time.realtimeSinceStartup + 20f;
            while (Time.realtimeSinceStartup < until && near < 0)
            {
                // Only once the host has put this monster at its spot: before that, a tank on patrol may pass by.
                Snapshot drawn = View.DrawnFrame;
                Vector2 me = drawn.Monster(mine).Position;
                float nearest = TankBeside + 2f;
                for (int i = 0; i < drawn.TankCount && (me - RoadPoint(0f)).magnitude < 1f; i++)
                {
                    TankState state = drawn.Tank(i).ToState();
                    float distance = (new Vector2(state.Position.x, state.Position.z) - me).magnitude;
                    if (!state.Hidden && state.Alert != TankTargeting.KnockedOut && distance < nearest)
                    {
                        near = i;
                        nearest = distance;
                    }
                }

                yield return null;
            }

            Check(near >= 0, "a tank stands beside the client's monster");
            if (near < 0)
            {
                yield break;
            }

            yield return WaitSeconds(0.6f);

            // The view is turned away from the tank first, so the tank is always behind this monster, between it
            // and the camera, when the view is turned to it. A round begins the view any way: begun this way, the
            // view never came round to the tank and the pull took nothing.
            Vector2 here = View.DrawnFrame.Monster(mine).Position;
            Vector2 tankAt = new Vector2(force.Tanks[near].transform.position.x, force.Tanks[near].transform.position.z);
            Vector2 away = here + ((here - tankAt).normalized * 25f);
            AimAt(away);
            yield return WaitForViewTurned(away, here);
            AimAt(tankAt);
            yield return WaitForViewTurned(tankAt, here);
            yield return PulseLeftMouse();
            yield return WaitUntil(() => View.Latest.Monster(mine).HeldTank == near, 3f, "the client's monster holds the tank");
            yield return WaitSeconds(0.4f);
            View.Monsters[mine].GetCarryPose(out Vector3 hands, out Quaternion _);
            float offHands = (force.Tanks[near].transform.position - hands).magnitude;
            Check(View.Latest.Monster(mine).HeldTank == near && offHands < 0.5f, "the client draws the tank in its monster's hands: " + offHands.ToString("F2") + " m off");
            Check(IsShown("Hud_TankShots") && UiText("Hud_TankShots") == string.Format(Strings.TankShotsFormat, Flow.Config.TankShots), "the client's HUD shows the shells left");
            yield return Screenshot("06-client-holds-a-tank");

            // Five shells at the host's monster.
            for (int shot = 0; shot < Flow.Config.TankShots; shot++)
            {
                AimAt(View.DrawnFrame.Monster(theirs).Position);
                yield return WaitSeconds(0.3f);
                yield return PulseLeftMouse();
                yield return WaitSeconds(Flow.Config.TankShotIntervalSeconds + 0.3f);
            }

            yield return WaitSeconds(1.2f);
            Check(force.MonsterShots >= Flow.Config.TankShots, "the client saw its shells fly: " + force.MonsterShots);
            Check(View.Latest.Monster(mine).HeldTank == MonsterState.NoTank && !IsShown("Hud_TankShots"), "after the fifth shell the client's hands are empty");
            yield return Screenshot("07-client-after-firing");
            _lookTarget = null;
        }
    }
}
#endif
