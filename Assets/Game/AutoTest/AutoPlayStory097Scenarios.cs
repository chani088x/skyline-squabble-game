#if AUTOTEST
using System.Collections;
using SkylineSquabble.App;
using SkylineSquabble.Gameplay;
using SkylineSquabble.Input;
using SkylineSquabble.Presentation;
using SkylineSquabble.UI;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;

namespace SkylineSquabble.AutoTest
{
    /// <summary>
    /// Story 097, the slap on its own key. <c>slap-key</c>: with nobody near the slap key swings at the air with a
    /// whoosh and its cooldown; the action key at the opponent in reach does nothing, the slap key slaps; a pad's RB
    /// slaps; with a building in hand the slap key does nothing; settings lists the slap key on the right mouse
    /// button. <c>slap-key-touch</c>: the controller has a slap button while the hands are free, a tap on it slaps
    /// and the action button at the opponent does not; it gives way while a building is in hand.
    /// <c>slap-net-host</c> and <c>slap-net-client</c>: the client slaps the host with its slap key.
    /// </summary>
    public sealed partial class AutoPlayDriver
    {
        int _slapsByOther;

        void CountSlapsByOther(SimEvent simEvent)
        {
            if (simEvent.Kind == SimEventKind.Slapped && simEvent.Monster != View.LocalSlot && simEvent.Other == View.LocalSlot)
            {
                _slapsByOther++;
            }
        }

        IEnumerator SlapKeyScenario()
        {
            yield return StartPassiveSingle();
            GameConfig game = Flow.Config;
            game.GroundItemMax = 0;
            yield return StandInTheOpen();
            Vector2 stand = SimMe.Position;
            Vector2 ahead = Ahead();
            AudioDirector audio = FindAnyObjectByType<AudioDirector>();
            Animator animator = MyView.Animator;
            Check(Flow.LocalInput.KeyLabel(RebindSlot.Slap) == Strings.MouseRight, "the slap is on the right mouse button by default: " + Flow.LocalInput.KeyLabel(RebindSlot.Slap));

            // Nobody near: the slap key swings at the air, with a whoosh, and the cooldown runs.
            float until = Time.realtimeSinceStartup + 0.8f;
            while (Time.realtimeSinceStartup < until)
            {
                SimMe.Position = stand;
                Place(1 - View.LocalSlot, stand - (ahead * 60f), ahead);
                yield return null;
            }

            int whooshes = audio.TimesPlayed(AudioDirector.Cue.Dash);
            float health = SimFoe.Health;
            yield return PulseSlap();
            Check(SimMe.SlapCooldown > 0f, "a swing at the air starts the slap's cooldown: " + SimMe.SlapCooldown.ToString("F2"));
            bool swung = false;
            yield return SawState(animator, animator.GetLayerIndex(MonsterView.ActionLayerName), MonsterView.SlapState, 0.4f, value => swung = value);
            Check(swung, "with nobody near, the slap key swings at the air");
            Check(audio.TimesPlayed(AudioDirector.Cue.Dash) > whooshes, "with a whoosh");
            Check(Mathf.Approximately(health, SimFoe.Health), "and hurts nobody");
            yield return WaitSeconds(game.SlapCooldownSeconds + 0.2f);
            yield return PulseSlap();
            yield return WaitSeconds(0.1f);
            yield return Screenshot("01-air-swing");

            // The opponent in reach: the action key offers and does nothing, the slap key slaps.
            yield return WaitSeconds(game.SlapCooldownSeconds + 0.2f);
            yield return ReadyForABlow(stand, ahead, game.SlapRange - 0.6f);
            AimAt(SimFoe.Position);
            yield return WaitSeconds(0.4f);
            Check(Ui.Offered == GameUI.OfferedAction.None, "the crosshair on the opponent offers nothing for the action key: " + Ui.Offered);
            health = SimFoe.Health;
            yield return PulseLeftMouse();
            yield return WaitSeconds(0.3f);
            Check(Mathf.Approximately(health, SimFoe.Health), "the action key at the opponent in reach does not slap: " + SimFoe.Health);
            yield return PulseSlap();
            yield return WaitSeconds(0.12f);
            yield return Screenshot("02-slap-key-hits");
            Check(SimFoe.Health < health, "the slap key slaps the opponent in reach: " + SimFoe.Health);

            // A pad's RB slaps, and its prompt names RB.
            yield return WaitSeconds(game.SlapCooldownSeconds + 0.2f);
            yield return ReadyForABlow(stand, ahead, game.SlapRange - 0.6f);
            AimAt(SimFoe.Position);
            yield return WaitSeconds(0.4f);
            _lookTarget = null;
            yield return null;
            health = SimFoe.Health;
            yield return PadPress(GamepadButton.RightShoulder);
            yield return WaitSeconds(0.2f);
            Check(Flow.LocalInput.UsingGamepad && Flow.LocalInput.PromptLabel(RebindSlot.Slap) == Strings.PadSlap, "with the pad in use the slap is named after RB: " + Flow.LocalInput.PromptLabel(RebindSlot.Slap));
            Check(SimFoe.Health < health, "RB slaps: " + SimFoe.Health);
            yield return PulseKey(Key.H);

            // With a building in hand the slap key does nothing.
            yield return WaitSeconds(game.SlapCooldownSeconds + 0.2f);
            Place(1 - View.LocalSlot, stand - (ahead * 60f), ahead);
            int building = NearestStanding(BuildingSize.Small);
            yield return GrabBuilding(building);
            Check(SimMe.IsHolding, "a building is in hand");
            Vector2 at = SimMe.Position;
            until = Time.realtimeSinceStartup + 0.8f;
            while (Time.realtimeSinceStartup < until)
            {
                Place(1 - View.LocalSlot, at + (ViewForward * (game.SlapRange - 0.8f)), -ViewForward);
                SimFoe.Health = game.MaxHealth;
                yield return null;
            }

            AimAt(SimFoe.Position);
            yield return WaitSeconds(0.3f);
            health = SimFoe.Health;
            int held = SimMe.HeldBuilding;
            yield return PulseSlap();
            yield return WaitSeconds(0.4f);
            Check(Mathf.Approximately(health, SimFoe.Health) && SimMe.HeldBuilding == held, "with a building in hand the slap key does nothing: " + SimFoe.Health + ", held " + SimMe.HeldBuilding);
            yield return PressDrop();
            yield return WaitSeconds(0.5f);

            // Settings lists the slap key, in two columns that fit the screen.
            yield return PulseKey(Key.Escape);
            yield return WaitSeconds(0.3f);
            Check(MenuFind("Btn_Key_Slap") != null && ButtonLabel(RebindSlot.Slap) == Strings.MouseRight, "settings lists the slap key on the right mouse button: " + ButtonLabel(RebindSlot.Slap));
            int clashes = 0;
            for (int i = 0; i < LocalPlayerInput.SlotCount; i++)
            {
                Rect row = ScreenRect("Btn_Key_" + (RebindSlot)i);
                clashes += row.Overlaps(ScreenRect("Btn_ResetKeys")) ? 1 : 0;
                for (int j = i + 1; j < LocalPlayerInput.SlotCount; j++)
                {
                    clashes += row.Overlaps(ScreenRect("Btn_Key_" + (RebindSlot)j)) ? 1 : 0;
                }
            }

            Check(clashes == 0, "the key buttons stand clear of each other: " + clashes + " overlaps");
            CheckUiFitsScreen("settings with the slap key");
            yield return Screenshot("03-settings-slap-key");
            yield return PulseKey(Key.Escape);
            yield return WaitSeconds(0.3f);
        }

        IEnumerator SlapKeyTouchScenario()
        {
            Flow.AiCreated += brain => brain.Passive = true;
            yield return WaitSeconds(1.5f);
            Check(Ui.TouchActive, "started with the on-screen controller");
            yield return ClickButton("Btn_Single");
            yield return WaitUntil(() => IsFighting, 40f, CheckerPhaseFighting);
            GameConfig game = Flow.Config;
            game.GroundItemMax = 0;
            yield return StandInTheOpen();
            Vector2 stand = SimMe.Position;
            Vector2 ahead = Ahead();

            Check(IsShown("Touch_Slap") && UiTextUnder("Touch_Slap", Strings.TouchSlap), "with empty hands the controller has a slap button");
            CheckTouchPartsApart("with the slap button", "Hud_TimerPlate", "Hud_NamePlate0", "Hud_NamePlate1", "Hud_HpPlate0");

            // The opponent in reach: the action button does not slap, the slap button does.
            yield return ReadyForABlow(stand, ahead, game.SlapRange - 0.6f);
            AimAt(SimFoe.Position);
            yield return WaitSeconds(0.4f);
            _lookTarget = null;
            float health = SimFoe.Health;
            yield return ClickButton("Touch_Action");
            yield return WaitSeconds(0.3f);
            Check(Mathf.Approximately(health, SimFoe.Health), "the action button at the opponent does not slap: " + SimFoe.Health);
            yield return ClickButton("Touch_Slap");
            yield return WaitSeconds(0.12f);
            yield return Screenshot("04-touch-slap-button");
            Check(SimFoe.Health < health, "a tap on the slap button slaps: " + SimFoe.Health);

            // A building in hand: the slap button gives way to letting go.
            Place(1 - View.LocalSlot, stand - (ahead * 60f), ahead);
            int building = NearestStanding(BuildingSize.Small);
            float half = game.SpecOf(BuildingSize.Small).FootprintHalfSize;
            SimMe.Position = Layout[building].Position + new Vector2(half + game.MonsterRadius + 1f, 0f);
            yield return WaitSeconds(0.3f);
            Vector2 toBuilding = Layout[building].Position - SimMe.Position;
            Flow.LocalInput.ResetLook(Mathf.Atan2(toBuilding.x, toBuilding.y) * Mathf.Rad2Deg, -30f);
            yield return WaitSeconds(0.5f);
            yield return ClickButton("Touch_Action");
            yield return WaitUntil(() => SimMe.IsHolding, 4f, "the building is pulled up");
            yield return WaitSeconds(0.3f);
            Check(!IsShown("Touch_Slap") && IsShown("Touch_Cancel"), "with a building in hand the slap button gives way to letting go");
            yield return Screenshot("05-touch-building-in-hand");
            yield return ClickButton("Touch_Cancel");
            yield return WaitUntil(() => !SimMe.IsHolding, 2f, "let go");
            yield return WaitSeconds(0.3f);
            Check(IsShown("Touch_Slap"), "hands free again, the slap button is back");
        }

        IEnumerator SlapNetScenario(bool isHost)
        {
            yield return WaitSeconds(1.5f);
            yield return isHost ? ClickButton("Btn_Host") : JoinByAddress();
            yield return WaitUntil(() => IsFighting, 40f, CheckerPhaseFighting);
            Flow.Config.GroundItemMax = 0;
            yield return WaitSeconds(1f);
            if (isHost)
            {
                yield return SlapNetHost();
            }
            else
            {
                yield return SlapNetClient();
            }
        }

        IEnumerator SlapNetHost()
        {
            GameSimulation sim = Flow.Session.Simulation;
            MonsterState them = sim.Monsters[1 - View.LocalSlot];
            Vector2 spot = RoadPoint(0f);
            View.EventRaised += CountSlapsByOther;
            for (int i = 0; i < 20; i++)
            {
                SimMe.Position = spot;
                them.Position = spot + (Vector2.right * (Flow.Config.SlapRange - 1.5f));
                yield return null;
            }

            float health = SimMe.Health;
            yield return WaitUntil(() => _slapsByOther > 0, 20f, "the guest's slap lands on the host");
            Check(_slapsByOther > 0 && SimMe.Health < health, "the guest slapped the host with its slap key: health " + SimMe.Health);
            yield return WaitSeconds(0.1f);
            yield return Screenshot("06-host-slapped-by-guest");
            View.EventRaised -= CountSlapsByOther;
            yield return WaitSeconds(3f);
        }

        IEnumerator SlapNetClient()
        {
            float reach = Flow.Config.SlapRange;
            yield return WaitUntil(() => (Foe.Position - Me.Position).magnitude < reach, 15f, "standing beside the host");
            yield return WaitSeconds(1f);
            AimAt(Foe.Position);
            yield return WaitSeconds(0.6f);
            float health = Foe.Health;
            yield return PulseSlap();
            yield return WaitUntil(() => Foe.Health < health, 3f, "the client's slap lands");
            Check(Foe.Health < health, "the client's slap key slapped the host: " + Foe.Health);
            yield return Screenshot("07-client-slaps-host");
            yield return WaitSeconds(4f);
        }
    }
}
#endif
