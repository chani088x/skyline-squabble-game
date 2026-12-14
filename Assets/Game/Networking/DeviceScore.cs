using System;
using SkylineSquabble.Gameplay;
using UnityEngine;

namespace SkylineSquabble.Gameplay
{
    /// <summary>The weights that turn a machine's facts into its hosting score (story 088). Kept in the game's settings.</summary>
    [Serializable]
    public struct DeviceScoreWeights
    {
        [Tooltip("Points per core, up to the cap.")]
        public float PerCore;
        public int CoreCap;

        [Tooltip("Points per gigahertz of one core, up to the cap.")]
        public float PerGigahertz;
        public float GigahertzCap;

        [Tooltip("Points per gigabyte of memory, up to the cap.")]
        public float PerMemoryGigabyte;
        public float MemoryCap;

        [Tooltip("Points per gigabyte of graphics memory, up to the cap.")]
        public float PerGraphicsGigabyte;
        public float GraphicsCap;

        [Tooltip("Points for a desktop computer, which keeps its frame rate and its connection.")]
        public float DesktopBonus;

        [Tooltip("Points taken from a machine running on its battery, which may slow down or sleep.")]
        public float BatteryPenalty;

        /// <summary>The first weights: a gaming PC about 155, a laptop on its battery about 70, a phone 15 to 40.</summary>
        public static DeviceScoreWeights Default => new DeviceScoreWeights
        {
            PerCore = 2f,
            CoreCap = 16,
            PerGigahertz = 6f,
            GigahertzCap = 5f,
            PerMemoryGigabyte = 1f,
            MemoryCap = 32f,
            PerGraphicsGigabyte = 2f,
            GraphicsCap = 12f,
            DesktopBonus = 40f,
            BatteryPenalty = 25f
        };
    }
}

namespace SkylineSquabble.Networking
{
    /// <summary>
    /// What a machine is, as far as hosting a match goes (story 088): its cores and their speed, its memory and its
    /// graphics memory, whether it is a desktop, and whether it runs on its battery.
    /// </summary>
    public struct DeviceFacts
    {
        public int Cores;
        public float Gigahertz;
        public float MemoryGigabytes;
        public float GraphicsGigabytes;
        public bool Desktop;
        public bool OnBattery;

        /// <summary>This machine's facts, from what Unity reports.</summary>
        public static DeviceFacts OfThisMachine()
        {
            return new DeviceFacts
            {
                Cores = SystemInfo.processorCount,
                Gigahertz = SystemInfo.processorFrequency / 1000f,
                MemoryGigabytes = SystemInfo.systemMemorySize / 1024f,
                GraphicsGigabytes = SystemInfo.graphicsMemorySize / 1024f,
                Desktop = SystemInfo.deviceType == DeviceType.Desktop,
                OnBattery = SystemInfo.batteryStatus == BatteryStatus.Discharging
            };
        }
    }

    /// <summary>
    /// How well a machine would host a match (story 088): the higher, the better. The players of a random match
    /// each publish theirs, and the highest hosts.
    /// </summary>
    public static class DeviceScore
    {
        /// <summary>
        /// score = PerCore·min(cores, CoreCap) + PerGigahertz·min(GHz, GigahertzCap) + PerMemoryGigabyte·min(GB, MemoryCap)
        /// + PerGraphicsGigabyte·min(GB, GraphicsCap) + DesktopBonus (desktop) − BatteryPenalty (on battery),
        /// rounded to a whole number so every machine reads the same value back.
        /// </summary>
        public static int Of(in DeviceFacts facts, in DeviceScoreWeights weights)
        {
            float score = (weights.PerCore * Mathf.Clamp(facts.Cores, 0, weights.CoreCap))
                + (weights.PerGigahertz * Mathf.Clamp(facts.Gigahertz, 0f, weights.GigahertzCap))
                + (weights.PerMemoryGigabyte * Mathf.Clamp(facts.MemoryGigabytes, 0f, weights.MemoryCap))
                + (weights.PerGraphicsGigabyte * Mathf.Clamp(facts.GraphicsGigabytes, 0f, weights.GraphicsCap))
                + (facts.Desktop ? weights.DesktopBonus : 0f)
                - (facts.OnBattery ? weights.BatteryPenalty : 0f);
            return Mathf.Max(0, Mathf.RoundToInt(score));
        }
    }
}
