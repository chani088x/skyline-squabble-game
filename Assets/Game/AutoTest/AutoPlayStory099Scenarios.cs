#if AUTOTEST
using System.Collections;
using System.Linq;
using SkylineSquabble.AI;
using SkylineSquabble.App;
using SkylineSquabble.Gameplay;
using SkylineSquabble.Presentation;
using SkylineSquabble.UI;
using UnityEngine;

namespace SkylineSquabble.AutoTest
{
    /// <summary>
    /// Story 099: a broken tank lies charred and burning, goes in a puff of smoke ten seconds later and comes back
    /// on its route after its usual time; a weapon or tank in hand is gone fifteen seconds after it was taken, its
    /// time emptying a ring on the HUD. Alone, and on a client in a two-device match.
    /// </summary>
    public sealed partial class AutoPlayDriver
    {
        /// <summary>How far each side of the player the two tanks of the wreck scenario stand.</summary>
        const float WreckTankBeside = 6f;
        const float WreckTankAway = 16f;

        IEnumerator WreckScenario()
        {
            yield return StartDefenceMatch();
            DefenceConfig defence = Force.Config;
            GameConfig game = Flow.Config;
            game.GroundItemMax = 0;
            DefenceTank held = Force.Tanks[0];
            DefenceTank wreck = Force.Tanks[1];
            Force.BenchAllExcept(held, wreck);
            HideMonsters();
            Vector2 stand = RoadPoint(0f);
            SimMe.Position = stand;
            held.PlaceForTesting(stand + (Vector2.right * WreckTankBeside), 0f);
            wreck.PlaceForTesting(stand + (Vector2.right * WreckTankAway), 0f);
            foreach (DefenceTank tank in new[] { held, wreck })
            {
                tank.HoldPosition = true;
                tank.Calm();
            }

            yield return StandInTheOpen();
            SimMe.Position = stand;

            // Looking down the road at both tanks first, so the camera is not beyond the near one when aiming at it.
            AimAt(stand + (Vector2.right * 40f));
            yield return WaitSeconds(1f);
            SimMe.Position = stand;

            // One tank is knocked out where it stands; the player pulls the other up.
            int puffs = Force.WrecksCleared;
            wreck.Knock(new Vector3(0f, 6f, 0f));
            float knocked = Time.realtimeSinceStartup;
            AimAt(held.Position);
            yield return WaitUntil(() => Ui.Offered == GameUI.OfferedAction.Grab && Ui.OfferedTank == held.Id, 3f, "aiming at the tank beside offers to pull it up");
            Check(Ui.Offered == GameUI.OfferedAction.Grab && Ui.OfferedTank == held.Id, "the tank beside is offered: " + Ui.Offered + " " + Ui.OfferedTank
                + " (crosshair at " + Flow.LocalInput.LastAim + ", " + TankTargeting.AimDistance(Flow.LocalInput.LastAim, held.Position, game.TankHalfLength).ToString("F2") + " m off the tank, "
                + (held.Position - SimMe.Position).magnitude.ToString("F1") + " m from the monster, state " + held.State + ")");
            yield return PulseLeftMouse();
            yield return WaitUntil(() => SimMe.HeldTank == held.Id, 2f, "pulled the tank up");
            float taken = Time.realtimeSinceStartup;

            // The broken one lies charred and burning; the one in hand has its time on the HUD.
            AimAt(wreck.Position);
            yield return WaitSeconds(1.2f);
            Check(wreck.Wrecked && !wreck.Hidden && wreck.State == AlertState.Disabled, "the knocked-out tank lies as a wreck");
            Check(Ui.HandTimeShown && Ui.HandTimeFill < 1f && Ui.HandTimeFill > 0.7f, "the tank in hand shows its time ring: " + Ui.HandTimeFill.ToString("F2"));
            yield return Screenshot("01-wreck-and-hand-time");

            // The wreck goes in a puff of smoke ten seconds after it broke.
            yield return WaitUntil(() => wreck.Hidden, defence.WreckSeconds + 3f, "the wreck goes");
            float gone = Time.realtimeSinceStartup - knocked;
            Log("[wreck] gone " + gone.ToString("F1") + " s after it broke");
            yield return WaitSeconds(0.15f);
            Check(Mathf.Abs(gone - defence.WreckSeconds) < 1f, "the wreck goes " + defence.WreckSeconds + " s after it broke: " + gone.ToString("F1"));
            Check(Force.WrecksCleared > puffs && !wreck.Wrecked, "it goes in a puff of smoke");
            yield return Screenshot("02-wreck-goes");

            // The tank in hand breaks fifteen seconds after it was taken, its shells unspent.
            Check(SimMe.TankShots == game.TankShots, "no shell was fired");
            yield return WaitUntil(() => SimMe.HeldTank == MonsterState.NoTank, game.HandItemSeconds + 3f, "the tank in hand runs out of time");
            float heldFor = Time.realtimeSinceStartup - taken;
            Log("[wreck] the tank in hand broke after " + heldFor.ToString("F1") + " s");
            Check(Mathf.Abs(heldFor - game.HandItemSeconds) < 1f, "the tank in hand breaks after " + game.HandItemSeconds + " s: " + heldFor.ToString("F1"));
            Check(held.Hidden && !held.Wrecked, "a tank broken in hand goes at once");
            yield return WaitSeconds(0.2f);
            Check(!Ui.HandTimeShown, "its time ring goes with it");

            // The wreck comes back on its route after its usual time.
            yield return WaitUntil(() => !wreck.Hidden && wreck.State != AlertState.Disabled, defence.RespawnSeconds + 4f - (Time.realtimeSinceStartup - knocked), "the wreck comes back on its route");
            float back = Time.realtimeSinceStartup - knocked;
            Log("[wreck] back " + back.ToString("F1") + " s after it broke");
            Check(back >= defence.RespawnSeconds - 1f && !wreck.Wrecked, "it comes back whole after " + defence.RespawnSeconds + " s: " + back.ToString("F1"));
        }

        IEnumerator HandTimeScenario()
        {
            yield return StartPassiveSingle();
            GameConfig game = Flow.Config;
            game.GroundItemMax = 0;
            yield return StandInTheOpen();
            GameSimulation sim = Flow.Session.Simulation;
            sim.SpawnGroundItem(GroundItemKind.WaterGun, SimMe.Position);
            yield return WaitUntil(() => SimMe.Weapon == (int)GroundItemKind.WaterGun, 3f, "picked the water gun up");
            float taken = Time.realtimeSinceStartup;
            yield return WaitSeconds(0.3f);
            Check(Ui.HandTimeShown && Ui.HandTimeFill > 0.95f, "a new weapon shows a full time ring: " + Ui.HandTimeFill.ToString("F2"));
            yield return WaitSeconds(5f);
            float fill = Ui.HandTimeFill;
            float expected = GameUI.HandTimeLeft(Time.realtimeSinceStartup - taken, game.HandItemSeconds);
            Check(Mathf.Abs(fill - expected) < 0.06f, "the ring empties with the time: " + fill.ToString("F2") + " (about " + expected.ToString("F2") + ")");
            yield return Screenshot("03-weapon-time-ring");
            yield return WaitUntil(() => SimMe.Weapon == MonsterState.NoItem, game.HandItemSeconds + 3f, "the weapon runs out of time");
            float heldFor = Time.realtimeSinceStartup - taken;
            Check(Mathf.Abs(heldFor - game.HandItemSeconds) < 1f, "the unused water gun is gone after " + game.HandItemSeconds + " s: " + heldFor.ToString("F1"));
            Check(SimMe.WeaponUses == 0, "and its shots with it");
            yield return WaitSeconds(0.2f);
            Check(!Ui.HandTimeShown && !IsShown("Hud_TankShots"), "the ring and the shots go from the HUD");
        }

        IEnumerator WreckNetScenario(bool isHost)
        {
            yield return WaitSeconds(1.5f);
            yield return isHost ? ClickButton("Btn_Host") : JoinByAddress();
            yield return WaitUntil(() => IsFighting, 40f, CheckerPhaseFighting);
            Flow.Config.GroundItemMax = 0;
            DefenceForce force = Flow.Defence;
            yield return WaitUntil(() => force.NavMeshReady && force.Deployed, 25f, "the defence force is out");
            yield return WaitSeconds(1f);
            if (isHost)
            {
                yield return WreckNetHost(force);
            }
            else
            {
                yield return WreckNetClient(force);
            }
        }

        IEnumerator WreckNetHost(DefenceForce force)
        {
            GameSimulation sim = Flow.Session.Simulation;
            MonsterState them = sim.Monsters[1 - View.LocalSlot];
            DefenceTank wreck = force.Tanks[0];
            force.BenchAllExcept(wreck);
            HideMonsters();
            Vector2 stand = RoadPoint(0f);
            wreck.PlaceForTesting(stand + (Vector2.left * WreckTankAway), 0f);
            wreck.HoldPosition = true;
            wreck.Calm();
            for (int i = 0; i < 30; i++)
            {
                them.Position = stand;
                yield return null;
            }

            // A water gun for the client; once it holds it, the tank beside it is knocked out.
            sim.SpawnGroundItem(GroundItemKind.WaterGun, them.Position);
            yield return WaitUntil(() => them.Weapon == (int)GroundItemKind.WaterGun, 3f, "the client picked the water gun up");
            float taken = Time.realtimeSinceStartup;
            yield return WaitSeconds(1f);
            wreck.Knock(new Vector3(0f, 6f, 0f));
            float knocked = Time.realtimeSinceStartup;
            yield return WaitUntil(() => wreck.Hidden, force.Config.WreckSeconds + 3f, "the wreck goes");
            Check(Mathf.Abs(Time.realtimeSinceStartup - knocked - force.Config.WreckSeconds) < 1f, "on the host, the wreck goes after " + force.Config.WreckSeconds + " s");
            yield return WaitUntil(() => them.Weapon == MonsterState.NoItem, Flow.Config.HandItemSeconds + 3f - (Time.realtimeSinceStartup - taken), "the client's weapon runs out of time");
            Check(Mathf.Abs(Time.realtimeSinceStartup - taken - Flow.Config.HandItemSeconds) < 1f, "on the host, the client's unused weapon is gone after " + Flow.Config.HandItemSeconds + " s");
            yield return WaitSeconds(3f);
        }

        IEnumerator WreckNetClient(DefenceForce force)
        {
            yield return WaitUntil(() => Me.Weapon == (int)GroundItemKind.WaterGun, 15f, "the water gun is in hand");
            float taken = Time.realtimeSinceStartup;
            int puffs = force.WrecksCleared;
            yield return WaitUntil(() => force.Tanks.Any(t => t.Wrecked), 6f, "a tank is knocked out");
            float knocked = Time.realtimeSinceStartup;
            DefenceTank wreck = force.Tanks.FirstOrDefault(t => t.Wrecked);
            if (wreck == null)
            {
                yield break;
            }

            // The client draws the wreck charred and burning, and its own weapon's time ring.
            AimAt(new Vector2(wreck.transform.position.x, wreck.transform.position.z));
            yield return WaitSeconds(1.2f);
            Check(wreck.Wrecked && !wreck.Hidden, "on the client, the knocked-out tank lies as a wreck");
            Check(Ui.HandTimeShown && Ui.HandTimeFill < 1f && Ui.HandTimeFill > 0.6f, "the client's weapon shows its time ring: " + Ui.HandTimeFill.ToString("F2"));
            yield return Screenshot("04-client-wreck-and-time-ring");
            yield return WaitUntil(() => wreck.Hidden, force.Config.WreckSeconds + 3f, "the wreck goes on the client");
            float gone = Time.realtimeSinceStartup - knocked;
            yield return WaitSeconds(0.15f);
            Check(Mathf.Abs(gone - force.Config.WreckSeconds) < 1.2f, "on the client, the wreck goes after " + force.Config.WreckSeconds + " s: " + gone.ToString("F1"));
            Check(force.WrecksCleared > puffs, "in a puff of smoke");
            yield return Screenshot("05-client-wreck-goes");
            yield return WaitUntil(() => Me.Weapon == MonsterState.NoItem, Flow.Config.HandItemSeconds + 3f - (Time.realtimeSinceStartup - taken), "the weapon runs out of time on the client");
            Check(Mathf.Abs(Time.realtimeSinceStartup - taken - Flow.Config.HandItemSeconds) < 1.2f, "on the client, the unused weapon is gone after " + Flow.Config.HandItemSeconds + " s");
            yield return WaitSeconds(0.3f);
            Check(!Ui.HandTimeShown, "and its time ring with it");
        }
    }
}
#endif
