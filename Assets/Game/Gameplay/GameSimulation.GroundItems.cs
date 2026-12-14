using System.Collections.Generic;
using UnityEngine;

namespace SkylineSquabble.Gameplay
{
    /// <summary>The rules of things on the ground (stories 075, 076, 087): where they rise, picking them up, eating a snack.</summary>
    public sealed partial class GameSimulation
    {
        /// <summary>
        /// Things rise from the ground during a fight (story 075): the first after a wait, then one every
        /// interval while there are fewer than the most; walking over one picks it up.
        /// </summary>
        void StepGroundItems(float deltaTime)
        {
            // Off, nothing rises; what is put down (the tutorial's things, story 079) can still be picked up.
            _itemTimer -= deltaTime;
            if (_config.GroundItems && _itemTimer <= 0f && _groundItems.Count < _config.GroundItemMax)
            {
                if (TryFindItemSpot(out Vector2 spot))
                {
                    SpawnGroundItem(ChooseItemKind(), spot);
                    _itemTimer = _config.GroundItemIntervalSeconds;
                }
            }

            for (int i = _groundItems.Count - 1; i >= 0; i--)
            {
                GroundItem item = _groundItems[i];
                foreach (MonsterState monster in Monsters)
                {
                    if (IsDown(monster) || monster.Height > _config.GroundItemPickupMaxHeight
                        || (monster.Position - item.Position).magnitude > _config.MonsterRadius + _config.GroundItemRadius
                        || !CanTake(monster, item.Kind))
                    {
                        continue;
                    }

                    Take(monster, item.Kind);
                    _groundItems.RemoveAt(i);
                    _events.Add(new SimEvent
                    {
                        Kind = SimEventKind.ItemPicked,
                        Monster = (sbyte)monster.Slot,
                        Other = -1,
                        ThrowId = item.Id,
                        Size = (byte)item.Kind,
                        A = item.Position
                    });
                    break;
                }
            }
        }

        /// <summary>A snack goes in an empty pouch; a weapon in an empty hand (story 076); a ticket to one without.</summary>
        public static bool CanTake(MonsterState monster, GroundItemKind kind)
        {
            return GroundItem.IsSnack(kind) ? monster.Pouch == MonsterState.NoItem
                : GroundItem.IsTicket(kind) ? !monster.HasWheelTicket
                : GroundItem.IsWeapon(kind) && monster.HandIsFree;
        }

        void Take(MonsterState monster, GroundItemKind kind)
        {
            if (GroundItem.IsTicket(kind))
            {
                monster.HasWheelTicket = true;
                return;
            }

            if (GroundItem.IsSnack(kind))
            {
                monster.Pouch = (int)kind;
                return;
            }

            monster.Weapon = (int)kind;
            monster.WeaponUses = kind == GroundItemKind.Hammer ? _config.HammerUses : _config.WaterShots;
            monster.HandSeconds = 0f;
            monster.SlapCooldown = 0f;
            monster.ShotCooldown = 0f;
        }

        /// <summary>Puts a thing on the ground (the rules' own spawning, and tests).</summary>
        public GroundItem SpawnGroundItem(GroundItemKind kind, Vector2 at)
        {
            var item = new GroundItem { Id = _nextItemId++, Kind = kind, Position = at };
            _groundItems.Add(item);
            _events.Add(new SimEvent
            {
                Kind = SimEventKind.ItemSpawned,
                Other = -1,
                ThrowId = item.Id,
                Size = (byte)kind,
                A = at
            });
            return item;
        }

        GroundItemKind ChooseItemKind()
        {
            float ticket = TicketCanRise() ? _config.WheelTicketWeight : 0f;
            return GroundItem.Choose(_config.SnackWeights, _config.WeaponWeights, ticket, _spawnRandom.NextDouble());
        }

        /// <summary>
        /// A Ferris wheel ticket rises only while it has a use (story 087): the wheel on its stand; and only one
        /// is in play at a time, on the ground or carried.
        /// </summary>
        bool TicketCanRise()
        {
            if (Wheel.Phase != WheelPhase.OnStand)
            {
                return false;
            }

            foreach (GroundItem item in _groundItems)
            {
                if (GroundItem.IsTicket(item.Kind))
                {
                    return false;
                }
            }

            foreach (MonsterState monster in Monsters)
            {
                if (monster.HasWheelTicket)
                {
                    return false;
                }
            }

            return true;
        }

        /// <summary>
        /// A spot on a road or open ground (the user, 2026-12-01: not where buildings stood): in the city a
        /// point along a road; on the compact arena a point clear of the buildings. Never inside a structure,
        /// and the spacing from every other thing and every monster.
        /// </summary>
        bool TryFindItemSpot(out Vector2 spot)
        {
            const int Tries = 12;
            CityLayout city = _config.City;
            float half = _config.ArenaHalfSize - _config.GroundItemRadius - 1f;
            for (int attempt = 0; attempt < Tries; attempt++)
            {
                if (city != null && _spawnRandom.NextDouble() < _config.GroundItemOpenGroundShare)
                {
                    // Open ground: the inside of a plaza or park block (its fountain and wheel are kept clear below).
                    int i = _spawnRandom.Next(CityLayout.BlocksPerSide);
                    int j = _spawnRandom.Next(CityLayout.BlocksPerSide);
                    DistrictKind district = city.DistrictAt(i, j);
                    if (district != DistrictKind.Plaza && district != DistrictKind.Park)
                    {
                        continue;
                    }

                    float inside = CityLayout.BlockHalfSize - _config.GroundItemRadius - 1f;
                    spot = CityLayout.BlockCenter(i, j) + new Vector2(((float)_spawnRandom.NextDouble() * 2f - 1f) * inside, ((float)_spawnRandom.NextDouble() * 2f - 1f) * inside);
                }
                else if (city != null)
                {
                    float line = -CityLayout.RingRoad + (_spawnRandom.Next(Mathf.RoundToInt(CityLayout.RingRoad * 2f / CityLayout.Pitch) + 1) * CityLayout.Pitch);
                    float along = ((float)_spawnRandom.NextDouble() * 2f - 1f) * CityLayout.RingRoad;
                    spot = _spawnRandom.Next(2) == 0 ? new Vector2(line, along) : new Vector2(along, line);
                }
                else
                {
                    spot = new Vector2(((float)_spawnRandom.NextDouble() * 2f - 1f) * half, ((float)_spawnRandom.NextDouble() * 2f - 1f) * half);
                }

                if (IsClearForItem(spot))
                {
                    return true;
                }
            }

            spot = Vector2.zero;
            return false;
        }

        bool IsClearForItem(Vector2 spot)
        {
            // Nothing rises where the water is or is about to be (story 084).
            if (!Sea.IsSafe(spot))
            {
                return false;
            }

            float margin = _config.GroundItemRadius;
            for (int i = 0; i < _layout.Length; i++)
            {
                if (CollisionMath.DistanceToSquare(spot, _layout[i].Position, _config.SpecOf(_layout[i].Size).FootprintHalfSize) <= margin)
                {
                    return false;
                }
            }

            foreach (StaticBlocker blocker in _blockers)
            {
                Vector2 offset = spot - blocker.Center;
                if (Mathf.Abs(offset.x) <= blocker.HalfSize.x + margin && Mathf.Abs(offset.y) <= blocker.HalfSize.y + margin)
                {
                    return false;
                }
            }

            foreach (GroundItem other in _groundItems)
            {
                if ((other.Position - spot).magnitude < _config.GroundItemSpacing)
                {
                    return false;
                }
            }

            foreach (MonsterState monster in Monsters)
            {
                if ((monster.Position - spot).magnitude < _config.GroundItemSpacing)
                {
                    return false;
                }
            }

            return true;
        }

        /// <summary>Starts eating the snack from the pouch: on the ground, free, and not at full health.</summary>
        void StartEating(MonsterState monster)
        {
            if (monster.Pouch == MonsterState.NoItem || monster.Action != MonsterAction.Free || monster.IsAirborne
                || monster.Health >= _config.MaxHealth || monster.Health <= 0f)
            {
                return;
            }

            monster.Action = MonsterAction.Eating;
            monster.GrabDuration = _config.SnackEatSeconds;
            monster.ActionTimer = _config.SnackEatSeconds;
        }

        void FinishEating(MonsterState monster)
        {
            monster.Action = MonsterAction.Free;
            int kind = monster.Pouch;
            monster.Pouch = MonsterState.NoItem;
            float before = monster.Health;
            float heal = kind >= 0 && kind < _config.SnackHeals.Length ? _config.SnackHeals[kind] : 0f;
            monster.Health = Mathf.Min(_config.MaxHealth, monster.Health + heal);
            _events.Add(new SimEvent
            {
                Kind = SimEventKind.SnackEaten,
                Monster = (sbyte)monster.Slot,
                Other = -1,
                Size = (byte)Mathf.Max(0, kind),
                A = monster.Position,
                Value = monster.Health - before,
                Value2 = monster.Health
            });
        }
    }
}
