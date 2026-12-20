#if AUTOTEST
using System.Collections;
using SkylineSquabble.Gameplay;
using SkylineSquabble.Input;
using UnityEngine;

namespace SkylineSquabble.AutoTest
{
    /// <summary>Scripted play-throughs that use the real input path.</summary>
    public sealed partial class AutoPlayDriver
    {
        // Read from the scene in play each time: the training scene has more buildings than the match scene.
        BuildingPlacement[] Layout => View.Layout;

        partial void SelectExtra(string scenario, ref IEnumerator routine)
        {
            switch (scenario)
            {
                case "throw": routine = ThrowScenario(); break;
                case "melee": routine = MeleeScenario(); break;
                case "match-win": routine = MatchWinScenario(); break;
                case "time-up": routine = TimeUpScenario(); break;
                case "lose": routine = LoseScenario(); break;
                case "e2e": routine = EndToEndScenario(); break;
                case "esc": routine = EscScenario(); break;
                case "net-host": routine = NetHostScenario(); break;
                case "net-client": routine = NetClientScenario(); break;
                case "net-host-leaves": routine = NetHostLeavesScenario(); break;
                case "net-client-stays": routine = NetClientStaysScenario(); break;
                case "net-wait-host": routine = NetWaitHostScenario(); break;
                case "net-idle-client": routine = NetIdleClientScenario(); break;
                case "net-version": routine = NetRejectedScenario(SkylineSquabble.App.Strings.NoticeVersionMismatch, "09-version-refused"); break;
                case "net-third": routine = NetRejectedScenario(SkylineSquabble.App.Strings.NoticeRoomFull, "10-third-player-refused"); break;
                case "net-unreachable": routine = NetUnreachableScenario(); break;
                case "draw-screen": routine = DrawOnScreenScenario(); break;
                case "feel": routine = FeelScenario(); break;
                case "duel": routine = DuelScenario(); break;
                case "tp-carry": routine = ThirdPersonCarryScenario(); break;
                case "tp-camera": routine = CameraCollisionScenario(); break;
                case "settings": routine = SettingsScenario(); break;
                case "settings-load": routine = SettingsLoadScenario(); break;
                case "grab-ui": routine = GrabUiScenario(false); break;
                case "grab-ui-client": routine = GrabUiScenario(true); break;
                case "bars": routine = BarsScenario(); break;
                case "names": routine = NamesScenario(); break;
                case "names-load": routine = NamesLoadScenario(); break;
                case "net-names-host": routine = NetNamesScenario(true); break;
                case "net-names-client": routine = NetNamesScenario(false); break;
                case "spawn": routine = SpawnScenario(); break;
                case "ui-layout": routine = UiLayoutScenario(); break;
                case "sounds": routine = SoundsScenario(); break;
                case "perf-watch": routine = PerfWatchScenario(); break;
                case "slow-frames": routine = SlowFramesScenario(); break;
                case "physics": routine = PhysicsScenario(); break;
                case "anim": routine = AnimationScenario(); break;
                case "customize": routine = CustomizeScenario(); break;
                case "look-load": routine = LookLoadScenario(); break;
                case "net-look-host": routine = NetLookScenario(true); break;
                case "net-look-client": routine = NetLookScenario(false); break;
                case "music": routine = MusicScenario(); break;
                case "port-retry": routine = PortRetryScenario(); break;
                case "difficulty": routine = DifficultyScenario(); break;
                case "record-load": routine = RecordLoadScenario(); break;
                case "env": routine = EnvironmentScenario(); break;
                case "graphics": routine = GraphicsScenario(); break;
                case "graphics-load": routine = GraphicsLoadScenario(); break;
                case "post-compare": routine = PostCompareScenario(); break;
                case "display-mode": routine = DisplayModeScenario(); break;
                case "fullscreen-save": routine = FullscreenSaveScenario(); break;
                case "fullscreen-load": routine = FullscreenLoadScenario(); break;
                case "hud": routine = HudScenario(); break;
                case "real-observe": routine = RealObserveScenario(); break;
                case "defence-sense": routine = DefenceSenseScenario(); break;
                case "defence-fight": routine = DefenceFightScenario(); break;
                case "defence-path": routine = DefencePathScenario(); break;
                case "defence-net-host": routine = DefenceNetScenario(true); break;
                case "defence-net-client": routine = DefenceNetScenario(false); break;
                case "defence-grab": routine = DefenceGrabScenario(); break;
                case "items": routine = ItemsScenario(); break;
                case "items-net-host": routine = ItemsNetScenario(true); break;
                case "items-net-client": routine = ItemsNetScenario(false); break;
                case "weapons": routine = WeaponsScenario(); break;
                case "weapons-ai": routine = WeaponsAiScenario(); break;
                case "weapons-net-host": routine = WeaponsNetScenario(true); break;
                case "weapons-net-client": routine = WeaponsNetScenario(false); break;
                case "wheel": routine = WheelScenario(); break;
                case "wheel-wear": routine = WheelWearScenario(); break;
                case "hit-signs": routine = HitSignsScenario(); break;
                case "shoulder-side": routine = ShoulderSideScenario(); break;
                case "towers": routine = TowersScenario(); break;
                case "towers-ai": routine = TowersAiScenario(); break;
                case "towers-net-host": routine = TowersNetScenario(true); break;
                case "towers-net-client": routine = TowersNetScenario(false); break;
                case "sea": routine = SeaScenario(); break;
                case "sea-ai": routine = SeaAiScenario(); break;
                case "sea-net-host": routine = SeaNetScenario(true); break;
                case "sea-net-client": routine = SeaNetScenario(false); break;
                case "rage": routine = RageScenario(); break;
                case "rage-net-host": routine = RageNetScenario(true); break;
                case "rage-net-client": routine = RageNetScenario(false); break;
                case "ticket": routine = TicketScenario(); break;
                case "ticket-net-host": routine = TicketNetScenario(true); break;
                case "ticket-net-client": routine = TicketNetScenario(false); break;
                case "bubbles": routine = BubblesScenario(); break;
                case "bubbles-net-host": routine = BubblesNetScenario(true); break;
                case "bubbles-net-client": routine = BubblesNetScenario(false); break;
                case "city-buildings": routine = CityBuildingsScenario(); break;
                case "city-towers": routine = CityTowersScenario(); break;
                case "city-street": routine = CityStreetScenario(); break;
                case "weapon-pose": routine = WeaponPoseScenario(); break;
                case "rage-faces": routine = RageFacesScenario(); break;
                case "hit-faces": routine = HitFacesScenario(); break;
                case "hit-feel": routine = HitFeelScenario(); break;
                case "monster-moves": routine = MonsterMovesScenario(); break;
                case "throw-gravity": routine = ThrowGravityScenario(); break;
                case "defence-tank-fire": routine = DefenceTankFireScenario(); break;
                case "crosshair-grab": routine = CrosshairGrabScenario(); break;
                case "crosshair-net-host": routine = CrosshairNetScenario(true); break;
                case "crosshair-net-client": routine = CrosshairNetScenario(false); break;
                case "slap-key": routine = SlapKeyScenario(); break;
                case "slap-key-touch": routine = SlapKeyTouchScenario(); break;
                case "slap-net-host": routine = SlapNetScenario(true); break;
                case "slap-net-client": routine = SlapNetScenario(false); break;
                case "ranged-pull": routine = RangedPullScenario(); break;
                case "ranged-net-host": routine = RangedNetScenario(true); break;
                case "ranged-net-client": routine = RangedNetScenario(false); break;
                case "defence-wreck": routine = WreckScenario(); break;
                case "hand-time": routine = HandTimeScenario(); break;
                case "defence-wreck-host": routine = WreckNetScenario(true); break;
                case "defence-wreck-client": routine = WreckNetScenario(false); break;
                case "weapon-fronts": routine = WeaponFrontsScenario(); break;
                case "online-offline": routine = OnlineOfflineScenario(); break;
                case "quick-match": routine = QuickMatchScenario(); break;
                case "wheel-net-host": routine = WheelNetScenario(true); break;
                case "wheel-net-client": routine = WheelNetScenario(false); break;
                case "tutorial": routine = TutorialScenario(); break;
                case "tutorial-skip": routine = TutorialSkipScenario(); break;
                case "tutorial-look": routine = TutorialLookScenario(); break;
                case "maps": routine = MapsScenario(); break;
                case "defence-ai-tank": routine = DefenceAiTankScenario(); break;
                case "defence-grab-host": routine = DefenceGrabNetScenario(true); break;
                case "defence-grab-client": routine = DefenceGrabNetScenario(false); break;
                case "language": routine = LanguageScenario(); break;
                case "language-load": routine = LanguageLoadScenario(); break;
                case "gamepad": routine = GamepadScenario(); break;
                case "set": routine = SetScenario(); break;
                case "error-log": routine = ErrorLogScenario(); break;
                case "arms": routine = ArmsScenario(); break;
                case "preview": routine = PreviewScenario(); break;
                case "credits": routine = CreditsScenario(); break;
                case "store-shots": routine = StoreShotsScenario(); break;
                case "error-gate": routine = ErrorGateScenario(); break;
                case "soak": routine = SoakScenario(); break;
                case "achievements": routine = AchievementsScenario(); break;
                case "achievements-load": routine = AchievementsLoadScenario(); break;
                case "terrain": routine = TerrainScenario(); break;
                case "cutscene": routine = CutsceneScenario(); break;
                case "boot": routine = BootScenario(); break;
                case "training": routine = TrainingScenario(); break;
                case "training-save": routine = TrainingSaveScenario(); break;
                case "training-load": routine = TrainingLoadScenario(); break;
                case "save-corrupt-write": routine = SaveCorruptWriteScenario(); break;
                case "save-corrupt-load": routine = SaveCorruptLoadScenario(); break;
                case "jump": routine = JumpScenario(); break;
                case "zoom": routine = ZoomScenario(); break;
                case "zoom-load": routine = ZoomLoadScenario(); break;
                case "aim-assist-touch": routine = AimAssistScenario(LookDevice.Touch); break;
                case "aim-assist-pad": routine = AimAssistScenario(LookDevice.Pad); break;
                case "aim-assist-mouse": routine = AimAssistScenario(LookDevice.Mouse); break;
                case "net-jump-host": routine = NetJumpScenario(true); break;
                case "net-jump-client": routine = NetJumpScenario(false); break;
                default:
                    SelectLan(scenario, ref routine);
                    if (routine == null)
                    {
                        SelectUiFix(scenario, ref routine);
                    }

                    if (routine == null)
                    {
                        SelectUiOverhaul(scenario, ref routine);
                    }

                    if (routine == null)
                    {
                        SelectTouch(scenario, ref routine);
                    }

                    if (routine == null)
                    {
                        SelectStory036(scenario, ref routine);
                    }

                    if (routine == null)
                    {
                        SelectSecurity(scenario, ref routine);
                    }

                    if (routine == null)
                    {
                        SelectStory037(scenario, ref routine);
                    }

                    if (routine == null)
                    {
                        SelectImprovements(scenario, ref routine);
                    }

                    if (routine == null)
                    {
                        SelectPerfNet(scenario, ref routine);
                    }

                    if (routine == null)
                    {
                        SelectStory118(scenario, ref routine);
                    }

                    if (routine == null)
                    {
                        SelectStory126(scenario, ref routine);
                    }

                    if (routine == null)
                    {
                        SelectStory127(scenario, ref routine);
                    }

                    if (routine == null)
                    {
                        SelectStory128(scenario, ref routine);
                    }

                    if (routine == null)
                    {
                        SelectStory130(scenario, ref routine);
                    }

                    if (routine == null)
                    {
                        SelectStory131(scenario, ref routine);
                    }

                    if (routine == null)
                    {
                        SelectStory129(scenario, ref routine);
                    }

                    if (routine == null)
                    {
                        SelectViewTurn(scenario, ref routine);
                    }

                    if (routine == null)
                    {
                        SelectStory132(scenario, ref routine);
                    }

                    break;
            }
        }

        partial void SelectLan(string scenario, ref IEnumerator routine);

        partial void SelectUiFix(string scenario, ref IEnumerator routine);

        partial void SelectUiOverhaul(string scenario, ref IEnumerator routine);

        partial void SelectTouch(string scenario, ref IEnumerator routine);

        partial void SelectStory036(string scenario, ref IEnumerator routine);

        partial void SelectSecurity(string scenario, ref IEnumerator routine);

        partial void SelectStory037(string scenario, ref IEnumerator routine);

        partial void SelectImprovements(string scenario, ref IEnumerator routine);

        partial void SelectPerfNet(string scenario, ref IEnumerator routine);

        IEnumerator LoseScenario()
        {
            yield return StartSingleAndFight();
            float started = Time.realtimeSinceStartup;
            bool sawHolding = false;
            bool sawFlight = false;
            while (Latest.MatchPhase == MatchPhase.Fighting && Time.realtimeSinceStartup - started < Flow.Config.MatchSeconds + 5f)
            {
                sawHolding |= Foe.Held != MonsterState.NoBuilding;
                if (!sawFlight && View.ActiveThrowCount > 0)
                {
                    sawFlight = true;
                    yield return Screenshot("01-ai-throw-in-flight");
                }

                yield return null;
            }

            float elapsed = Time.realtimeSinceStartup - started;
            Check(sawHolding, "AI pulled up a building by itself");
            Check(sawFlight, "AI threw a building");
            Check(Latest.MatchPhase == MatchPhase.Finished && Latest.Winner == Foe_Slot, "idle player loses to the AI");
            Check(elapsed < Flow.Config.MatchSeconds, "AI finished inside the time limit, after " + elapsed.ToString("F1") + "s");
            Check(Me.Health <= 0f, "player has no health left");
            yield return Screenshot("02-defeated");
        }

        int Foe_Slot => 1 - View.LocalSlot;

        Vector2 RouteDirection(Vector2 destination)
        {
            return (CityRouter.NextWaypoint(Flow.Config.City, Me.Position, destination) - Me.Position).normalized;
        }

        BuildingSpec SpecAt(int building)
        {
            return Flow.Config.SpecOf(Layout[building].Size);
        }

        float EdgeDistance(int building)
        {
            return CollisionMath.DistanceToSquare(Me.Position, Layout[building].Position, SpecAt(building).FootprintHalfSize);
        }

        float Reach => Flow.Config.MonsterRadius + Flow.Config.GrabReach;

        int NearestStanding(BuildingSize? wanted = null)
        {
            int best = -1;
            float bestDistance = float.MaxValue;
            for (int i = 0; i < Layout.Length; i++)
            {
                // A tower (story 081) only when one is asked for: only a raging monster can pull one up (story 089).
                if (!View.IsStanding(i) || (wanted.HasValue && Layout[i].Size != wanted.Value)
                    || (!wanted.HasValue && Layout[i].Size == BuildingSize.Huge))
                {
                    continue;
                }

                float distance = EdgeDistance(i);
                if (distance < bestDistance)
                {
                    bestDistance = distance;
                    best = i;
                }
            }

            return best;
        }

        /// <summary>Walks with the movement keys until the predicate holds, sidestepping if blocked.</summary>
        IEnumerator WalkUntil(System.Func<Vector2> destination, System.Func<bool> arrived, float timeout, string label)
        {
            float deadline = Time.realtimeSinceStartup + timeout;
            float checkAt = Time.realtimeSinceStartup + 0.6f;
            Vector2 lastPosition = Me.Position;
            float sidestepUntil = 0f;
            Vector2 sidestep = Vector2.zero;
            while (!arrived())
            {
                if (Latest.MatchPhase != MatchPhase.Fighting)
                {
                    StopMoving();
                    yield break;
                }

                if (Time.realtimeSinceStartup > deadline)
                {
                    StopMoving();
                    if (_tolerateTimeouts)
                    {
                        Log("gave up reaching " + label);
                    }
                    else
                    {
                        Fail("could not reach " + label);
                    }

                    yield break;
                }

                float now = Time.realtimeSinceStartup;
                if (now >= checkAt)
                {
                    if ((Me.Position - lastPosition).magnitude < 0.8f)
                    {
                        Vector2 forward = (destination() - Me.Position).normalized;
                        sidestep = Random.value > 0.5f ? new Vector2(-forward.y, forward.x) : new Vector2(forward.y, -forward.x);
                        sidestepUntil = now + 0.45f;
                    }

                    lastPosition = Me.Position;
                    checkAt = now + 0.6f;
                }

                HoldMove(now < sidestepUntil ? sidestep : RouteDirection(destination()));
                yield return null;
            }

            StopMoving();
        }

        IEnumerator GrabBuilding(int building)
        {
            yield return WalkUntil(() => Layout[building].Position, () => EdgeDistance(building) <= Reach - 0.2f, 15f, "building " + building);
            if (Latest.MatchPhase != MatchPhase.Fighting)
            {
                yield break;
            }

            // In a live match the opponent can interrupt a grab (a hit, or its building landing on the one
            // being pulled up), and the match can end meanwhile. Neither is a fault, so the grab is tried
            // again; only a grab that never succeeds while the match is still on fails the scenario.
            // The crosshair on the building's wall halfway up, as a player puts it (story 096: only what it is on).
            const int attempts = 3;
            float lookHeight = _lookHeight;
            for (int attempt = 1; attempt <= attempts; attempt++)
            {
                _lookHeight = SpecAt(building).Height * 0.5f;
                AimAt(Layout[building].Position);
                yield return WaitSeconds(0.4f);
                yield return PulseLeftMouse();
                float until = Time.realtimeSinceStartup + 4f;
                bool started = false;
                while (Time.realtimeSinceStartup < until && Me.Held == MonsterState.NoBuilding && Latest.MatchPhase == MatchPhase.Fighting)
                {
                    started |= Me.Grabbing != MonsterState.NoBuilding;
                    if (started && Me.Grabbing == MonsterState.NoBuilding)
                    {
                        break;
                    }

                    yield return null;
                }

                if (Me.Held != MonsterState.NoBuilding || Latest.MatchPhase != MatchPhase.Fighting)
                {
                    break;
                }

                Log("grab attempt " + attempt + " at building " + building + " did not end in a lift (" + (started ? "interrupted" : "never started") + "); crosshair at "
                    + Flow.LocalInput.LastAim + ", " + CollisionMath.DistanceToSquare(Flow.LocalInput.LastAim, Layout[building].Position, SpecAt(building).FootprintHalfSize).ToString("F1")
                    + " m off it, " + EdgeDistance(building).ToString("F1") + " m from its wall, pitch " + Flow.LocalInput.Pitch.ToString("F0") + ", offered " + Ui.Offered + " " + Ui.OfferedBuilding);
                if (EdgeDistance(building) > Reach - 0.2f || !View.IsStanding(building))
                {
                    building = NearestStanding();
                    yield return WalkUntil(() => Layout[building].Position, () => EdgeDistance(building) <= Reach - 0.2f, 15f, "building " + building);
                }
            }

            _lookHeight = lookHeight;
            if (Latest.MatchPhase != MatchPhase.Fighting)
            {
                yield break;
            }

            // The game grabs whichever building the crosshair is on, which may be a neighbour of the one walked to.
            Check(Me.Held != MonsterState.NoBuilding, "holding a building within " + attempts + " tries");
            Log("holding building " + Me.Held + " after walking to " + building);
        }

        IEnumerator ApproachFoeWithin(float range)
        {
            yield return WalkUntil(() => Foe.Position, () => (Foe.Position - Me.Position).magnitude <= range, 50f, "throw range");
        }

        IEnumerator StartSingleAndFight()
        {
            yield return WaitSeconds(1f);
            Flow.StartSingle();
            yield return WaitUntil(() => View.InSession && Latest.MatchPhase == MatchPhase.Fighting, 12f, "fighting");
        }

        IEnumerator ThrowScenario()
        {
            // The opponent stands still, as the checks below say: a fighting AI slapped the monster while it pulled
            // the building up (a stun cancels the grab), walked off the landing spot after the aim was taken, or
            // stood on the empty slot so the building could not grow back. This checks grab, throw, damage and
            // regrow, not the AI.
            Flow.AiCreated += brain => brain.Passive = true;
            yield return StartSingleAndFight();

            int small = NearestStanding(BuildingSize.Small);
            float grabStart = Time.realtimeSinceStartup;
            yield return WalkUntil(() => Layout[small].Position, () => EdgeDistance(small) <= Reach - 0.2f, 15f, "small building");
            AimAt(Layout[small].Position);
            yield return WaitSeconds(0.4f);
            Vector2 positionAtGrab = Me.Position;
            HoldMove((Layout[small].Position - Me.Position).normalized);
            yield return PulseLeftMouse();
            Check(Me.Grabbing == small || Me.Held == small, "left click starts pulling up the nearby building");
            StopMoving();
            yield return WaitUntil(() => Me.Held == small, 3f, "lifted");
            Check(Me.Held == small, "building is held after the grab time");
            Check(!View.IsStanding(small), "held building left its slot");
            Log("grab position drift " + (Me.Position - positionAtGrab).magnitude + " after " + (Time.realtimeSinceStartup - grabStart) + "s");

            Vector2 before = Me.Position;
            Vector2 away = (Foe.Position - Me.Position).normalized;
            HoldMove(away);
            yield return WaitSeconds(0.5f);
            StopMoving();
            yield return WaitSeconds(0.2f);
            AimAt(Me.Position + (away * 12f));
            yield return WaitSeconds(0.4f);
            yield return Screenshot("01-holding-with-aim-preview");

            float foeHealth = Foe.Health;
            yield return ApproachFoeWithin(SpecAt(small).MaxRange * 0.75f);

            // Walking up is part of this scenario; what the throw then does is the point of it, so the
            // aim is checked first and the monster stepped aside if something stands in the way.
            yield return AimAtFoeWithClearLine(SpecAt(small).MaxRange * 0.5f);
            yield return PulseLeftMouse();
            Check(Me.Held == -1, "left click throws the held building");
            Check(View.ActiveThrowCount == 1, "one building is in the air");
            yield return Screenshot("02-in-flight-with-landing-marker");
            yield return WaitUntil(() => View.ActiveThrowCount == 0, 4f, "landing");
            Check(Foe.Health < foeHealth, "the stationary opponent lost health, now " + Foe.Health);
            float expected = SpecAt(small).Damage;
            Check(foeHealth - Foe.Health <= expected + 0.01f && foeHealth - Foe.Health >= (expected * Flow.Config.BlastEdgeDamageFactor) - 0.01f,
                "damage is within the configured falloff: " + (foeHealth - Foe.Health));
            Check(!View.IsStanding(small), "thrown building is gone from its slot");
            yield return Screenshot("03-after-impact");

            yield return WaitUntil(() => View.IsStanding(small), Flow.Config.RegrowSeconds + 3f, "regrow");
            Check(View.IsStanding(small), "thrown building grew back after the regrow time");
            yield return Screenshot("04-after-regrow");
        }

        IEnumerator MeleeScenario()
        {
            // The point is the player's slap. Since story 098 a fighting AI that holds a building steps back from a
            // player this close (its own blast would hit it), so the slap could miss a retreating opponent; the
            // opponent stands still here, as in "melee,ai=passive".
            Flow.AiCreated += brain => brain.Passive = true;
            yield return StartSingleAndFight();

            yield return WalkUntil(() => Foe.Position, () => (Foe.Position - Me.Position).magnitude <= Flow.Config.SlapRange - 0.3f, 25f, "melee range");
            yield return WaitSeconds(0.1f);
            float health = Foe.Health;
            Vector2 foeBefore = Foe.Position;
            AimAt(Foe.Position);
            yield return WaitSeconds(0.4f);
            Check(Ui.Offered == SkylineSquabble.UI.GameUI.OfferedAction.None, "the action key offers nothing at the opponent: " + Ui.Offered);
            yield return PulseLeftMouse();
            yield return WaitSeconds(0.2f);
            Check(Mathf.Approximately(health, Foe.Health), "the action key does not slap (story 097), health " + Foe.Health);
            yield return PulseSlap();
            yield return WaitSeconds(0.2f);
            Check(Foe.Health < health, "the slap key near the opponent hits, health " + Foe.Health);
            Check((Foe.Position - foeBefore).magnitude > 1f, "slap pushes the opponent back");
            float afterFirst = Foe.Health;
            yield return Screenshot("05-melee");
            yield return PulseSlap();
            Check(Mathf.Approximately(afterFirst, Foe.Health), "slap is on cooldown");
        }

        IEnumerator MatchWinScenario()
        {
            // The point is what the game does once the opponent's health reaches zero, not whether this
            // script outfights the AI: a fighting AI wins before the 3-4 throws land (the "lose" scenario
            // covers the AI winning). The regression suites always ran this as "match-win,ai=passive"; the
            // scenario now asks for that itself, so a bare "match-win" run checks the same thing.
            Flow.AiCreated += brain => brain.Passive = true;
            yield return StartSingleAndFight();
            Check(Mathf.Approximately(Me.Health, Flow.Config.MaxHealth) && Mathf.Approximately(Foe.Health, Flow.Config.MaxHealth), "both start at full health");

            int throws = 0;
            while (Latest.MatchPhase == MatchPhase.Fighting && throws < 12)
            {
                int target = NearestStanding(BuildingSize.Large);
                if (target < 0)
                {
                    target = NearestStanding();
                }

                if (target >= 0)
                {
                    yield return GrabBuilding(target);
                    int held = Me.Held != MonsterState.NoBuilding ? Me.Held : target;
                    yield return ApproachFoeWithin(SpecAt(held).MaxRange * 0.7f);
                    AimAt(Foe.Position);
                    yield return WaitSeconds(0.4f);
                    yield return PulseLeftMouse();
                    throws++;
                    // A round can end with the building still in the air: it then never lands.
                    yield return WaitUntil(() => View.ActiveThrowCount == 0 || Latest.MatchPhase != MatchPhase.Fighting, 4f, "landing " + throws);
                }

                yield return null;
            }

            yield return WaitUntil(() => Latest.MatchPhase == MatchPhase.Finished, 5f, "finished");
            Check(Latest.Winner == View.LocalSlot, "opponent at zero health means the local player wins");
            Check(Foe.Health <= 0f, "opponent has no health left");
            Log("match finished after " + throws + " throws");
            yield return Screenshot("01-finished");

            Vector2 foeBefore = Foe.Position;
            yield return NextRound();
            yield return WaitUntil(() => Latest.MatchPhase == MatchPhase.Countdown, 20f, "rematch countdown");
            Check(Mathf.Approximately(Me.Health, Flow.Config.MaxHealth) && Mathf.Approximately(Foe.Health, Flow.Config.MaxHealth), "rematch restores health");
            CheckStartPlacement();
            Log("rematch placement; foe was at " + foeBefore);
            bool allStanding = true;
            for (int i = 0; i < Layout.Length; i++)
            {
                allStanding &= View.IsStanding(i);
            }

            Check(allStanding, "rematch restores every building");
            yield return Screenshot("02-rematch-countdown");
            CheckClearOfName("Hud_Name" + View.LocalSlot, "Hud_SetPip" + View.LocalSlot + "_0", 6f, "the star for the round won stands after the HUD name");
            yield return WaitUntil(() => Latest.MatchPhase == MatchPhase.Fighting, 21f, "second fight");
        }

        IEnumerator TimeUpScenario()
        {
            // Run with "ai=passive": both stand still to the end. The sea (story 084) would hurt whichever stands
            // outside its circle, and the match would not be a draw.
            Flow.Config.SeaZone = false;
            yield return StartSingleAndFight();
            float started = Time.realtimeSinceStartup;
            yield return WaitUntil(() => Latest.MatchPhase == MatchPhase.Finished, Flow.Config.MatchSeconds + 6f, "time up");
            float elapsed = Time.realtimeSinceStartup - started;
            Check(Mathf.Abs(elapsed - Flow.Config.MatchSeconds) < 2f, "match ended on the timer after " + elapsed);
            Check(Latest.Winner == MatchRules.Draw, "equal health at time up is a draw");
        }
    }
}
#endif
