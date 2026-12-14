using UnityEngine;

namespace SkylineSquabble.Presentation
{
    /// <summary>
    /// Marks a tree in the city's dressing (story 061): the game knows where trees stand from these
    /// (<see cref="CityRuntime.TreeSpots"/>), for the checks that keep the opening's monsters clear of them.
    /// </summary>
    public sealed class TreeMarker : MonoBehaviour
    {
        /// <summary>Where the tree stands on the ground plane.</summary>
        public Vector2 Spot => new Vector2(transform.position.x, transform.position.z);
    }
}
