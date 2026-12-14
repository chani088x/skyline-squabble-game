#if AUTOTEST
using System.Collections;
using SkylineSquabble.AI;
using SkylineSquabble.App;
using SkylineSquabble.Gameplay;
using SkylineSquabble.Networking;
using SkylineSquabble.Presentation;
using UnityEngine;

namespace SkylineSquabble.AutoTest
{
    /// <summary>
    /// Story 073: the city defence in a LAN match, host and client on one PC. The host checks that the
    /// state it sends says where its tanks really are, then stands the client's monster in front of a tank
    /// and watches the shell hurt it. The client checks that it draws six tanks where the state says, that
    /// they move, that it sees the shell fly, and that its monster loses a shell's worth of health.
    /// </summary>
    public sealed partial class AutoPlayDriver
    {
        /// <summary>How far a sent tank may be from the real one: a frame's driving and the packing.</summary>
        const float SentTankSlack = 0.3f;

        /// <summary>How far a drawn tank may be from the state it is drawn from: the packing alone.</summary>
        const float DrawnTankSlack = 0.05f;

        IEnumerator DefenceNetScenario(bool isHost)
        {
            yield return WaitSeconds(1.5f);
            yield return isHost ? ClickButton("Btn_Host") : JoinByAddress();
            yield return WaitUntil(() => IsFighting, 40f, CheckerPhaseFighting);
            DefenceForce force = Flow.Defence;
            yield return WaitUntil(() => force.NavMeshReady && force.Deployed, 25f, "the defence force is out");
            yield return WaitSeconds(1f);
            Check(force.Deployed && force.Mirroring == !isHost, isHost ? "the LAN host drives the tanks" : "the client draws the host's tanks");
            if (isHost)
            {
                yield return DefenceNetHost(force);
            }
            else
            {
                yield return DefenceNetClient(force);
            }
        }

        IEnumerator DefenceNetHost(DefenceForce force)
        {
            // What the host sends is where its tanks are.
            Snapshot sent = View.Latest;
            float worst = 0f;
            for (int i = 0; i < Mathf.Min(sent.TankCount, force.Tanks.Count); i++)
            {
                worst = Mathf.Max(worst, (sent.Tank(i).ToState().Position - force.Tanks[i].transform.position).magnitude);
            }

            Check(sent.TankCount == force.Tanks.Count && force.Tanks.Count == force.Config.TankCount, "the state sent carries every tank: " + sent.TankCount + " of " + force.Tanks.Count);
            Check(worst < SentTankSlack, "the state sent puts each tank where it is: " + worst.ToString("F3") + " m at worst");
            yield return Screenshot("01-host-tanks");

            // The client's monster in the open, in front of one tank; the others sit out.
            int theirs = 1 - View.LocalSlot;
            GameSimulation sim = Flow.Session.Simulation;
            MonsterState them = sim.Monsters[theirs];
            DefenceTank gunner = force.Tanks[0];
            force.BenchAllExcept(gunner);
            HideMonsters();
            Vector2 stand = RoadPoint(0f);
            gunner.PlaceForTesting(stand + (Vector2.left * 45f), 90f);
            gunner.HoldPosition = true;
            gunner.Calm();
            float healthBefore = them.Health;
            int hitsBefore = force.ShellsHit;
            float watchUntil = Time.realtimeSinceStartup + 20f;
            while (Time.realtimeSinceStartup < watchUntil && force.ShellsHit == hitsBefore)
            {
                // Kept on its mark: the client's own input would walk it off.
                them.Position = stand;
                yield return null;
            }

            float expected = force.Config.ShellDamage * gunner.DamageFactor;
            Log("[defence-net] host: the client's monster went from " + healthBefore.ToString("F1") + " to " + them.Health.ToString("F1") + "; a shell hurts " + expected.ToString("F1"));
            Check(force.ShellsHit > hitsBefore, "a tank's shell hit the client's monster");
            Check(Mathf.Abs((healthBefore - them.Health) - expected) < 0.01f, "it lost one shell's worth: " + (healthBefore - them.Health).ToString("F2") + " (expected " + expected.ToString("F1") + ")");
            yield return Screenshot("02-host-after-the-hit");

            // Stay in the room while the client finishes watching.
            yield return WaitSeconds(8f);
        }

        IEnumerator DefenceNetClient(DefenceForce force)
        {
            Check(Flow.Session.Simulation == null, "the client runs no rules of its own");
            int mine = View.LocalSlot;
            float startHealth = View.Latest.Monster(mine).Health;
            var start = new Vector3[force.Tanks.Count];
            for (int i = 0; i < start.Length; i++)
            {
                start[i] = force.Tanks[i].transform.position;
            }

            float worstDrawn = 0f;
            int shown = 0;
            bool pictured = false;
            bool hitSeen = false;
            float watchUntil = Time.realtimeSinceStartup + 30f;
            while (Time.realtimeSinceStartup < watchUntil)
            {
                Snapshot drawn = View.DrawnFrame;
                shown = drawn.TankCount;
                for (int i = 0; i < Mathf.Min(drawn.TankCount, force.Tanks.Count); i++)
                {
                    worstDrawn = Mathf.Max(worstDrawn, (drawn.Tank(i).ToState().Position - force.Tanks[i].transform.position).magnitude);
                }

                if (!pictured && force.VisibleShellParts > 0)
                {
                    pictured = true;
                    yield return Screenshot("03-client-sees-a-shell");
                }

                if (View.Latest.Monster(mine).Health < startHealth)
                {
                    hitSeen = true;
                    yield return WaitSeconds(1f);
                    break;
                }

                yield return null;
            }

            int active = 0;
            float farthest = 0f;
            for (int i = 0; i < force.Tanks.Count; i++)
            {
                active += force.Tanks[i].gameObject.activeInHierarchy ? 1 : 0;
                farthest = Mathf.Max(farthest, (force.Tanks[i].transform.position - start[i]).magnitude);
            }

            float lost = startHealth - View.Latest.Monster(mine).Health;
            Log("[defence-net] client: " + shown + " tanks in the state, " + active + " drawn, the farthest moved " + farthest.ToString("F1") + " m, " + force.MirroredShells + " shells flown, health lost " + lost.ToString("F1"));
            Check(shown == force.Config.TankCount && active == shown, "the client draws every tank the host has: " + active + " of " + shown);
            Check(worstDrawn < DrawnTankSlack, "each tank is drawn where the host's state puts it: " + worstDrawn.ToString("F3") + " m at worst");
            Check(farthest > 1f, "the tanks move on the client as they do on the host: " + farthest.ToString("F1") + " m");
            Check(force.MirroredShells >= 1 && pictured, "the client sees the host's tank fire: " + force.MirroredShells + " shells");
            bool oneShell = false;
            foreach (DefenceTank tank in force.Tanks)
            {
                oneShell |= Mathf.Abs(lost - (force.Config.ShellDamage * tank.DamageFactor)) < 0.01f;
            }

            Check(hitSeen && oneShell, "the client's monster lost one shell's worth of health: " + lost.ToString("F2"));
            yield return Screenshot("04-client-after-the-hit");
        }
    }
}
#endif
