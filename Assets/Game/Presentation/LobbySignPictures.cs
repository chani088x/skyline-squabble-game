using SkylineSquabble.App;
using UnityEngine;

namespace SkylineSquabble.Presentation
{
    /// <summary>
    /// On the baked lobby's root (story 053): the material the four shops' signs are drawn with, mapped by
    /// their UV, and the signs' picture in each language (<c>tools/blender/lobby_sign_pictures.py</c>, the
    /// user's call: "간판은 uv로 그려라"). The home stage lays the picture of the language in use on them.
    /// </summary>
    public sealed class LobbySignPictures : MonoBehaviour
    {
        /// <summary>The signs' material, which the shops' sign parts share as baked.</summary>
        public Material Signs;

        /// <summary>The signs lettered in Korean.</summary>
        public Texture2D Korean;

        /// <summary>The signs lettered in English.</summary>
        public Texture2D English;

        /// <summary>The picture the signs show in a language: Korean when there is no other.</summary>
        public Texture2D PictureFor(GameLanguage language)
        {
            return language == GameLanguage.English && English != null ? English : Korean;
        }
    }
}
