using SkylineSquabble.App;
using UnityEngine;

namespace SkylineSquabble.Presentation
{
    /// <summary>The shops of the lobby (story 053), one for each window the home screen opens.</summary>
    public enum LobbyShop
    {
        /// <summary>Not a shop's sign: lettering that stays as written, such as a level on the battle pass tower.</summary>
        None,
        Shop,
        DressUp,
        Achievements,
        BattlePass
    }

    /// <summary>
    /// Marks where a shop's sign in the lobby scene is lettered (story 053). The lobby is baked from the
    /// city by the editor (<c>LobbyBaker</c>); the lettering is laid on at run time, so it follows the
    /// language in use. The marker faces into the sign: lettering laid on it reads from in front.
    /// </summary>
    public sealed class LobbySign : MonoBehaviour
    {
        /// <summary>The scene the lobby is baked into, by name.</summary>
        public const string SceneName = "Lobby";

        /// <summary>The scene's one root object.</summary>
        public const string RootName = "Lobby";

        /// <summary>Which shop the sign names; <see cref="LobbyShop.None"/> for <see cref="Fixed"/> lettering.</summary>
        public LobbyShop Shop;

        /// <summary>The lettering of a sign that names no shop.</summary>
        public string Fixed = string.Empty;

        /// <summary>How tall the letters stand, in metres.</summary>
        public float Size = 1f;

        /// <summary>How wide the lettering may run, in metres.</summary>
        public float Room = 4f;

        /// <summary>Where the middle of the whole board is, along the marker's right (its +x), in metres: the lettering sits right of the icon.</summary>
        public float BoardOffset;

        /// <summary>How wide and tall the whole board is, rim included, in metres: what a finger presses.</summary>
        public Vector2 BoardSize = new Vector2(8f, 3f);

        /// <summary>The middle of the board, in the world.</summary>
        public Vector3 BoardCentre => transform.TransformPoint(new Vector3(BoardOffset, 0f, 0f));

        /// <summary>The board's four corners in the world.</summary>
        public void BoardCorners(Vector3[] four)
        {
            float halfWidth = BoardSize.x * 0.5f;
            float halfHeight = BoardSize.y * 0.5f;
            four[0] = transform.TransformPoint(new Vector3(BoardOffset - halfWidth, -halfHeight, 0f));
            four[1] = transform.TransformPoint(new Vector3(BoardOffset - halfWidth, halfHeight, 0f));
            four[2] = transform.TransformPoint(new Vector3(BoardOffset + halfWidth, halfHeight, 0f));
            four[3] = transform.TransformPoint(new Vector3(BoardOffset + halfWidth, -halfHeight, 0f));
        }

        /// <summary>The words on the sign, in the language in use.</summary>
        public string Words
        {
            get
            {
                switch (Shop)
                {
                    case LobbyShop.Shop: return Strings.Shop;
                    case LobbyShop.DressUp: return Strings.Customize;
                    case LobbyShop.Achievements: return Strings.AchievementsTitle;
                    case LobbyShop.BattlePass: return Strings.BattlePass;
                    default: return Fixed;
                }
            }
        }

        /// <summary>The shop a building in the lobby is, from its name in the Blender export.</summary>
        public static LobbyShop FromName(string name)
        {
            switch (name)
            {
                case "Shop": return LobbyShop.Shop;
                case "DressUp": return LobbyShop.DressUp;
                case "Achievements": return LobbyShop.Achievements;
                case "BattlePass": return LobbyShop.BattlePass;
                default: return LobbyShop.None;
            }
        }
    }
}
