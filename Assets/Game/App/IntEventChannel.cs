using System;
using UnityEngine;
using UnityEngine.Events;

namespace SkylineSquabble.App
{
    /// <summary>An event carrying a whole number: a device index, an item kind, a quest stage.</summary>
    [CreateAssetMenu(fileName = "IntEvent", menuName = "Skyline Squabble/Events/Int Event")]
    public sealed class IntEventChannel : EventChannel<int>
    {
    }
}
