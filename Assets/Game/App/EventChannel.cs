using System;
using UnityEngine;
using UnityEngine.Events;

namespace SkylineSquabble.App
{
    /// <summary>
    /// An event that lives in an asset. Whoever raises it and whoever listens both hold the asset and
    /// need not know about each other: the training director raises "checkpoint reached", and the HUD,
    /// the sounds and the save file each react on their own.
    /// </summary>
    public abstract class EventChannel<T> : ScriptableObject
    {
        /// <summary>How many times the channel has been raised since the application started.</summary>
        public int RaiseCount { get; private set; }

        /// <summary>The value of the most recent raise.</summary>
        public T LastValue { get; private set; }

        public event Action<T> Raised;

        public void Raise(T value)
        {
            RaiseCount++;
            LastValue = value;
            Raised?.Invoke(value);
        }

        void OnEnable()
        {
            // Assets outlive scenes: start every run with a clean count and no stale listeners.
            RaiseCount = 0;
            LastValue = default;
            Raised = null;
        }
    }
}
