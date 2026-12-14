using UnityEngine;

namespace SkylineSquabble.Gameplay
{
    /// <summary>How a map's ground is laid out: the generator that makes its roads, districts and buildings.</summary>
    public enum MapLayoutKind : byte
    {
        /// <summary>The 9 by 9 block city with a ring road and a sea round it (<see cref="CityLayout"/>).</summary>
        City = 0
    }

    /// <summary>
    /// One map (story 080, S11 of the 2026-12 plan): its name, how its ground is laid out and from
    /// what seed, how big it is, its gimmicks, and the scene its world is in. The rules and the screens
    /// read the active one through <see cref="GameConfig.ActiveMap"/>; the host's choice reaches the others in
    /// its room's announcement and in the connection request. New maps (S12 on) add a layout kind.
    /// </summary>
    [CreateAssetMenu(menuName = "Skyline Squabble/Map Definition", fileName = "Map")]
    public sealed class MapDefinition : ScriptableObject
    {
        [Tooltip("A short id that never changes, for saves and logs.")]
        public string Id = "city";

        public string NameKo = "도시";
        public string NameEn = "City";

        public MapLayoutKind Layout = MapLayoutKind.City;

        [Tooltip("The seed its layout is made from: the same on every machine.")]
        public int Seed = 20261110;

        [Tooltip("Half the playable square, in metres; past it is the sea.")]
        public float ArenaHalfSize = 196f;

        [Header("Gimmicks")]
        [Tooltip("The park's Ferris wheel (story 078).")]
        public bool FerrisWheel = true;

        [Tooltip("The scene that holds this map's world (story 118): loaded for every round and let go after it. Only its name is kept here, so a map nobody is playing is not in memory.")]
        public string SceneName = "MapCity";
    }

    /// <summary>Which map a choice means (S11): a map's index, or one of them at random.</summary>
    public static class MapChoice
    {
        /// <summary>The choice for "any map".</summary>
        public const int Random = -1;

        /// <summary>The map to play: the chosen one (kept in range), or one picked by the roll for <see cref="Random"/>.</summary>
        /// <param name="roll">A number from 0 up to 1.</param>
        public static int Resolve(int choice, int mapCount, double roll)
        {
            if (mapCount <= 0)
            {
                return 0;
            }

            if (choice == Random)
            {
                return Mathf.Clamp((int)(roll * mapCount), 0, mapCount - 1);
            }

            return Mathf.Clamp(choice, 0, mapCount - 1);
        }

        /// <summary>The next choice when stepping through them: the maps in order, then "random", then round again.</summary>
        public static int Step(int choice, int mapCount, int direction)
        {
            int options = Mathf.Max(1, mapCount) + 1;
            int position = choice == Random ? options - 1 : Mathf.Clamp(choice, 0, options - 2);
            position = ((position + direction) % options + options) % options;
            return position == options - 1 ? Random : position;
        }

        /// <summary>True when playing a map means building another world than the one already built.</summary>
        public static bool NeedsReload(int builtMap, int wantedMap)
        {
            return builtMap != wantedMap;
        }
    }
}
