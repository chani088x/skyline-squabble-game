using System.Collections.Generic;
using SkylineSquabble.App;
using SkylineSquabble.Networking;
using UnityEngine;
using UnityEngine.UI;

namespace SkylineSquabble.UI
{
    /// <summary>
    /// The list of online rooms of the battle mode's size (story 090), each under the name of the player who opened
    /// it, with its map and how many sit in it. Nothing is typed here: it only shows what <see cref="GameFlow"/> has
    /// read and asks it to join the room that was pressed. The rows are made once and reused, so the pad highlight and
    /// the layout tests see the same controls however many rooms there are.
    /// </summary>
    public sealed partial class GameUI
    {
        /// <summary>How many rooms fit on the card; the rest are counted.</summary>
        public const int RoomRows = 4;

        // Draft 1 (story 050), in the board's own units (the board is 1320 x 710, its centre is 0,0):
        // the plate's content starts 108 below the box top, under the ribbon's tails.
        const float RoomRowTop = 106f;
        const float RoomRowSpacing = 110f;
        const float RoomRowWidth = 1200f;
        const float RoomRowHeight = 100f;

        readonly Button[] _roomButtons = new Button[RoomRows];
        readonly Text[] _roomLabels = new Text[RoomRows];
        readonly string[] _roomIds = new string[RoomRows];
        readonly Text[] _roomCounts = new Text[RoomRows];

        GameObject _rooms;
        Text _roomsStatus;
        Text _roomsMore;
        int _roomsDots = -1;
        int _roomsRevision = -1;

        void BuildRooms()
        {
            _rooms = CreateScreen("Rooms", Scrim);
            // Story 054: a little shorter than it was, so the pill that opens a room stands under it, not over its foot.
            Transform card = CreateBoard(_rooms, "RoomsCard", new Vector2(WindowWidth, 660f), Strings.RoomsTitle, out Text _);

            // The muted line under the ribbon: which battle mode's rooms these are, with the players' picture before it.
            CreateIcon(card, "Rooms_ModeIcon", UiArt.Get("icon-players"), Center, new Vector2(-579f, 194f), new Vector2(56f, 56f), Color.white).preserveAspect = true;
            _roomsMode = CreateText(card, string.Empty, 39, StickerMuted, Center, new Vector2(-34f, 194f), new Vector2(1000f, 52f), false, TextAnchor.MiddleLeft);
            _roomsMode.name = "Rooms_Mode";
            FitToBox(_roomsMode, 24);

            for (int i = 0; i < RoomRows; i++)
            {
                int row = i;
                float y = RoomRowTop - (i * RoomRowSpacing);

                // A white pill with an ink border, a face disc at its left, the host's name and the players' picture.
                Image face = CreateStickerPlate(card, "Btn_Room" + i, Center, new Vector2(0f, y), new Vector2(RoomRowWidth, RoomRowHeight), Color.white, Mathf.Clamp(RoomRowHeight / 80f, 0.35f, 1.4f));
                face.raycastTarget = true;
                var button = face.gameObject.AddComponent<Button>();
                FinishStickerButton(button, face);
                WireButton(button, () => OnRoomPressed(row));
                _roomButtons[i] = button;

                // The name comes from another player's machine: it is shown as typed, never as markup.
                Text label = CreateText(face.transform, string.Empty, 51, StickerInk, Center, new Vector2(-136f, 0f), new Vector2(680f, 80f), false, TextAnchor.MiddleLeft);
                label.supportRichText = false;

                // A long name in wide letters shrinks to stay on its pill, clear of the picture.
                FitToBox(label, 26);
                _roomLabels[i] = label;

                // A plain player's disc before the name, and how many sit in the room of how many at its end.
                Image disc = CreateIcon(face.transform, "Disc", UiArt.Get("round-pink"), Center, new Vector2(-544f, 0f), new Vector2(88f, 88f), Color.white);
                disc.preserveAspect = true;
                CreateIcon(disc.transform, "Picture", UiArt.Get("icon-player"), Center, new Vector2(-2f, 3f), new Vector2(54f, 54f), Color.white).preserveAspect = true;
                CreateIcon(face.transform, "Players", UiArt.Get("icon-players"), Center, new Vector2(420f, 0f), new Vector2(66f, 66f), Color.white).preserveAspect = true;
                Text count = CreateText(face.transform, string.Empty, 48, StickerInk, Center, new Vector2(512f, 0f), new Vector2(110f, 70f), false);
                count.name = "Count";
                _roomCounts[i] = count;
                face.gameObject.SetActive(false);
            }

            float middle = RoomRowTop - (RoomRowSpacing * (RoomRows - 1) * 0.5f);
            _roomsStatus = CreateText(card, Strings.RoomsSearching, 44, StickerMuted, Center, new Vector2(0f, middle), new Vector2(1000f, 80f), false);
            _roomsStatus.name = "Rooms_Status";
            _roomsMore = CreateText(card, string.Empty, 30, StickerMuted, Center, new Vector2(0f, -298f), new Vector2(820f, 40f), false);
            _roomsMore.name = "Rooms_More";

            // Story 049: back is the round button at the top left; opening a room of one's own is the pink
            // pill at the plate's foot, under it since story 054 (a sticker over the plate's edge read as a mistake).
            CreateBackArrow(_rooms, "Btn_CloseRooms", Flow.ReturnToMenu);
            CreatePictureButton(card, "Btn_Host", Tone.Primary, Strings.PlayHost, 58, Center, new Vector2(436f, -442f), new Vector2(420f, 150f), Flow.OpenRoom, out Image _);

            // The map a room opened here is played on (story 080), chosen beside the button that opens it, on
            // a cream plate of its own: the row stands under the board, over the city.
            CreatePanel(card, "Rooms_MapPlate", Center, new Vector2(-492f, -442f), new Vector2(660f, 104f), Tone.Secondary);
            _roomMapLabel = CreateChoiceRow(card, Strings.MapLabel, "RoomMap", -442f, () => StepMap(-1), () => StepMap(1), -760f);
            RefreshMapChoice();
        }

        Text _roomMapLabel;
        Text _roomsMode;

        /// <summary>
        /// Three dots after "looking", lit one after another, so the screen is seen to be working.
        /// All three are always there and only their brightness changes, so the words do not shift.
        /// </summary>
        void UpdateSearchingDots()
        {
            int lit = 1 + ((int)(Time.unscaledTime / SearchingDotSeconds) % 3);
            if (lit == _roomsDots)
            {
                return;
            }

            _roomsDots = lit;
            // The one label that uses markup, and only for its own dots: no player's words go into it.
            _roomsStatus.supportRichText = true;
            _roomsStatus.text = Strings.RoomsSearching + new string('.', lit) + DimDotsOpen + new string('.', 3 - lit) + DimDotsClose;
        }

        const float SearchingDotSeconds = 0.45f;
        const string DimDotsOpen = "<color=#5E587040>";
        const string DimDotsClose = "</color>";

        void OnRoomPressed(int row)
        {
            if (!string.IsNullOrEmpty(_roomIds[row]))
            {
                Flow.JoinRoom(_roomIds[row]);
            }
        }

        /// <summary>Redraws the rows when the list of rooms has changed.</summary>
        void RefreshRooms()
        {
            if (Flow.State != AppState.FindingRooms)
            {
                return;
            }

            RefreshMapChoice();
            string mode = MenuModes.NameOf((MenuMode)Mathf.Clamp(Flow.Settings.RoomSize - 2, 0, 2));
            if (_roomsMode.text != mode)
            {
                _roomsMode.text = mode;
            }

            // Looking until the list has been read once; after that an empty list says so.
            if (!Flow.RoomsRead)
            {
                UpdateSearchingDots();
            }
            else if (_roomsDots != 0)
            {
                _roomsDots = 0;
                _roomsStatus.supportRichText = false;
                _roomsStatus.text = Strings.RoomsNone;
            }

            if (_roomsRevision == Flow.RoomsRevision)
            {
                return;
            }

            _roomsRevision = Flow.RoomsRevision;
            IReadOnlyList<OnlineRoom> rooms = Flow.Rooms;
            for (int i = 0; i < RoomRows; i++)
            {
                bool shown = i < rooms.Count;
                SetActive(_roomButtons[i].gameObject, shown);
                if (!shown)
                {
                    _roomIds[i] = null;
                    continue;
                }

                OnlineRoom room = rooms[i];
                _roomIds[i] = room.Id;

                // The row is the name of whoever opened the room; one who gave none is shown as a monster's.
                string host = NetProtocol.SanitizeName(room.Name);
                if (host.Length == 0)
                {
                    host = Strings.MonsterName0;
                }

                // The room's map beside its maker (story 080), once there is more than one to tell apart.
                string map = Flow.Config.MapCount > 1 ? "  ·  " + Strings.MapName(Flow.Config.Maps != null && room.Map >= 0 && room.Map < Flow.Config.Maps.Length ? Flow.Config.Maps[room.Map] : null) : string.Empty;
                _roomLabels[i].text = host + map;
                _roomCounts[i].text = room.Players + "/" + room.Size;
                _roomButtons[i].interactable = true;
            }

            SetActive(_roomsStatus.gameObject, rooms.Count == 0);
            int extra = rooms.Count - RoomRows;
            _roomsMore.text = extra > 0 ? string.Format(Strings.RoomsMoreFormat, extra) : string.Empty;
        }
    }
}
