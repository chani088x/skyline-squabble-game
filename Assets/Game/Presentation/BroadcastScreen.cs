using UnityEngine;

namespace SkylineSquabble.Presentation
{
    /// <summary>
    /// One big screen on a tower's wall (story 132): its casing, modelled in Blender (tools/blender/broadcast.py),
    /// and the sheet the news helicopter's picture shows on. <see cref="NewsHelicopterView"/> hangs it and plays
    /// the picture.
    /// </summary>
    public sealed class BroadcastScreen : MonoBehaviour
    {
        public Renderer Frame;
        public Renderer Face;

        /// <summary>The tower it hangs on when that tower is a building of its own (story 081); none on a tower that only stands.</summary>
        public BuildingView Tower { get; set; }

        /// <summary>True while it is drawn.</summary>
        public bool Shown => Face.enabled;

        /// <summary>Draws it or hides it, casing and picture together.</summary>
        public void Show(bool shown)
        {
            if (Face.enabled != shown)
            {
                Face.enabled = shown;
                Frame.enabled = shown;
            }
        }

        /// <summary>Gives it the picture to show.</summary>
        public void Play(Material picture)
        {
            Face.sharedMaterial = picture;
        }
    }
}
