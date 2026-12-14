using SkylineSquabble.AI;
using SkylineSquabble.Gameplay;
using SkylineSquabble.Presentation;
using UnityEngine;

namespace SkylineSquabble.App
{
    /// <summary>
    /// Runs the first-run tutorial (story 079): on the training ground against its dummy, with no clock,
    /// in which each step is set up (a thing to pick up, the opponent brought near) and passes when the player
    /// has done it. The screen reads <see cref="Progress"/> to show the step's card and to point at its control,
    /// and <see cref="TryGetPointedItem"/> for the thing on the ground a step sends the player to. Played
    /// through or skipped, it is marked seen and the menu comes back. While it runs the match's clock and its
    /// random things are held back; both come back as they were when it ends, however it ends. The training
    /// ground has no defence force: the tank's step, the only one that used it, went with story 125.
    /// </summary>
    public sealed class TutorialDirector : MonoBehaviour
    {
        public GameFlow Flow;
        public GameView View;

        [Tooltip("Seconds the last card ('Done!') stays before the menu comes back.")]
        public float EndingSeconds = 1.6f;

        bool _began;
        bool _subscribed;
        float _ending = -1f;

        // What the tutorial changed, to put back.
        bool _endless;
        bool _groundItems;

        /// <summary>True from the moment the tutorial is asked for until it ends.</summary>
        public bool Active { get; private set; }

        /// <summary>True while the last card shows.</summary>
        public bool Ending => _ending >= 0f;

        public TutorialProgress Progress { get; private set; }

        /// <summary>Called by the flow before its solo match starts: holds back the clock, the random things and the opponent.</summary>
        public void Prepare()
        {
            if (Active)
            {
                Restore();
            }

            GameConfig config = Flow.Config;
            _endless = config.Endless;
            _groundItems = config.GroundItems;
            config.Endless = true;
            config.GroundItems = false;
            Flow.AiCreated += StandStill;
            Progress = new TutorialProgress(config);
            Active = true;
            _began = false;
            _ending = -1f;
        }

        /// <summary>The match could not start: everything goes back as it was, nothing is marked.</summary>
        public void Abort()
        {
            Restore();
        }

        /// <summary>The skip button: marked seen, and back to the menu.</summary>
        public void Skip()
        {
            Finish(true);
        }

        static void StandStill(AiBrain brain)
        {
            brain.Passive = true;
        }

        void Update()
        {
            if (!Active)
            {
                return;
            }

            if (!_subscribed && View != null)
            {
                View.EventRaised += OnEvent;
                _subscribed = true;
            }

            // Left by the pause menu, or lost: it counts as seen, and the menu is already there.
            if (Flow.State == AppState.Menu && _began)
            {
                MarkSeen();
                Restore();
                return;
            }

            GameSimulation sim = Flow.Session != null ? Flow.Session.Simulation : null;
            if (Flow.State != AppState.InSession || sim == null || sim.Phase != MatchPhase.Fighting)
            {
                return;
            }

            MonsterState me = sim.Monsters[View.LocalSlot];
            if (!_began)
            {
                _began = true;
                Progress.Begin(me.Position, Flow.LocalInput.Yaw);
                SetUp(Progress.Current, sim, me);
            }

            if (Ending)
            {
                _ending -= Time.deltaTime;
                if (_ending < 0f)
                {
                    Finish(true);
                }

                return;
            }

            if (Progress.Track(me.Position, Flow.LocalInput.Yaw, Time.deltaTime))
            {
                if (Progress.Finished)
                {
                    _ending = EndingSeconds;
                }
                else
                {
                    SetUp(Progress.Current, sim, me);
                }
            }
        }

        void OnEvent(SimEvent simEvent)
        {
            if (Active && _began && !Ending)
            {
                Progress.Observe(in simEvent, View.LocalSlot);
            }
        }

        /// <summary>What a step needs in the world before the player can do it.</summary>
        void SetUp(TutorialStep step, GameSimulation sim, MonsterState me)
        {
            GameConfig config = Flow.Config;
            MonsterState foe = sim.Monsters[1 - View.LocalSlot];
            switch (step)
            {
                case TutorialStep.Slap:
                    foe.Position = ClearSpot(sim, me.Position, me.Facing, config.TutorialFoeMetres);
                    foe.Knockback = Vector2.zero;
                    break;

                case TutorialStep.PickUp:
                    // The opponent, still in front from the slap, steps back first: it would pick the hammer up itself.
                    foe.Position = ClearSpot(sim, me.Position, -me.Facing, config.TutorialItemMetres * 2f);
                    foe.Knockback = Vector2.zero;
                    sim.SpawnGroundItem(GroundItemKind.Hammer, ClearSpot(sim, me.Position, me.Facing, config.TutorialItemMetres));
                    break;

                case TutorialStep.Weapon:
                    // Within the hammer's reach, so the first swing lands.
                    foe.Position = ClearSpot(sim, me.Position, me.Facing, config.TutorialWeaponFoeMetres);
                    foe.Knockback = Vector2.zero;
                    break;

                case TutorialStep.Snack:
                    me.Health = Mathf.Min(me.Health, config.MaxHealth * config.TutorialSnackHealthShare);
                    sim.SpawnGroundItem(GroundItemKind.SnackMedium, ClearSpot(sim, me.Position, -me.Facing, config.TutorialItemMetres));
                    break;

                case TutorialStep.Drop:
                    if (!me.IsHoldingWeapon && me.HandIsFree)
                    {
                        sim.SpawnGroundItem(GroundItemKind.Hammer, me.Position);
                    }

                    break;
            }
        }

        /// <summary>
        /// The thing on the ground the current step sends the player to (story 125): the hammer of the pick-up step,
        /// and the snack of its step until it has been picked up. False when the step has none, is done, or the thing
        /// is gone. The screen puts its arrow over it.
        /// </summary>
        public bool TryGetPointedItem(out GroundItem item)
        {
            item = null;
            GameSimulation sim = Flow.Session != null ? Flow.Session.Simulation : null;
            if (!Active || !_began || Ending || sim == null || Progress == null || Progress.Finished || Progress.Done)
            {
                return false;
            }

            TutorialItem wanted = TutorialProgress.ItemOf(Progress.Current);
            if (wanted == TutorialItem.None)
            {
                return false;
            }

            foreach (GroundItem lying in sim.GroundItems)
            {
                if (wanted == TutorialItem.Snack ? GroundItem.IsSnack(lying.Kind) : GroundItem.IsWeapon(lying.Kind))
                {
                    item = lying;
                    return true;
                }
            }

            return false;
        }

        /// <summary>A spot this far away in the given way, or round it, clear of the standing buildings.</summary>
        Vector2 ClearSpot(GameSimulation sim, Vector2 from, Vector2 way, float distance)
        {
            GameConfig config = Flow.Config;
            Vector2 start = way.sqrMagnitude > 0.0001f ? way.normalized : Vector2.up;
            float limit = config.ArenaHalfSize - (config.MonsterRadius * 2f);
            for (int turn = 0; turn < 8; turn++)
            {
                Vector2 dir = Quaternion.Euler(0f, 0f, turn * 45f) * start;
                Vector2 spot = from + (dir * distance);
                if (Mathf.Abs(spot.x) > limit || Mathf.Abs(spot.y) > limit)
                {
                    continue;
                }

                bool clear = true;
                foreach (BuildingState building in sim.Buildings)
                {
                    if (building.Phase == BuildingPhase.Standing
                        && CollisionMath.DistanceToSquare(spot, building.Position, config.SpecOf(building.Size).FootprintHalfSize) < config.MonsterRadius + 1f)
                    {
                        clear = false;
                        break;
                    }
                }

                if (clear)
                {
                    return spot;
                }
            }

            return from + (start * distance);
        }

        void Finish(bool toMenu)
        {
            MarkSeen();
            Restore();
            if (toMenu && Flow.State != AppState.Menu)
            {
                Flow.ReturnToMenu();
            }
        }

        void MarkSeen()
        {
            Flow.Settings.TutorialSeen = true;
            Flow.Settings.Save();
        }

        void Restore()
        {
            if (!Active)
            {
                return;
            }

            GameConfig config = Flow.Config;
            config.Endless = _endless;
            config.GroundItems = _groundItems;
            Flow.AiCreated -= StandStill;
            Active = false;
            _began = false;
            _ending = -1f;
        }

        void OnDestroy()
        {
            Restore();
            if (_subscribed && View != null)
            {
                View.EventRaised -= OnEvent;
            }
        }

#if AUTOTEST
        /// <summary>Test hook: goes straight to a step and sets it up.</summary>
        public void JumpToForTesting(TutorialStep step)
        {
            GameSimulation sim = Flow.Session.Simulation;
            MonsterState me = sim.Monsters[View.LocalSlot];
            Progress.JumpTo(step, me.Position, Flow.LocalInput.Yaw);
            SetUp(step, sim, me);
        }
#endif
    }
}
