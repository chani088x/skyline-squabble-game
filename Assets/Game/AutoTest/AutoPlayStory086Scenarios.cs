#if AUTOTEST
using System.Collections;
using SkylineSquabble.App;
using SkylineSquabble.Gameplay;
using SkylineSquabble.Presentation;
using UnityEngine;

namespace SkylineSquabble.AutoTest
{
    /// <summary>
    /// Story 086: rage. Alone: brought down to 30 the player's monster rages and the HUD says so under the bar;
    /// it lasts while the health stays low (story 089: past the old 10 s), ends when healed above the line, and
    /// comes again when brought down again; the opponent raging glows red (its eyes as ever: story 094), its small
    /// row says so too. In a LAN match the client sees its own rage and the host's.
    /// </summary>
    public sealed partial class AutoPlayDriver
    {
        IEnumerator RageScenario()
        {
            yield return StartPassiveSingle();
            GameConfig game = Flow.Config;
            GameSimulation sim = Flow.Session.Simulation;
            game.GroundItemMax = 0;
            int mine = View.LocalSlot;
            int theirs = 1 - mine;
            int started = 0;
            int ended = 0;
            View.EventRaised += simEvent =>
            {
                started += simEvent.Kind == SimEventKind.RageStarted ? 1 : 0;
                ended += simEvent.Kind == SimEventKind.RageEnded ? 1 : 0;
            };

            Check(Ui.RageShown(mine).Length == 0 && !View.Monsters[mine].ShownRaging, "no rage at the start");

            // The player brought down to the line: it rages, and the bar says so (no seconds: story 089).
            yield return StandInTheOpen();
            SimMe.Health = game.RageHealth;
            yield return WaitSeconds(0.5f);
            Check(started == 1 && SimMe.IsRaging, "at " + game.RageHealth + " health the monster rages");
            Check(Ui.RageShown(mine) == Strings.Rage, "the HUD says so: '" + Ui.RageShown(mine) + "'");
            Check(View.Monsters[mine].ShownRaging, "the monster is drawn raging");
            yield return Screenshot("01-rage-hud");

            // The opponent rages too, in front of the player, facing it: red glow, its row says so.
            Vector2 ahead = SimMe.Position + (SimMe.Facing * 16f);
            SimFoe.Position = ahead;
            SimFoe.Facing = (SimMe.Position - ahead).normalized;
            SimFoe.Health = game.RageHealth;
            AimAt(ahead);
            yield return WaitSeconds(1f);
            Check(SimFoe.IsRaging && View.Monsters[theirs].ShownRaging, "the opponent rages and is drawn so");
            Check(Ui.RageShown(theirs) == Strings.Rage, "its row on the HUD says so: '" + Ui.RageShown(theirs) + "'");
            yield return Screenshot("02-opponent-rages");

            // It lasts while the health stays low, past the 10 s it used to last (story 089).
            SimFoe.Health = game.MaxHealth;
            yield return WaitSeconds(10.5f);
            Check(SimMe.IsRaging && ended == 1, "still raging after 10 s at low health (only the opponent's ended)");

            // Healed above the line it ends, and the HUD and the monster with it.
            SimMe.Health = game.RageHealth + 10f;
            yield return WaitSeconds(0.4f);
            Check(!SimMe.IsRaging && ended == 2 && Ui.RageShown(mine).Length == 0 && !View.Monsters[mine].ShownRaging, "healed above the line it ends");
            yield return Screenshot("03-after-rage");

            // Brought down again, it rages again.
            SimMe.Health = 12f;
            yield return WaitSeconds(0.4f);
            Check(SimMe.IsRaging && started == 3, "brought down again it rages again");
            SimMe.Health = game.MaxHealth;
            _lookTarget = null;
        }

        IEnumerator RageNetScenario(bool isHost)
        {
            yield return WaitSeconds(1.5f);
            yield return isHost ? ClickButton("Btn_Host") : JoinByAddress();
            yield return WaitUntil(() => IsFighting, 40f, CheckerPhaseFighting);
            if (isHost)
            {
                yield return RageNetHost();
            }
            else
            {
                yield return RageNetClient();
            }
        }

        IEnumerator RageNetHost()
        {
            GameSimulation sim = Flow.Session.Simulation;
            GameConfig game = Flow.Config;
            game.GroundItemMax = 0;
            MonsterState them = sim.Monsters[1 - View.LocalSlot];
            yield return WaitSeconds(1f);

            // The client's monster, then the host's, brought down to the line.
            them.Health = game.RageHealth;
            yield return WaitSeconds(0.5f);
            Check(them.IsRaging, "the client's monster rages by the host's rules");
            SimMe.Health = game.RageHealth;
            yield return WaitSeconds(0.5f);
            Check(SimMe.IsRaging, "the host's monster rages");

            // Close in front of the client's monster and facing it, so the client sees the raging face (story 094).
            Vector2 toward = them.Facing.sqrMagnitude > 0.01f ? them.Facing.normalized : Vector2.up;
            float until = Time.realtimeSinceStartup + 4f;
            while (Time.realtimeSinceStartup < until)
            {
                SimMe.Position = them.Position + (toward * 12f);
                SimMe.Facing = -toward;
                SimMe.Knockback = Vector2.zero;
                yield return null;
            }
        }

        IEnumerator RageNetClient()
        {
            int mine = View.LocalSlot;
            int theirs = 1 - mine;
            yield return WaitUntil(() => View.Latest.Monster(mine).Raging, 20f, "the client's own rage");
            yield return WaitSeconds(0.3f);
            Check(Ui.RageShown(mine) == Strings.Rage && View.Monsters[mine].ShownRaging, "the client sees its own rage: '" + Ui.RageShown(mine) + "'");
            yield return WaitUntil(() => View.Latest.Monster(theirs).Raging, 10f, "the host's rage");
            yield return WaitSeconds(0.3f);
            Check(Ui.RageShown(theirs) == Strings.Rage && View.Monsters[theirs].ShownRaging, "the client sees the host's rage");
            AimAt(View.Latest.Monster(theirs).Position);
            yield return WaitSeconds(0.6f);
            yield return Screenshot("04-client-both-rage");
            _lookTarget = null;
        }
    }
}
#endif
