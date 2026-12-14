using System;
using UnityEngine;
using UnityEngine.Events;

namespace SkylineSquabble.App
{
    /// <summary>An event with no value.</summary>
    [CreateAssetMenu(fileName = "VoidEvent", menuName = "Skyline Squabble/Events/Void Event")]
    public sealed class VoidEventChannel : ScriptableObject
    {
        public int RaiseCount { get; private set; }

        public event Action Raised;

        public void Raise()
        {
            RaiseCount++;
            Raised?.Invoke();
        }

        void OnEnable()
        {
            RaiseCount = 0;
            Raised = null;
        }
    }
}
