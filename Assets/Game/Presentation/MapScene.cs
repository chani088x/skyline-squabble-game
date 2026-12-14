using UnityEngine;

namespace SkylineSquabble.Presentation
{
    /// <summary>
    /// The root of a map's scene (story 118): the scene is loaded for a round and let go after it, and this says
    /// where its world is, since nothing outside the scene can point into it.
    /// </summary>
    public sealed class MapScene : MonoBehaviour
    {
        /// <summary>The map's city: its buildings, streets, traffic and sea.</summary>
        public CityRuntime City;
    }
}
