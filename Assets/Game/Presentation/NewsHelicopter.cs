using UnityEngine;

namespace SkylineSquabble.Presentation
{
    /// <summary>
    /// The news helicopter's body (story 132): antonmoek's "Low Poly Helicopter" (CC Attribution, see
    /// THIRD-PARTY-NOTICES.md), prepared by the build (NewsHelicopterModel), with the camera pod under its nose.
    /// <see cref="NewsHelicopterView"/> flies it.
    /// </summary>
    public sealed class NewsHelicopter : MonoBehaviour
    {
        /// <summary>The rotors, each an object of its own at its hub.</summary>
        public Transform MainRotor;
        public Transform TailRotor;

        /// <summary>The axis each rotor turns about, in its own space.</summary>
        public Vector3 MainAxis = Vector3.up;
        public Vector3 TailAxis = Vector3.right;

        /// <summary>The camera pod under the nose, turned to look at the fight; its lens is along +z.</summary>
        public Transform Pod;

        /// <summary>The camera in the pod. It draws into the picture the screens show, and only on the frames it is switched on.</summary>
        public Camera Feed;

        /// <summary>Turns the rotors on by these degrees.</summary>
        public void Spin(float mainDegrees, float tailDegrees)
        {
            MainRotor.Rotate(MainAxis, mainDegrees, Space.Self);
            TailRotor.Rotate(TailAxis, tailDegrees, Space.Self);
        }
    }
}
