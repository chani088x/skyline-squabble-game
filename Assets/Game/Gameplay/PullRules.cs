using System;
using UnityEngine;

namespace SkylineSquabble.Gameplay
{
    /// <summary>
    /// What the action key pulls up from where a monster stands, and how long the pull takes. The rules start every
    /// pull with these, the HUD marks what would come up with them, and a client foresees its own pull with the same
    /// ones (story 117), so the three cannot disagree.
    /// </summary>
    public static class PullRules
    {
        /// <summary>
        /// The building or the defence tank the action key would pull up (story 074: whichever the aim is nearer; one
        /// of them at most). Both are -1 with nothing to take.
        /// </summary>
        /// <param name="slack">How far off a footprint or a tank's body the aim point may be (story 096).</param>
        /// <param name="canGrab">True for a building this monster may pull up now: standing, not too heavy, nobody else's.</param>
        public static void Choose(Vector2 monster, Vector2 aim, float slack, BuildingPlacement[] layout, GameConfig config, Func<int, bool> canGrab,
            int tankCount, Func<int, TankState> tankAt, Func<int, bool> tankTaken, out int building, out int tank)
        {
            float reach = config.MonsterRadius + config.GrabReach;
            building = GrabTargeting.Find(monster, aim, reach, slack, layout, config, canGrab);
            tank = TankTargeting.Find(monster, aim, reach, slack, config.TankHalfLength, tankCount, tankAt, tankTaken, out float tankScore);
            if (tank >= 0 && building >= 0 && tankScore >= GrabTargeting.Score(monster, aim, in layout[building], config))
            {
                tank = MonsterState.NoTank;
            }

            if (tank >= 0)
            {
                building = MonsterState.NoBuilding;
            }
        }

        /// <summary>How far off its target the aim point may be: wider with the on-screen stick (story 096).</summary>
        public static float AimSlack(GameConfig config, bool leeway)
        {
            return leeway ? config.GrabAimLeeway : config.GrabAimSlack;
        }

        /// <summary>How much faster a monster pulls something up: faster while it rages (story 086).</summary>
        public static float RageSpeed(GameConfig config, bool raging)
        {
            return raging ? Mathf.Max(0.01f, config.RageGrabSpeedFactor) : 1f;
        }

        /// <summary>How long a building of this size takes to come up, in seconds.</summary>
        public static float BuildingSeconds(GameConfig config, BuildingSize size, bool raging)
        {
            return config.SpecOf(size).GrabSeconds / RageSpeed(config, raging);
        }

        /// <summary>How long a defence tank takes to come up, in seconds (story 074).</summary>
        public static float TankSeconds(GameConfig config, bool raging)
        {
            return config.TankGrabSeconds / RageSpeed(config, raging);
        }
    }
}
