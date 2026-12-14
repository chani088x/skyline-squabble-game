using System;
using UnityEngine;

namespace SkylineSquabble.Gameplay
{
    /// <summary>
    /// A course laid over the city: its devices, the extra buildings and fences it needs, where the
    /// monsters start and which roads are closed to traffic. Kept as an asset so a course is data.
    /// </summary>
    [CreateAssetMenu(fileName = "CourseLayout", menuName = "Skyline Squabble/Course Layout")]
    public sealed class CourseLayout : ScriptableObject
    {
        public DeviceSpec[] Devices = Array.Empty<DeviceSpec>();
        public BuildingPlacement[] ExtraBuildings = Array.Empty<BuildingPlacement>();
        public StaticBlocker[] Fences = Array.Empty<StaticBlocker>();

        /// <summary>Where slot 0 and slot 1 start; empty to use the usual random starts.</summary>
        public Vector2[] Spawns = Array.Empty<Vector2>();

        /// <summary>Road lines that run north-south (x) and east-west (z) through the course, kept free of traffic.</summary>
        public float[] ClosedRoadsX = Array.Empty<float>();
        public float[] ClosedRoadsZ = Array.Empty<float>();

        /// <summary>City blocks, by their grid position, that the course takes over: they get no trees or ponds.</summary>
        public Vector2Int[] ClearBlocks = Array.Empty<Vector2Int>();

        /// <summary>True when the course takes over a city block.</summary>
        public bool Clears(int i, int j)
        {
            foreach (Vector2Int block in ClearBlocks)
            {
                if (block.x == i && block.y == j)
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>The first device with the given name, or -1.</summary>
        public int IndexOf(string deviceName)
        {
            for (int i = 0; i < Devices.Length; i++)
            {
                if (Devices[i].Name == deviceName)
                {
                    return i;
                }
            }

            return -1;
        }
    }
}
