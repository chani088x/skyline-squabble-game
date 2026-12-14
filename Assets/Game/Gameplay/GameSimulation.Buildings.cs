using System.Collections.Generic;
using UnityEngine;

namespace SkylineSquabble.Gameplay
{
    /// <summary>The rules of buildings breaking and growing back.</summary>
    public sealed partial class GameSimulation
    {
        void BreakBuilding(BuildingState building)
        {
            StartRegrow(building);
            foreach (MonsterState monster in Monsters)
            {
                if (monster.GrabTarget == building.Index)
                {
                    monster.GrabTarget = MonsterState.NoBuilding;
                    monster.Action = MonsterAction.Free;
                    _events.Add(new SimEvent { Kind = SimEventKind.GrabCancelled, Monster = (sbyte)monster.Slot, Building = (short)building.Index });
                }
            }

            _events.Add(new SimEvent
            {
                Kind = SimEventKind.BuildingBroken,
                Building = (short)building.Index,
                Size = (byte)building.Size,
                A = building.Position
            });
        }

        void StartRegrow(BuildingState building)
        {
            building.Phase = BuildingPhase.Regrowing;
            building.RegrowTimer = building.Size == BuildingSize.Huge ? _config.HugeRegrowSeconds : _config.RegrowSeconds;
        }

        void StepBuildings(float deltaTime)
        {
            foreach (BuildingState building in Buildings)
            {
                if (building.Phase != BuildingPhase.Regrowing)
                {
                    continue;
                }

                building.RegrowTimer -= deltaTime;
                if (building.RegrowTimer <= 0f && !IsFootprintOccupied(building))
                {
                    building.Phase = BuildingPhase.Standing;
                    _events.Add(new SimEvent
                    {
                        Kind = SimEventKind.BuildingRegrown,
                        Building = (short)building.Index,
                        Size = (byte)building.Size,
                        A = building.Position
                    });
                }
            }
        }

        bool IsFootprintOccupied(BuildingState building)
        {
            float halfSize = _config.SpecOf(building.Size).FootprintHalfSize;
            foreach (MonsterState monster in Monsters)
            {
                if (CollisionMath.DistanceToSquare(monster.Position, building.Position, halfSize) < _config.MonsterRadius)
                {
                    return true;
                }
            }

            return false;
        }
    }
}
