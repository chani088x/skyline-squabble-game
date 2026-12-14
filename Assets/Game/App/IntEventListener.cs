using System;
using UnityEngine;
using UnityEngine.Events;

namespace SkylineSquabble.App
{
    /// <summary>Calls a response chosen in the scene whenever a channel is raised.</summary>
    public sealed class IntEventListener : MonoBehaviour
    {
        public IntEventChannel Channel;
        public UnityEvent<int> Response = new UnityEvent<int>();

        /// <summary>How many raises this listener has passed on.</summary>
        public int Heard { get; private set; }

        void OnEnable()
        {
            if (Channel != null)
            {
                Channel.Raised += OnRaised;
            }
        }

        void OnDisable()
        {
            if (Channel != null)
            {
                Channel.Raised -= OnRaised;
            }
        }

        void OnRaised(int value)
        {
            Heard++;
            Response.Invoke(value);
        }
    }
}
