using System.Collections.Generic;
using UnityEngine;

namespace SkylineSquabble.Gameplay
{
    /// <summary>The rules of being hit: damage, knockback and stun, and rage (story 086).</summary>
    public sealed partial class GameSimulation
    {
        /// <summary>
        /// Rage (story 086, plan S11f; story 089): a standing monster rages while its health is at or below the
        /// rage line, with no time limit; healed above it, or knocked down, the rage ends. Checked after every hurt
        /// and heal of the step, the sea's too.
        /// </summary>
        void StepRage(float deltaTime)
        {
            foreach (MonsterState monster in Monsters)
            {
                bool rages = _config.Rage && !IsDown(monster) && monster.Health <= _config.RageHealth;
                if (rages == monster.Raging)
                {
                    continue;
                }

                monster.Raging = rages;
                _events.Add(new SimEvent
                {
                    Kind = rages ? SimEventKind.RageStarted : SimEventKind.RageEnded,
                    Monster = (sbyte)monster.Slot,
                    Other = -1,
                    A = monster.Position,
                    Value = monster.Health
                });
            }
        }

        /// <summary>How hard this monster hits: harder while it rages (story 086).</summary>
        float RageFactor(int slot)
        {
            return slot >= 0 && slot < Monsters.Length && Monsters[slot].IsRaging ? _config.RageDamageFactor : 1f;
        }

        /// <summary>Hurts, stuns and pushes a monster; <paramref name="kind"/> is what hit it, for the screens (story 095).</summary>
        void ApplyHit(MonsterState victim, int attacker, float damage, Vector2 knockback, float stunSeconds, HitKind kind)
        {
            // On the Ferris wheel a blow does not knock the rider off (story 122): the wheel takes it too.
            if (victim.RidingWheel)
            {
                HitWheelRider(victim, attacker, damage, kind);
                return;
            }

            victim.Health = Mathf.Max(0f, victim.Health - damage);
            victim.Knockback = knockback;
            victim.Velocity = Vector2.zero;
            victim.VerticalSpeed = Mathf.Min(victim.VerticalSpeed, 0f);
            victim.DashTimer = 0f;

            // Story 098: a water shot or a held tank's shell hurts and pushes, but a pull goes on and a building or
            // tank in hand stays there.
            bool busy = victim.Action == MonsterAction.Grabbing || victim.IsHolding || victim.IsHoldingTank;
            if (IsRanged(kind) && busy)
            {
                AddHitEvent(victim, attacker, damage, kind);
                return;
            }

            victim.Action = MonsterAction.Stunned;
            victim.ActionTimer = stunSeconds;

            if (victim.GrabTarget != MonsterState.NoBuilding || victim.GrabTank != MonsterState.NoTank)
            {
                _events.Add(new SimEvent { Kind = SimEventKind.GrabCancelled, Monster = (sbyte)victim.Slot, Building = (short)victim.GrabTarget });
                victim.GrabTarget = MonsterState.NoBuilding;
                victim.GrabTank = MonsterState.NoTank;
            }

            if (victim.IsHolding)
            {
                DropHeld(victim);
            }

            if (victim.IsHoldingTank)
            {
                BreakHeldTank(victim);
            }

            AddHitEvent(victim, attacker, damage, kind);
        }

#if AUTOTEST
        /// <summary>
        /// Test builds only (story 114): a blow from one monster to another, as a slap lands, without the walk up to it.
        /// A world's blow when <paramref name="attacker"/> is the victim itself.
        /// </summary>
        public void StrikeForTesting(int victim, int attacker, float damage)
        {
            if (Phase == MatchPhase.Fighting && victim >= 0 && victim < Monsters.Length && !IsDown(Monsters[victim]))
            {
                ApplyHit(Monsters[victim], attacker, damage, Vector2.zero, _config.SlapStunSeconds, HitKind.Slap);
            }
        }
#endif

        /// <summary>
        /// A hit from afar: a water shot or a shell from a tank in hand (story 098). It does not stop a pull nor knock
        /// anything out of the hands.
        /// </summary>
        public static bool IsRanged(HitKind kind)
        {
            return kind == HitKind.Water || kind == HitKind.Shell;
        }

        void AddHitEvent(MonsterState victim, int attacker, float damage, HitKind kind)
        {
            _events.Add(new SimEvent
            {
                Kind = SimEventKind.MonsterHit,
                Monster = (sbyte)victim.Slot,
                Other = (sbyte)attacker,
                Size = (byte)kind,
                A = victim.Position,
                Value = damage,
                Value2 = victim.Health
            });
        }

        /// <summary>
        /// Damage from the world rather than the opponent, such as a defence force shell. It hurts but
        /// does not stun, push or make the monster drop anything, so it never interrupts the duel.
        /// </summary>
        /// <returns>False when the hit was ignored: no match is being fought or the monster is already beaten.</returns>
        public bool ApplyHazardHit(int slot, float damage, Vector2 from)
        {
            if (Phase != MatchPhase.Fighting || slot < 0 || slot >= Monsters.Length || damage <= 0f)
            {
                return false;
            }

            MonsterState victim = Monsters[slot];
            if (victim.Health <= 0f)
            {
                return false;
            }

            victim.Health = Mathf.Max(0f, victim.Health - damage);
            _events.Add(new SimEvent
            {
                Kind = SimEventKind.HazardHit,
                Monster = (sbyte)slot,
                Other = -1,
                A = victim.Position,
                B = from,
                Value = damage,
                Value2 = victim.Health
            });
            return true;
        }
    }
}
