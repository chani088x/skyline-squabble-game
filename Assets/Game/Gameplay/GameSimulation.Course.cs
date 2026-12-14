using System.Collections.Generic;
using UnityEngine;

namespace SkylineSquabble.Gameplay
{
    /// <summary>The rules of the training course (story 024): platforms, doors, moats, its items and checkpoints.</summary>
    public sealed partial class GameSimulation
    {
        /// <summary>True when a ground point is on a platform's deck.</summary>
        public bool IsOnPlatform(Vector2 point)
        {
            foreach (DeviceState device in Devices)
            {
                if (device.Spec.Kind == DeviceKind.Platform
                    && Mathf.Abs(point.x - device.Position.x) <= device.Spec.HalfSize.x
                    && Mathf.Abs(point.y - device.Position.y) <= device.Spec.HalfSize.y)
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>Platforms travel end to end, waiting at each, and carry the monsters standing on them.</summary>
        void MovePlatforms(float deltaTime)
        {
            foreach (DeviceState device in Devices)
            {
                if (device.Spec.Kind != DeviceKind.Platform)
                {
                    continue;
                }

                if (device.Pause > 0f)
                {
                    device.Pause -= deltaTime;
                    continue;
                }

                float length = (device.Spec.PathEnd - device.Spec.Position).magnitude;
                if (length < 0.001f)
                {
                    continue;
                }

                device.Travel += device.Direction * device.Spec.Speed * deltaTime / length;
                if (device.Travel >= 1f || device.Travel <= 0f)
                {
                    device.Travel = Mathf.Clamp01(device.Travel);
                    device.Direction = -device.Direction;
                    device.Pause = device.Spec.PauseSeconds;
                }

                Vector2 next = Vector2.Lerp(device.Spec.Position, device.Spec.PathEnd, device.Travel);
                Vector2 delta = next - device.Position;
                foreach (MonsterState monster in Monsters)
                {
                    bool aboard = Mathf.Abs(monster.Position.x - device.Position.x) <= device.Spec.HalfSize.x
                        && Mathf.Abs(monster.Position.y - device.Position.y) <= device.Spec.HalfSize.y;
                    if (aboard && !monster.IsAirborne)
                    {
                        monster.Position += delta;
                    }
                }

                device.Position = next;
            }
        }

        /// <summary>Switches, doors, checkpoints and pickups react to where the monsters now stand.</summary>
        void StepDevices(float deltaTime)
        {
            foreach (DeviceState device in Devices)
            {
                switch (device.Spec.Kind)
                {
                    case DeviceKind.Switch:
                    {
                        int presser = MonsterStandingOn(device);
                        bool on = presser >= 0 || (device.Spec.Latch && device.Active);
                        if (on != device.Active)
                        {
                            device.Active = on;
                            AddDeviceEvent(SimEventKind.DeviceChanged, device, presser, on ? 1f : 0f);
                        }

                        break;
                    }

                    case DeviceKind.Door:
                        StepDoor(device, deltaTime);
                        break;

                    case DeviceKind.Checkpoint:
                    {
                        int visitor = MonsterStandingOn(device);
                        if (visitor >= 0 && device.Index > Monsters[visitor].Checkpoint)
                        {
                            Monsters[visitor].Checkpoint = device.Index;
                            device.Active = true;
                            AddDeviceEvent(SimEventKind.CheckpointReached, device, visitor, 1f);
                        }

                        break;
                    }

                    case DeviceKind.Pickup:
                    {
                        int taker = device.Active ? -1 : MonsterStandingOn(device);
                        if (taker >= 0)
                        {
                            device.Active = true;
                            Monsters[taker].Items[(int)device.Spec.Item]++;
                            _events.Add(new SimEvent
                            {
                                Kind = SimEventKind.PickupTaken,
                                Monster = (sbyte)taker,
                                Building = (short)device.Index,
                                Size = (byte)device.Spec.Item,
                                A = device.Spec.Position,
                                Value = Monsters[taker].Items[(int)device.Spec.Item]
                            });
                        }

                        break;
                    }
                }
            }
        }

        void StepDoor(DeviceState door, float deltaTime)
        {
            if (door.Spec.Locked && !door.Active)
            {
                foreach (MonsterState monster in Monsters)
                {
                    float gap = CollisionMath.DistanceToBox(monster.Position, door.Spec.Position, door.Spec.HalfSize);
                    if (monster.Items[(int)ItemKind.Key] > 0 && gap <= _config.MonsterRadius + _config.DoorKeyReach)
                    {
                        monster.Items[(int)ItemKind.Key]--;
                        door.Active = true;
                        AddDeviceEvent(SimEventKind.DeviceChanged, door, monster.Slot, 2f);
                        break;
                    }
                }
            }

            bool wanted = door.Spec.Locked
                ? door.Active
                : door.Spec.Link >= 0 && door.Spec.Link < Devices.Length && Devices[door.Spec.Link].Active;
            bool wasPassable = door.Open >= _config.DoorPassableAt;
            door.Open = Mathf.MoveTowards(door.Open, wanted ? 1f : 0f, door.Spec.Speed * deltaTime);
            bool passable = door.Open >= _config.DoorPassableAt;
            if (passable != wasPassable)
            {
                AddDeviceEvent(SimEventKind.DeviceChanged, door, -1, passable ? 1f : 0f);
            }
        }

        /// <summary>The slot of a monster on the ground within a round device, or -1.</summary>
        int MonsterStandingOn(DeviceState device)
        {
            foreach (MonsterState monster in Monsters)
            {
                if (monster.Height <= _config.DeviceTriggerMaxHeight
                    && (monster.Position - device.Spec.Position).magnitude <= device.Spec.Radius)
                {
                    return monster.Slot;
                }
            }

            return -1;
        }

        void AddDeviceEvent(SimEventKind kind, DeviceState device, int slot, float value)
        {
            _events.Add(new SimEvent
            {
                Kind = kind,
                Monster = (sbyte)slot,
                Building = (short)device.Index,
                A = device.Spec.Position,
                Value = value
            });
        }

        void TryUseItem(MonsterState monster, int item)
        {
            // A match's snack is in the pouch and takes a moment to eat (story 075); the training ground's
            // pile of snacks is eaten at once, as before.
            if (item == (int)ItemKind.Snack && monster.Items[item] <= 0)
            {
                StartEating(monster);
                return;
            }

            if (item != (int)ItemKind.Snack || monster.Items[item] <= 0 || monster.Health >= _config.MaxHealth || monster.Health <= 0f)
            {
                return;
            }

            float before = monster.Health;
            monster.Items[item]--;
            monster.Health = Mathf.Min(_config.MaxHealth, monster.Health + _config.SnackHeal);
            _events.Add(new SimEvent
            {
                Kind = SimEventKind.ItemUsed,
                Monster = (sbyte)monster.Slot,
                Size = (byte)item,
                A = monster.Position,
                Value = monster.Health - before,
                Value2 = monster.Health
            });
        }

        /// <summary>
        /// Puts a monster back at its last checkpoint, or its start when it has none: on its feet, hands
        /// empty, not moving.
        /// </summary>
        public void ReturnToCheckpoint(int slot)
        {
            MonsterState monster = Monsters[slot];
            if (monster.GrabTarget != MonsterState.NoBuilding)
            {
                CancelGrab(monster);
            }

            if (monster.IsHolding)
            {
                StartRegrow(Buildings[monster.HeldBuilding]);
                monster.HeldBuilding = MonsterState.NoBuilding;
            }

            monster.Position = monster.Checkpoint >= 0 ? Devices[monster.Checkpoint].Spec.Position : SpawnOfCourse(slot);
            monster.Velocity = Vector2.zero;
            monster.Knockback = Vector2.zero;
            monster.Height = 0f;
            monster.VerticalSpeed = 0f;
            monster.DashTimer = 0f;
            monster.Action = MonsterAction.Free;
            monster.ActionTimer = 0f;
        }

        Vector2 SpawnOfCourse(int slot)
        {
            return _config.Course != null && _config.Course.Spawns.Length > slot ? _config.Course.Spawns[slot] : _config.SpawnOf(slot);
        }

        /// <summary>What a monster has achieved on the course, for saving.</summary>
        public CourseProgress ExportProgress(int slot)
        {
            MonsterState monster = Monsters[slot];
            var progress = new CourseProgress
            {
                Checkpoint = monster.Checkpoint,
                Health = monster.Health,
                DeviceActive = new bool[Devices.Length]
            };
            monster.Items.CopyTo(progress.Items, 0);
            for (int i = 0; i < Devices.Length; i++)
            {
                progress.DeviceActive[i] = Devices[i].Active;
            }

            return progress;
        }

        /// <summary>
        /// Restores saved progress: devices already used stay used, the monster gets its items back and
        /// stands at its checkpoint. Values that do not fit this course are ignored, so a damaged or
        /// edited save cannot put the world in an impossible state.
        /// </summary>
        public void ImportProgress(int slot, CourseProgress progress)
        {
            if (progress == null)
            {
                return;
            }

            MonsterState monster = Monsters[slot];
            for (int i = 0; i < Devices.Length && progress.DeviceActive != null && i < progress.DeviceActive.Length; i++)
            {
                DeviceState device = Devices[i];
                device.Active = progress.DeviceActive[i] && device.Spec.Kind != DeviceKind.Platform && device.Spec.Kind != DeviceKind.Moat
                    && (device.Spec.Kind != DeviceKind.Switch || device.Spec.Latch);
            }

            foreach (DeviceState device in Devices)
            {
                if (device.Spec.Kind == DeviceKind.Door)
                {
                    bool open = device.Spec.Locked ? device.Active : device.Spec.Link >= 0 && device.Spec.Link < Devices.Length && Devices[device.Spec.Link].Active;
                    device.Open = open ? 1f : 0f;
                }
            }

            for (int item = 0; item < monster.Items.Length; item++)
            {
                int saved = progress.Items != null && item < progress.Items.Length ? progress.Items[item] : 0;
                monster.Items[item] = Mathf.Clamp(saved, 0, MaxCarried(item));
            }

            bool validCheckpoint = progress.Checkpoint >= 0 && progress.Checkpoint < Devices.Length
                && Devices[progress.Checkpoint].Spec.Kind == DeviceKind.Checkpoint && Devices[progress.Checkpoint].Active;
            monster.Checkpoint = validCheckpoint ? progress.Checkpoint : -1;
            if (progress.Health > 0f)
            {
                monster.Health = Mathf.Min(progress.Health, _config.MaxHealth);
            }

            ReturnToCheckpoint(slot);
        }

        /// <summary>No more of an item can be carried than the course has pickups of it.</summary>
        int MaxCarried(int item)
        {
            int count = 0;
            foreach (DeviceState device in Devices)
            {
                if (device.Spec.Kind == DeviceKind.Pickup && (int)device.Spec.Item == item && device.Active)
                {
                    count++;
                }
            }

            return count;
        }
    }
}
