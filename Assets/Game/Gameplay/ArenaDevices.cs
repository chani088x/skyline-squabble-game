using System;
using UnityEngine;

namespace SkylineSquabble.Gameplay
{
    /// <summary>Things in the world that react to monsters (training ground, story-024).</summary>
    public enum DeviceKind : byte
    {
        /// <summary>A pressure plate: on while a monster stands on it, or for good once pressed when it latches.</summary>
        Switch = 0,

        /// <summary>A gate: solid until its switch is on, or until a monster with a key touches it.</summary>
        Door = 1,

        /// <summary>A platform that travels between two points and carries whoever stands on it.</summary>
        Platform = 2,

        /// <summary>Water: a monster can only be over it on a platform or in the air.</summary>
        Moat = 3,

        /// <summary>A place a monster returns to after a restart.</summary>
        Checkpoint = 4,

        /// <summary>An item lying on the ground.</summary>
        Pickup = 5
    }

    /// <summary>What a monster can carry.</summary>
    public enum ItemKind : byte
    {
        Key = 0,
        Snack = 1,
        Trophy = 2
    }

    /// <summary>One device as written in the course data.</summary>
    [Serializable]
    public struct DeviceSpec
    {
        public DeviceKind Kind;
        public string Name;
        public Vector2 Position;

        /// <summary>Half extents of a door, platform or moat; x is the radius of a switch, checkpoint or pickup.</summary>
        public Vector2 HalfSize;

        /// <summary>Door: the index of the switch that opens it, or -1.</summary>
        public int Link;

        /// <summary>Switch: stays on after the first press.</summary>
        public bool Latch;

        /// <summary>Door: opens only for a monster carrying a key, and then stays open.</summary>
        public bool Locked;

        /// <summary>Platform: the other end of its travel.</summary>
        public Vector2 PathEnd;

        /// <summary>Platform: metres per second. Door: how much it opens per second, from 0 to 1.</summary>
        public float Speed;

        /// <summary>Platform: how long it waits at each end.</summary>
        public float PauseSeconds;

        /// <summary>Pickup: what it gives.</summary>
        public ItemKind Item;

        public float Radius => HalfSize.x;
    }

    /// <summary>The changing part of a device.</summary>
    public sealed class DeviceState
    {
        public int Index;
        public DeviceSpec Spec;

        /// <summary>Switch: on. Door: unlocked. Checkpoint: reached. Pickup: taken.</summary>
        public bool Active;

        /// <summary>Door: 0 shut, 1 fully open.</summary>
        public float Open;

        /// <summary>Platform: where it is now.</summary>
        public Vector2 Position;

        /// <summary>Platform: progress along its path, 0 to 1.</summary>
        public float Travel;
        public int Direction = 1;
        public float Pause;
    }

    /// <summary>Saved progress through a course: enough to put a monster back where it had got to.</summary>
    [Serializable]
    public sealed class CourseProgress
    {
        public int Checkpoint = -1;
        public int[] Items = new int[GameConfig.ItemKindCount];
        public bool[] DeviceActive = Array.Empty<bool>();
        public float Health;
    }
}
