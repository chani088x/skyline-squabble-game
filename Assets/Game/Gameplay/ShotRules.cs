using System;
using UnityEngine;

namespace SkylineSquabble.Gameplay
{
    /// <summary>
    /// The path a thrown building and a shot from a weapon in hand take. The rules plan every one with these, and a
    /// client shows its own throw and its own water shot at the press with the same ones (story 117), so what it
    /// shows is what the host will send.
    /// </summary>
    public static class ShotRules
    {
        /// <summary>
        /// A thrown building's flight: toward the aim within its range, under the one gravity (story 100), and cut
        /// short at the first standing building in its way (story 101).
        /// </summary>
        public static FlightPath PlanThrow(GameConfig config, BuildingPlacement[] layout, Func<int, bool> isStanding, Vector2 position, float height, BuildingSize size, Vector2 aim)
        {
            BuildingSpec spec = config.SpecOf(size);
            Vector2 target = ThrowArc.ClampAim(config, position, aim, spec.MaxRange);
            float seconds = spec.FlightSeconds((target - position).magnitude);
            FlightPath open = FlightPath.Open(position, target, config.CarryHeight + height, 0f, ThrowArc.HeightFor(config.ThrowGravity, seconds), seconds);
            return FlightBlocking.Stop(in open, config.ThrowBlockPadding, layout, config, isStanding);
        }

        /// <summary>
        /// The water gun's shot (story 112): straight from the muzzle through the point the crosshair is on, high or
        /// low, as far as its range, the arena's edge or the ground; cut short at the first standing building in its
        /// way (story 101).
        /// </summary>
        public static FlightPath PlanWater(GameConfig config, BuildingPlacement[] layout, Func<int, bool> isStanding, Vector2 position, float height, Vector2 facing, Vector2 aim, float aimHeight)
        {
            ShotSpec spec = config.WaterShot;
            var from = new Vector3(position.x, height + spec.MuzzleHeight, position.y);
            Vector3 toward = new Vector3(aim.x, aimHeight, aim.y) - from;
            if (toward.sqrMagnitude < 0.0001f)
            {
                toward = new Vector3(facing.x, 0f, facing.y);
            }

            Vector3 way = toward.normalized;
            float length = Mathf.Min(spec.Range, ArenaExit(config, from, way));
            if (way.y < -0.0001f)
            {
                length = Mathf.Min(length, from.y / -way.y);
            }

            Vector3 end = from + (way * length);
            FlightPath open = FlightPath.Open(new Vector2(from.x, from.z), new Vector2(end.x, end.z), from.y, end.y, 0f, spec.FlightSeconds(length));
            return FlightBlocking.Stop(in open, config.ShotBlockPadding, layout, config, isStanding);
        }

        /// <summary>How far along <paramref name="way"/> from <paramref name="from"/> the arena's edge is.</summary>
        public static float ArenaExit(GameConfig config, Vector3 from, Vector3 way)
        {
            float limit = config.ArenaHalfSize;
            float exit = float.MaxValue;
            exit = Mathf.Min(exit, Exit(from.x, way.x, limit));
            exit = Mathf.Min(exit, Exit(from.z, way.z, limit));
            return Mathf.Max(0f, exit);
        }

        static float Exit(float from, float step, float limit)
        {
            return step > 0.0001f ? (limit - from) / step : step < -0.0001f ? (-limit - from) / step : float.MaxValue;
        }
    }
}
