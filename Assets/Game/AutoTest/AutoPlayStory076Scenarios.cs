#if AUTOTEST
using System.Collections;
using SkylineSquabble.App;
using SkylineSquabble.Gameplay;
using SkylineSquabble.Presentation;
using SkylineSquabble.UI;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace SkylineSquabble.AutoTest
{
    /// <summary>
    /// Story 076: the toy hammer and the water gun. Alone: a hammer is picked up into the hand, drawn at the
    /// end of the arm, swung four times at a still opponent out of a slap's reach (14 each) and breaks; a
    /// water gun fires eight shots that fly and splash (6 each) and breaks; the drop key throws a weapon
    /// away. The computer opponent picks both up and uses them. In a LAN match the client swings and shoots
    /// and the host's rules hurt.
    /// </summary>
    public sealed partial class AutoPlayDriver
    {
        /// <summary>The way the camera looks along the road after <see cref="StandInTheOpen"/>.</summary>
        Vector2 Ahead()
        {
            float yaw = Mathf.Round(Flow.LocalInput.Yaw / 90f) * 90f * Mathf.Deg2Rad;
            return new Vector2(Mathf.Sin(yaw), Mathf.Cos(yaw));
        }

        IEnumerator WeaponsScenario()
        {
            yield return StartPassiveSingle();
            GameConfig game = Flow.Config;
            GameSimulation sim = Flow.Session.Simulation;
            int mine = View.LocalSlot;
            HeldWeaponsView held = View.HeldWeapons;

            // Only the things this scenario puts down are on the ground.
            int most = game.GroundItemMax;
            game.GroundItemMax = 0;
            yield return StandInTheOpen();
            Vector2 ahead = Ahead();
            Vector2 stand = SimMe.Position;

            // A hammer on the ground, then in the hand.
            Vector2 hammerAt = stand + (ahead * 12f);
            sim.SpawnGroundItem(GroundItemKind.Hammer, hammerAt);
            AimAt(hammerAt);
            yield return WaitSeconds(0.9f);
            yield return Screenshot("01-hammer-on-the-ground");
            SimMe.Position = hammerAt;
            yield return WaitUntil(() => SimMe.Weapon == (int)GroundItemKind.Hammer, 1f, "picked the hammer up");
            yield return WaitSeconds(0.3f);
            Check(SimMe.WeaponUses == game.HammerUses, "the hammer is in hand with " + SimMe.WeaponUses + " swings");
            Check(IsShown("Hud_TankShots") && UiText("Hud_TankShots") == string.Format(Strings.HammerUsesFormat, game.HammerUses), "the HUD shows the swings left: " + UiText("Hud_TankShots"));
            Check(Ui.Offered == GameUI.OfferedAction.Swing, "with a hammer in hand the action button swings: " + Ui.Offered);
            Transform drawnHammer = held.HeldBy(mine);
            Check(drawnHammer != null && drawnHammer.parent == MyView.ArmRight, "the hammer is drawn at the end of the right arm");
            CheckTouchAction(Strings.TouchSwing);

            // A still opponent beyond a slap's reach but within the hammer's: four swings.
            Vector2 foeAt = SimMe.Position + (ahead * (game.SlapRange + 1f));
            SimFoe.Position = foeAt;
            Face(foeAt);
            yield return WaitSeconds(0.7f);
            yield return Screenshot("02-hammer-in-hand");
            float foeBefore = SimFoe.Health;
            int hits = 0;
            for (int swing = 0; swing < game.HammerUses; swing++)
            {
                SimFoe.Position = foeAt;
                SimFoe.Knockback = Vector2.zero;
                float before = SimFoe.Health;
                yield return PressAction();
                yield return WaitSeconds(0.12f);
                hits += Mathf.Abs((before - SimFoe.Health) - game.HammerDamage) < 0.01f ? 1 : 0;
                if (swing == 0)
                {
                    yield return Screenshot("03-hammer-hit");
                }

                yield return WaitSeconds(game.HammerCooldownSeconds + 0.2f);
            }

            Log("[weapons] the hammer took the opponent from " + foeBefore.ToString("F0") + " to " + SimFoe.Health.ToString("F0") + "; " + hits + " swings hit for " + game.HammerDamage);
            Check(hits == game.HammerUses, "each swing hit the opponent out of a slap's reach for " + game.HammerDamage + ": " + hits + " of " + game.HammerUses);
            Check(SimMe.Weapon == MonsterState.NoItem && !IsShown("Hud_TankShots") && held.HeldBy(mine) == null, "the fourth swing broke the hammer; the hand and the HUD are empty");

            // A water gun: eight shots at an opponent 25 m away, whole again so none of them is its last.
            SimFoe.Health = game.MaxHealth;
            SimMe.Position = stand;
            sim.SpawnGroundItem(GroundItemKind.WaterGun, stand);
            yield return WaitUntil(() => SimMe.Weapon == (int)GroundItemKind.WaterGun, 1f, "picked the water gun up");
            yield return WaitSeconds(0.3f);
            Check(UiText("Hud_TankShots") == string.Format(Strings.WaterShotsFormat, game.WaterShots) && Ui.Offered == GameUI.OfferedAction.Shoot, "the HUD shows the shots left and the action button shoots: " + UiText("Hud_TankShots"));
            Check(held.HeldBy(mine) != null, "the water gun is drawn in hand");
            CheckTouchAction(Strings.TouchShoot);
            foeAt = stand + (ahead * 25f);
            SimFoe.Position = foeAt;
            Face(foeAt);
            yield return WaitSeconds(0.7f);
            if (IsShown("Touch_Action"))
            {
                // The view turned once keeps its own tilt: the opponent stands where its crosshair sends a shot.
                foeAt = sim.ClampAim(SimMe.Position, Flow.LocalInput.LastAim, game.WaterRange);
                SimFoe.Position = foeAt;
                yield return WaitSeconds(0.4f);
            }
            int drawnBefore = held.DropsDrawn;
            foeBefore = SimFoe.Health;
            hits = 0;
            for (int shot = 0; shot < game.WaterShots; shot++)
            {
                SimFoe.Position = foeAt;
                SimFoe.Knockback = Vector2.zero;
                float before = SimFoe.Health;
                yield return PressAction();
                if (shot == 1)
                {
                    yield return WaitSeconds(0.06f);
                    yield return Screenshot("04-water-on-its-way");
                }

                yield return WaitSeconds(game.WaterIntervalSeconds + 0.15f);
                hits += Mathf.Abs((before - SimFoe.Health) - game.WaterDamage) < 0.01f ? 1 : 0;
                if (shot == 2)
                {
                    yield return Screenshot("05-water-splash");
                }
            }

            Log("[weapons] the water gun took the opponent from " + foeBefore.ToString("F0") + " to " + SimFoe.Health.ToString("F0") + "; " + hits + " shots hit for " + game.WaterDamage + "; " + (held.DropsDrawn - drawnBefore) + " drops drawn");
            Check(hits == game.WaterShots, "each shot hit the still opponent for " + game.WaterDamage + ": " + hits + " of " + game.WaterShots);
            Check(held.DropsDrawn - drawnBefore == game.WaterShots, "every shot was drawn flying: " + (held.DropsDrawn - drawnBefore));
            Check(SimMe.Weapon == MonsterState.NoItem && !IsShown("Hud_TankShots"), "the eighth shot emptied the gun and the hand");

            // The drop key throws a weapon away.
            SimFoe.Health = game.MaxHealth;
            sim.SpawnGroundItem(GroundItemKind.Hammer, SimMe.Position);
            yield return WaitUntil(() => SimMe.Weapon == (int)GroundItemKind.Hammer, 1f, "picked another hammer up");
            yield return PressDrop();
            yield return WaitUntil(() => SimMe.Weapon == MonsterState.NoItem, 1f, "threw it away");
            Check(SimMe.Weapon == MonsterState.NoItem && sim.GroundItems.Count == 0, "the drop key threw the hammer away, not onto the ground");
            _lookTarget = null;
            game.GroundItemMax = most;
        }

        /// <summary>The action: the touch button in touch play, the left mouse button otherwise.</summary>
        IEnumerator PressAction()
        {
            yield return IsShown("Touch_Action") ? ClickButton("Touch_Action") : PulseLeftMouse();
        }

        /// <summary>Letting go: the touch drop button in touch play, Q otherwise.</summary>
        IEnumerator PressDrop()
        {
            yield return IsShown("Touch_Cancel") ? ClickButton("Touch_Cancel") : PulseKey(Key.Q);
        }

        /// <summary>Turns the view to a point: the driver's mouse look, and in touch play the view itself.</summary>
        void Face(Vector2 target)
        {
            AimAt(target);
            if (IsShown("Touch_Action"))
            {
                // Touch play has no mouse look to steer: the view is turned once, and left there.
                _lookTarget = null;
                Vector2 toward = target - SimMe.Position;
                Flow.LocalInput.ResetLook(Mathf.Atan2(toward.x, toward.y) * Mathf.Rad2Deg);
            }
        }

        /// <summary>In touch play, the action button's word; nothing otherwise.</summary>
        void CheckTouchAction(string expected)
        {
            GameObject action = GameObject.Find("Touch_Action");
            if (action == null || !action.activeInHierarchy)
            {
                return;
            }

            string shown = action.GetComponentInChildren<Text>().text;
            Check(shown == expected, "the touch action button says " + expected + ": " + shown);
            GameObject cancel = GameObject.Find("Touch_Cancel");
            Check(cancel != null && cancel.activeInHierarchy, "the touch drop button shows with a weapon in hand");
        }

        IEnumerator WeaponsAiScenario()
        {
            yield return WaitSeconds(1f);
            yield return ClickButton("Btn_Single");
            yield return WaitUntil(() => IsFighting, 12f, CheckerPhaseFighting);
            GameConfig game = Flow.Config;
            GameSimulation sim = Flow.Session.Simulation;
            int most = game.GroundItemMax;
            game.GroundItemMax = 0;
            int theirs = 1 - View.LocalSlot;
            int fired = 0;
            int swungAtMe = 0;
            View.EventRaised += simEvent =>
            {
                fired += simEvent.Kind == SimEventKind.WaterFired && simEvent.Monster == theirs ? 1 : 0;
                swungAtMe += simEvent.Kind == SimEventKind.WeaponSwung && simEvent.Monster == theirs && simEvent.Other == View.LocalSlot ? 1 : 0;
            };

            // The opponent on the road line with a water gun a short walk away; the player far off.
            SimMe.Position = RoadPoint(-150f);
            SimFoe.Position = RoadPoint(0f);
            sim.SpawnGroundItem(GroundItemKind.WaterGun, RoadPoint(14f));
            yield return WaitUntil(() => SimFoe.Weapon == (int)GroundItemKind.WaterGun, 15f, "the computer opponent picks the water gun up");
            Check(SimFoe.Weapon == (int)GroundItemKind.WaterGun, "the computer opponent went for the water gun");
            SimMe.Position = SimFoe.Position + (Vector2.left * 32f);
            AimAt(SimFoe.Position);
            yield return WaitUntil(() => fired >= 3, 12f, "the computer opponent shoots");
            yield return Screenshot("06-ai-water");
            Check(fired >= 3, "the computer opponent fired the water gun at the player: " + fired);
            yield return WaitUntil(() => SimFoe.Weapon == MonsterState.NoItem, 10f, "it empties the gun");

            // Then a hammer.
            SimMe.Position = RoadPoint(-150f);
            sim.SpawnGroundItem(GroundItemKind.Hammer, SimFoe.Position + (Vector2.right * 10f));
            yield return WaitUntil(() => SimFoe.Weapon == (int)GroundItemKind.Hammer, 15f, "the computer opponent picks the hammer up");
            SimMe.Position = SimFoe.Position + (Vector2.left * 24f);
            AimAt(SimFoe.Position);
            yield return WaitUntil(() => swungAtMe >= 1, 15f, "the computer opponent swings at the player");
            yield return Screenshot("07-ai-hammer");
            Log("[weapons] the computer opponent fired " + fired + " water shots and hit the player with " + swungAtMe + " swings");
            Check(swungAtMe >= 1, "the computer opponent closed in and hit the player with the hammer");
            _lookTarget = null;
            game.GroundItemMax = most;
        }

        IEnumerator WeaponsNetScenario(bool isHost)
        {
            yield return WaitSeconds(1.5f);
            yield return isHost ? ClickButton("Btn_Host") : JoinByAddress();
            yield return WaitUntil(() => IsFighting, 40f, CheckerPhaseFighting);
            if (isHost)
            {
                yield return WeaponsNetHost();
            }
            else
            {
                yield return WeaponsNetClient();
            }
        }

        IEnumerator WeaponsNetHost()
        {
            GameSimulation sim = Flow.Session.Simulation;
            GameConfig game = Flow.Config;
            game.GroundItemMax = 0;
            int theirs = 1 - View.LocalSlot;
            MonsterState them = sim.Monsters[theirs];
            Vector2 spot = RoadPoint(0f);
            them.Position = spot;
            SimMe.Position = spot + (Vector2.left * 60f);
            sim.SpawnGroundItem(GroundItemKind.Hammer, spot);
            yield return WaitUntil(() => them.Weapon == (int)GroundItemKind.Hammer, 5f, "the client's monster picks the hammer up");

            // Stand still beside it, beyond a slap; the client swings.
            float before = SimMe.Health;
            float until = Time.realtimeSinceStartup + 25f;
            while (Time.realtimeSinceStartup < until && SimMe.Health >= before)
            {
                SimMe.Position = them.Position + (Vector2.left * (game.SlapRange + 1f));
                SimMe.Knockback = Vector2.zero;
                yield return null;
            }

            Log("[weapons] host: the client's hammer took the host's monster from " + before.ToString("F0") + " to " + SimMe.Health.ToString("F0"));
            Check(Mathf.Abs(before - SimMe.Health - game.HammerDamage) < 0.01f, "the client's swing hurt the host's monster " + game.HammerDamage);
            yield return Screenshot("08-host-after-the-client-swung");
            yield return WaitUntil(() => them.Weapon == MonsterState.NoItem, 15f, "the client throws the hammer away");
            Check(them.Weapon == MonsterState.NoItem, "the client's drop key threw the hammer away");

            // A water gun; the host's monster stands 20 m off.
            sim.SpawnGroundItem(GroundItemKind.WaterGun, them.Position);
            yield return WaitUntil(() => them.Weapon == (int)GroundItemKind.WaterGun, 5f, "the client's monster picks the water gun up");
            Vector2 at = them.Position;
            before = SimMe.Health;
            until = Time.realtimeSinceStartup + 20f;
            while (Time.realtimeSinceStartup < until && before - SimMe.Health < game.WaterDamage * 2f - 0.01f)
            {
                them.Position = at;
                SimMe.Position = at + (Vector2.left * 20f);
                SimMe.Knockback = Vector2.zero;
                yield return null;
            }

            Log("[weapons] host: the client's water took the host's monster from " + before.ToString("F0") + " to " + SimMe.Health.ToString("F0"));
            Check(before - SimMe.Health >= game.WaterDamage * 2f - 0.01f, "the client's water shots hurt the host's monster " + game.WaterDamage + " each");
            yield return WaitSeconds(3f);
        }

        IEnumerator WeaponsNetClient()
        {
            int mine = View.LocalSlot;
            int theirs = 1 - mine;
            HeldWeaponsView held = View.HeldWeapons;
            yield return WaitUntil(() => View.Latest.Monster(mine).Weapon == (int)GroundItemKind.Hammer, 25f, "the client's monster holds the host's hammer");
            yield return WaitSeconds(0.4f);
            Check(held.HeldBy(mine) != null && held.HeldBy(mine).parent == MyView.ArmRight, "the client draws the hammer at its monster's arm");
            float clientArm = Vector3.Angle(-MyView.ArmRight.up, MyView.transform.forward);
            Check(MyView.WeaponHoldWeight > 0.95f && clientArm < HeldArmMostDegrees, "the client holds the hammer out in front (story 093): " + MyView.WeaponHoldWeight.ToString("F2") + ", " + clientArm.ToString("F0") + " deg");
            Check(UiText("Hud_TankShots") == string.Format(Strings.HammerUsesFormat, Flow.Config.HammerUses), "the client's HUD shows the swings left: " + UiText("Hud_TankShots"));
            yield return WaitSeconds(0.6f);
            AimAt(View.DrawnFrame.Monster(theirs).Position);
            yield return WaitSeconds(0.6f);
            yield return Screenshot("09-client-hammer");
            yield return PulseLeftMouse();
            yield return WaitUntil(() => View.Latest.Monster(mine).WeaponUses == Flow.Config.HammerUses - 1, 3f, "the client swung");
            Check(View.Latest.Monster(mine).WeaponUses == Flow.Config.HammerUses - 1, "the swing counted on the host");

            // Story 095: the guest sees the blow as the host does, from the host's hit event.
            yield return WaitUntil(() => Ui.LastHitWord == Strings.HitWord(HitKind.Hammer), 2f, "the client shows the hammer's comic word");
            Check(Ui.LastHitWord == Strings.HitWord(HitKind.Hammer), "the client shows the hammer's word: \"" + Ui.LastHitWord + "\"");
            Check(View.Monsters[theirs].HitFaceShown == HitFace.Swirl, "the client shows the host's monster dizzy: " + View.Monsters[theirs].HitFaceShown);
            yield return Screenshot("11-client-sees-the-hammer-land");
            yield return WaitSeconds(1f);
            yield return PulseKey(Key.Q);

            // The host hands over the water gun as soon as the hammer is gone, so it may already be in hand.
            yield return WaitUntil(() => View.Latest.Monster(mine).Weapon != (int)GroundItemKind.Hammer, 3f, "thrown away");

            yield return WaitUntil(() => View.Latest.Monster(mine).Weapon == (int)GroundItemKind.WaterGun, 10f, "the client's monster holds the water gun");
            yield return WaitSeconds(0.6f);
            Transform clientGun = held.HeldBy(mine);
            float clientNozzle = clientGun != null ? Vector3.Angle(clientGun.forward, MyView.transform.forward) : 180f;
            Check(MyView.WeaponHoldWeight > 0.95f && clientNozzle < NozzleMostDegrees, "the client holds the water gun out with the nozzle ahead (story 093): " + MyView.WeaponHoldWeight.ToString("F2") + ", " + clientNozzle.ToString("F0") + " deg");
            int drawnBefore = held.DropsDrawn;
            for (int shot = 0; shot < 3; shot++)
            {
                AimAt(View.DrawnFrame.Monster(theirs).Position);
                yield return WaitSeconds(0.3f);
                yield return PulseLeftMouse();
                if (shot == 1)
                {
                    yield return WaitSeconds(0.05f);
                    yield return Screenshot("10-client-water");
                }

                yield return WaitSeconds(Flow.Config.WaterIntervalSeconds + 0.2f);
            }

            Check(held.DropsDrawn - drawnBefore >= 3, "the client drew its water shots flying: " + (held.DropsDrawn - drawnBefore));
            _lookTarget = null;
            yield return WaitSeconds(2f);
        }
    }
}
#endif
