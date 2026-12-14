using UnityEngine;

namespace SkylineSquabble.Presentation
{
    /// <summary>
    /// Marks a street lamp in the city's dressing (story 061): at night the game hangs a real light at
    /// <see cref="LightPoint"/>. Put it on any new lamp; without it the lamp's bulb glows but lights nothing.
    /// </summary>
    public sealed class LampMarker : MonoBehaviour
    {
        /// <summary>Where the light hangs, from the lamp's pivot (in the lamp's own space).</summary>
        public Vector3 LightPoint = CityDressingShapes.LampLightPoint;

        /// <summary>Where the light hangs in the world.</summary>
        public Vector3 WorldLight => transform.TransformPoint(LightPoint);

        void OnDrawGizmosSelected()
        {
            Gizmos.color = new Color(1f, 0.85f, 0.4f);
            Gizmos.DrawWireSphere(WorldLight, 0.35f);
        }
    }
}
