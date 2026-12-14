using System;
using UnityEngine;
using UnityEngine.Events;

namespace SkylineSquabble.App
{
    /// <summary>An event carrying a line of text for the player.</summary>
    [CreateAssetMenu(fileName = "TextEvent", menuName = "Skyline Squabble/Events/Text Event")]
    public sealed class TextEventChannel : EventChannel<string>
    {
    }
}
