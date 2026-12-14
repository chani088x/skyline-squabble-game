using System.Collections.Generic;
using UnityEngine;

namespace SkylineSquabble.Gameplay
{
    /// <summary>The rules of the rising sea (story 084).</summary>
    public sealed partial class GameSimulation
    {
        /// <summary>
        /// Lays out this round's sea (story 084): the last circle around the Ferris wheel or a tower, then each
        /// earlier one around the one after it, so every circle holds the next. Before the first stage the dry
        /// circle covers the whole arena.
        /// </summary>
        void PlanSea()
        {
            SeaStage[] stages = _config.SeaStages ?? System.Array.Empty<SeaStage>();
            Sea.Active = _config.SeaZone && !_config.Endless && stages.Length > 0;
            Sea.Stage = 0;
            Sea.NextShown = false;
            System.Array.Clear(_seaHurt, 0, _seaHurt.Length);
            System.Array.Clear(_seaHurtSeconds, 0, _seaHurtSeconds.Length);
            int count = stages.Length;
            if (_seaCenters.Length != count + 1)
            {
                _seaCenters = new Vector2[count + 1];
                _seaRadii = new float[count + 1];
            }

            if (!Sea.Active)
            {
                Sea.Center = Vector2.zero;
                Sea.Radius = float.MaxValue;
                return;
            }

            for (int k = 1; k <= count; k++)
            {
                _seaRadii[k] = Mathf.Max(1f, stages[k - 1].Radius);
            }

            _seaCenters[count] = ChooseLastCircleTarget() + RandomInDisc(_config.SeaFinalOffset);
            for (int k = count - 1; k >= 1; k--)
            {
                _seaCenters[k] = InsideArena(_seaCenters[k + 1], Mathf.Max(0f, _seaRadii[k] - _seaRadii[k + 1]));
            }

            _seaCenters[0] = _seaCenters[1];
            _seaRadii[0] = CoverArena(_seaCenters[1]);
            Sea.Center = _seaCenters[0];
            Sea.Radius = _seaRadii[0];
            Sea.NextCenter = Sea.Center;
            Sea.NextRadius = Sea.Radius;
        }

        /// <summary>What the last circle is around: the Ferris wheel on its stand or a tower, at random; the arena's middle when there is neither.</summary>
        Vector2 ChooseLastCircleTarget()
        {
            int towers = 0;
            foreach (BuildingState building in Buildings)
            {
                towers += building.Size == BuildingSize.Huge ? 1 : 0;
            }

            bool wheel = Wheel.Phase != WheelPhase.Gone;
            int choices = towers + (wheel ? 1 : 0);
            if (choices == 0)
            {
                return Vector2.zero;
            }

            int pick = _seaRandom.Next(choices);
            if (wheel && pick == towers)
            {
                return Wheel.Home;
            }

            foreach (BuildingState building in Buildings)
            {
                if (building.Size == BuildingSize.Huge && pick-- == 0)
                {
                    return building.Position;
                }
            }

            return Vector2.zero;
        }

        Vector2 RandomInDisc(float radius)
        {
            float angle = (float)_seaRandom.NextDouble() * Mathf.PI * 2f;
            float distance = Mathf.Sqrt((float)_seaRandom.NextDouble()) * radius;
            return new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * distance;
        }

        /// <summary>A point at most <paramref name="reach"/> from <paramref name="around"/> and inside the arena, where it can find one.</summary>
        Vector2 InsideArena(Vector2 around, float reach)
        {
            const int Tries = 8;
            float half = _config.ArenaHalfSize;
            for (int attempt = 0; attempt < Tries; attempt++)
            {
                Vector2 point = around + RandomInDisc(reach);
                if (Mathf.Abs(point.x) <= half && Mathf.Abs(point.y) <= half)
                {
                    return point;
                }
            }

            return around;
        }

        /// <summary>A radius from this middle that takes in every corner of the arena.</summary>
        float CoverArena(Vector2 center)
        {
            float half = _config.ArenaHalfSize;
            float wide = Mathf.Max(Mathf.Abs(center.x - half), Mathf.Abs(center.x + half));
            float deep = Mathf.Max(Mathf.Abs(center.y - half), Mathf.Abs(center.y + half));
            return new Vector2(wide, deep).magnitude + _config.MonsterRadius + 1f;
        }

        /// <summary>
        /// The clock moves the sea, the world border (story 084): each stage begins at its seconds left and the
        /// water rises to its circle; the next circle is shown a little before. Outside the dry circle a monster
        /// loses health, and what it lost is told every <see cref="GameConfig.SeaHurtNoteSeconds"/> it stays there
        /// (story 123), so the screen can show a number.
        /// </summary>
        void StepSea(float deltaTime)
        {
            if (!Sea.Active)
            {
                return;
            }

            SeaStage[] stages = _config.SeaStages;
            float left = PhaseTimer;
            while (Sea.Stage < stages.Length && left <= stages[Sea.Stage].StartsAt)
            {
                Sea.Stage++;
                _events.Add(new SimEvent
                {
                    Kind = SimEventKind.SeaRising,
                    Monster = 0,
                    Other = -1,
                    Size = (byte)Sea.Stage,
                    A = _seaCenters[Sea.Stage],
                    Value = _seaRadii[Sea.Stage],
                    Value2 = stages[Sea.Stage - 1].Seconds
                });
            }

            bool rising = false;
            if (Sea.Stage > 0)
            {
                SeaStage stage = stages[Sea.Stage - 1];
                float t = stage.Seconds > 0f ? Mathf.Clamp01((stage.StartsAt - left) / stage.Seconds) : 1f;
                Sea.Center = Vector2.Lerp(_seaCenters[Sea.Stage - 1], _seaCenters[Sea.Stage], t);
                Sea.Radius = Mathf.Lerp(_seaRadii[Sea.Stage - 1], _seaRadii[Sea.Stage], t);
                rising = t < 1f;
            }

            // Where the water stops next: the circle it is rising to, or the next one shortly before it begins.
            int shown = rising ? Sea.Stage
                : Sea.Stage < stages.Length && left <= stages[Sea.Stage].StartsAt + _config.SeaWarnSeconds ? Sea.Stage + 1
                : -1;
            Sea.NextShown = shown > 0;
            Sea.NextCenter = shown > 0 ? _seaCenters[shown] : Sea.Center;
            Sea.NextRadius = shown > 0 ? _seaRadii[shown] : Sea.Radius;

            float damage = _config.SeaDamagePerSecond * deltaTime;
            if (_seaHurt.Length != Monsters.Length)
            {
                _seaHurt = new float[Monsters.Length];
                _seaHurtSeconds = new float[Monsters.Length];
            }

            foreach (MonsterState monster in Monsters)
            {
                int slot = monster.Slot;
                if (IsDown(monster) || Sea.IsDry(monster.Position))
                {
                    // Out of the water the count of what it took starts again.
                    _seaHurt[slot] = 0f;
                    _seaHurtSeconds[slot] = 0f;
                    continue;
                }

                float taken = Mathf.Min(monster.Health, damage);
                monster.Health -= taken;
                _seaHurt[slot] += taken;
                _seaHurtSeconds[slot] += deltaTime;

                // Told at each note's time, and at once when the sea knocks it out.
                bool due = IsDown(monster) || _seaHurtSeconds[slot] + SeaHurtNoteSlack >= _config.SeaHurtNoteSeconds;
                if (!due)
                {
                    continue;
                }

                if (_seaHurt[slot] > 0f)
                {
                    _events.Add(new SimEvent
                    {
                        Kind = SimEventKind.SeaHurt,
                        Monster = (sbyte)slot,
                        Other = -1,
                        A = monster.Position,
                        Value = _seaHurt[slot],
                        Value2 = monster.Health
                    });
                }

                _seaHurt[slot] = 0f;
                _seaHurtSeconds[slot] = 0f;
            }
        }

        /// <summary>Steps of the rules add up to a note's seconds only nearly: this much short of them is there.</summary>
        const float SeaHurtNoteSlack = 0.0001f;

        /// <summary>A circle of this round's sea, 0 the arena-wide one before any stage, then one per stage (tests).</summary>
        public Vector2 SeaCircleCenter(int stage) => _seaCenters[Mathf.Clamp(stage, 0, _seaCenters.Length - 1)];

        /// <summary>The radius of the circle <see cref="SeaCircleCenter"/> names.</summary>
        public float SeaCircleRadius(int stage) => _seaRadii[Mathf.Clamp(stage, 0, _seaRadii.Length - 1)];
    }
}
