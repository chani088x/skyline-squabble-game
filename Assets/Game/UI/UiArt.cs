using System.Collections.Generic;
using UnityEngine;

namespace SkylineSquabble.UI
{
    /// <summary>
    /// The UI's pictures (story 049): the sticker kit, the logo and the mode cards, kept under
    /// Resources/UI and imported as uncompressed sprites. Loaded once each and kept.
    /// </summary>
    public static class UiArt
    {
        public const string Folder = "UI/";

        static readonly Dictionary<string, Sprite> Loaded = new Dictionary<string, Sprite>();

        /// <summary>The sprite of that name under Resources/UI, or null if there is none.</summary>
        public static Sprite Get(string name)
        {
            if (!Loaded.TryGetValue(name, out Sprite sprite))
            {
                sprite = Resources.Load<Sprite>(Folder + name);
                if (sprite == null)
                {
                    Debug.LogWarning("UI picture missing: " + Folder + name);
                }

                Loaded[name] = sprite;
            }

            return sprite;
        }
    }
}
