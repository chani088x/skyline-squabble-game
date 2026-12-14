using SkylineSquabble.Gameplay;
using UnityEngine;

namespace SkylineSquabble.App
{
    /// <summary>
    /// The steps of the first-run tutorial (story 079), in the order they are taught. The tank's step, once the last,
    /// went with story 125.
    /// </summary>
    public enum TutorialStep : byte
    {
        Move,
        Look,
        Jump,
        Dash,
        Pull,
        Throw,
        Slap,
        Health,
        PickUp,
        Weapon,
        Snack,
        Drop
    }

    /// <summary>Which control a step's card shows.</summary>
    public enum TutorialControl : byte
    {
        None,
        Move,
        Look,
        Jump,
        Dash,
        Action,
        Eat,
        Drop,

        /// <summary>The slap's own key (story 097).</summary>
        Slap
    }

    /// <summary>A thing on the ground a step sends the player to (story 125): the screen puts an arrow over it.</summary>
    public enum TutorialItem : byte
    {
        None,

        /// <summary>The weapon to pick up.</summary>
        Weapon,

        /// <summary>The snack, until it is in the pouch.</summary>
        Snack
    }

    /// <summary>
    /// How far the first-run tutorial has got (story 079), apart from the screen and the match: one step at a
    /// time, each done by what the player does (a move, a turn of the view, an event of the rules) or, for the
    /// steps that only point at the HUD, by a moment's look. A done step waits a moment before the next.
    /// </summary>
    public sealed class TutorialProgress
    {
        /// <summary>
        /// The steps, in order (the plan's S10 list; the health bar is a look, the map's look went with the map,
        /// story 103, and the tank with story 125): twelve, from moving to throwing a weapon away.
        /// </summary>
        public static readonly TutorialStep[] Order =
        {
            TutorialStep.Move, TutorialStep.Look, TutorialStep.Jump, TutorialStep.Dash, TutorialStep.Pull, TutorialStep.Throw,
            TutorialStep.Slap, TutorialStep.Health, TutorialStep.PickUp, TutorialStep.Weapon, TutorialStep.Snack,
            TutorialStep.Drop
        };

        readonly GameConfig _config;
        Vector2 _start;
        float _lastYaw;
        float _turned;
        float _shown;
        float _pause;

        public TutorialProgress(GameConfig config)
        {
            _config = config;
        }

        /// <summary>The step being taught, an index into <see cref="Order"/>; past the end when all are done.</summary>
        public int Index { get; private set; }

        public bool Finished => Index >= Order.Length;

        public TutorialStep Current => Order[Mathf.Clamp(Index, 0, Order.Length - 1)];

        /// <summary>True from the moment the current step is done until the next one begins.</summary>
        public bool Done { get; private set; }

        /// <summary>
        /// The control a step's card shows. None for the health bar, which is only looked at, and for picking up,
        /// which is done by walking onto the thing (story 125: the card showed the action key, which does nothing there).
        /// </summary>
        public static TutorialControl ControlOf(TutorialStep step)
        {
            switch (step)
            {
                case TutorialStep.Move: return TutorialControl.Move;
                case TutorialStep.Look: return TutorialControl.Look;
                case TutorialStep.Jump: return TutorialControl.Jump;
                case TutorialStep.Dash: return TutorialControl.Dash;
                case TutorialStep.Snack: return TutorialControl.Eat;
                case TutorialStep.Drop: return TutorialControl.Drop;
                case TutorialStep.Slap: return TutorialControl.Slap;
                case TutorialStep.Health:
                case TutorialStep.PickUp:
                    return TutorialControl.None;
                default: return TutorialControl.Action;
            }
        }

        /// <summary>True for a step whose card has no control to light: done, it shows a check instead (story 125).</summary>
        public static bool ShowsCheck(TutorialStep step)
        {
            return ControlOf(step) == TutorialControl.None;
        }

        /// <summary>The thing on the ground a step sends the player to, if any (story 125).</summary>
        public static TutorialItem ItemOf(TutorialStep step)
        {
            switch (step)
            {
                case TutorialStep.PickUp: return TutorialItem.Weapon;
                case TutorialStep.Snack: return TutorialItem.Snack;
                default: return TutorialItem.None;
            }
        }

        /// <summary>Starts measuring the current step from where the monster is and where the view looks.</summary>
        public void Begin(Vector2 position, float yaw)
        {
            _start = position;
            _lastYaw = yaw;
            _turned = 0f;
            _shown = 0f;
            Done = false;
        }

        /// <summary>
        /// The step's own measure: how far the monster has moved, how far the view has turned, how long a HUD
        /// step has been shown. Then, once done, the pause before the next. True when the next step begins.
        /// </summary>
        public bool Track(Vector2 position, float yaw, float deltaTime)
        {
            if (Finished)
            {
                return false;
            }

            if (Done)
            {
                _pause -= deltaTime;
                if (_pause > 0f)
                {
                    return false;
                }

                Index++;
                Begin(position, yaw);
                return true;
            }

            _turned += Mathf.Abs(Mathf.DeltaAngle(_lastYaw, yaw));
            _lastYaw = yaw;
            _shown += deltaTime;
            switch (Current)
            {
                case TutorialStep.Move:
                    if ((position - _start).magnitude >= _config.TutorialMoveMetres)
                    {
                        Complete();
                    }

                    break;

                case TutorialStep.Look:
                    if (_turned >= _config.TutorialLookDegrees)
                    {
                        Complete();
                    }

                    break;

                case TutorialStep.Health:
                    if (_shown >= _config.TutorialShowSeconds)
                    {
                        Complete();
                    }

                    break;
            }

            return false;
        }

        /// <summary>What the rules did: done when it is what the current step asks of the local monster.</summary>
        public void Observe(in SimEvent simEvent, int localSlot)
        {
            if (Finished || Done || simEvent.Monster != localSlot)
            {
                return;
            }

            if (Matches(Current, simEvent.Kind))
            {
                Complete();
            }
        }

        /// <summary>The event that does a step, by the local monster.</summary>
        public static bool Matches(TutorialStep step, SimEventKind kind)
        {
            switch (step)
            {
                case TutorialStep.Jump: return kind == SimEventKind.Jumped;
                case TutorialStep.Dash: return kind == SimEventKind.Dashed;
                case TutorialStep.Pull: return kind == SimEventKind.Grabbed;
                case TutorialStep.Throw: return kind == SimEventKind.ThrowStarted;
                case TutorialStep.Slap: return kind == SimEventKind.Slapped;
                case TutorialStep.PickUp: return kind == SimEventKind.ItemPicked;
                case TutorialStep.Weapon: return kind == SimEventKind.WeaponSwung || kind == SimEventKind.WaterFired;
                case TutorialStep.Snack: return kind == SimEventKind.SnackEaten;
                case TutorialStep.Drop: return kind == SimEventKind.WeaponBroken;
                default: return false;
            }
        }

        /// <summary>Passes the current step as done.</summary>
        public void Complete()
        {
            if (Finished || Done)
            {
                return;
            }

            Done = true;
            _pause = _config.TutorialPauseSeconds;
        }

#if AUTOTEST
        /// <summary>Test hook: goes straight to a step.</summary>
        public void JumpTo(TutorialStep step, Vector2 position, float yaw)
        {
            Index = System.Array.IndexOf(Order, step);
            Begin(position, yaw);
        }
#endif
    }
}
