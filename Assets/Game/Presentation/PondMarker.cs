using UnityEngine;

namespace SkylineSquabble.Presentation
{
    /// <summary>
    /// Marks a pond in the city's dressing (story 128): the dressing knows where ponds lie from these, to keep
    /// trees off them (<see cref="CityDressing.OnPond"/>).
    /// </summary>
    public sealed class PondMarker : MonoBehaviour
    {
        /// <summary>The pond's middle on the ground plane.</summary>
        public Vector2 Spot => new Vector2(transform.position.x, transform.position.z);

        /// <summary>
        /// How far from the pond's middle a tree's trunk stands at the least: the model's own distance, larger
        /// with a pond scaled up by hand.
        /// </summary>
        public float KeepOut => CityDressingShapes.PondKeepOut * Mathf.Max(Mathf.Abs(transform.lossyScale.x), Mathf.Abs(transform.lossyScale.z));
    }
}
