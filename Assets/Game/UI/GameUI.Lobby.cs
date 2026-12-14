using System.Collections.Generic;
using SkylineSquabble.App;
using SkylineSquabble.Gameplay;
using SkylineSquabble.Networking;
using SkylineSquabble.Presentation;
using UnityEngine;
using UnityEngine.UI;

namespace SkylineSquabble.UI
{
    /// <summary>
    /// A room's lobby, drawn the way draft 1 draws it (story 050): a card for each seat in a row, the
    /// monster's face on the player's colour disc, who sits there and whether they are ready. The
    /// game starts by itself once everyone seated is ready and there are at least two. The room's
    /// size is the mode chosen before the room was opened; nothing here changes it. An online room
    /// (story 090) is drawn the same way from what its lobby says, before any match exists.
    /// </summary>
    public sealed partial class GameUI
    {
        /// <summary>A seat card's size (draft 1 at 1280 x 720, times 1.5).</summary>
        static readonly Vector2 LobbySeatSize = new Vector2(375f, 510f);

        /// <summary>The gap between two seat cards.</summary>
        const float LobbySeatGap = 54f;

        /// <summary>Where the pills at the screen's foot stand, down from the middle of the canvas.</summary>
        const float LobbyFootY = -426f;

        const float LobbyNameWidth = 340f;
        const float LobbyNameY = -51f;
        const float LobbySeatY = 9f;

        /// <summary>The ready pill on a seat card: under the monster's name, where the not-ready pill stands.</summary>
        static readonly Vector2 LobbyReadyTagSize = new Vector2(170f, 66f);
        const float LobbyReadyTagY = -177f;

        /// <summary>A seat card's middle across, for a room of <paramref name="count"/> seats: the row is centred on the screen.</summary>
        static float LobbySeatX(int seat, int count)
        {
            float row = (count * LobbySeatSize.x) + ((count - 1) * LobbySeatGap);
            return (-row * 0.5f) + (LobbySeatSize.x * 0.5f) + (seat * (LobbySeatSize.x + LobbySeatGap));
        }

        GameObject _lobby;
        Text _lobbyListed;
        GameObject _lobbyListedPlate;
        readonly GameObject[] _lobbySeats = new GameObject[NetProtocol.MaxPlayers];
        readonly Image[] _lobbyCards = new Image[NetProtocol.MaxPlayers];
        readonly Image[] _lobbyCardFrames = new Image[NetProtocol.MaxPlayers];
        readonly Shadow[] _lobbyCardDrops = new Shadow[NetProtocol.MaxPlayers];
        readonly Image[] _lobbyBadges = new Image[NetProtocol.MaxPlayers];
        readonly GameObject[] _lobbyOccupied = new GameObject[NetProtocol.MaxPlayers];
        readonly GameObject[] _lobbyEmpty = new GameObject[NetProtocol.MaxPlayers];
        readonly Image[] _lobbyFaces = new Image[NetProtocol.MaxPlayers];

        // The monster and colour each seat's face is painted in, so it is painted again only when one changes.
        readonly int[] _lobbyFaceCharacters = new int[NetProtocol.MaxPlayers];
        readonly int[] _lobbyFaceColours = new int[NetProtocol.MaxPlayers];

        readonly Text[] _lobbyNames = new Text[NetProtocol.MaxPlayers];
        readonly Text[] _lobbyMonsters = new Text[NetProtocol.MaxPlayers];
        readonly GameObject[] _lobbyHostTags = new GameObject[NetProtocol.MaxPlayers];
        readonly GameObject[] _lobbyYouTags = new GameObject[NetProtocol.MaxPlayers];
        readonly float[] _lobbyYouTagWidth = new float[NetProtocol.MaxPlayers];
        readonly GameObject[] _lobbyReadyTags = new GameObject[NetProtocol.MaxPlayers];
        readonly GameObject[] _lobbyWaiting = new GameObject[NetProtocol.MaxPlayers];
        readonly Text[] _lobbyStates = new Text[NetProtocol.MaxPlayers];
        Text _lobbyModeName;
        RectTransform _lobbyModePlate;
        string _lobbyModeShown;
        int _lobbyModeIndex = -1;
        GameLanguage _lobbyModeLanguage;
        Button _lobbyReady;
        Shadow _lobbyReadyDrop;
        Image _lobbyReadyFace;
        Image _lobbyReadyCheck;
        RectTransform _lobbyReadyLabel;
        Vector2 _lobbyReadyLabelHome;
        static readonly Vector2 ReadyUp = new Vector2(591f, -418f);
        static readonly Vector2 ReadyPress = new Vector2(0f, -6f);

        /// <summary>True while a room's lobby is on screen.</summary>
        public bool LobbyOpen => _lobby != null && _lobby.activeSelf;

        void BuildLobby()
        {
            _lobby = CreateScreen("Lobby", Scrim);
            Transform screen = _lobby.transform;
            CreateTitlePlate(screen, "Ribbon", Strings.LobbyTitle, new Vector2(0.5f, 1f), new Vector2(0f, PageTitleY), 720f, UiNavy);

            for (int seat = 0; seat < NetProtocol.MaxPlayers; seat++)
            {
                BuildLobbySeat(screen, seat, new Vector2(LobbySeatX(seat, NetProtocol.MaxPlayers), LobbySeatY));
            }

            // Foot, left: the mode this room is. Middle: where the room can be found. Right: ready.
            Image mode = CreateStickerPlate(screen, "Lobby_Mode", Center, new Vector2(-700f, LobbyFootY), new Vector2(420f, 102f), StickerCream, 0.6f);
            _lobbyModePlate = mode.rectTransform;
            var middleLeft = new Vector2(0f, 0.5f);
            CreateIcon(mode.transform, "Icon", UiArt.Get("icon-players"), middleLeft, new Vector2(54f, 0f), new Vector2(63f, 63f), Color.white).preserveAspect = true;
            _lobbyModeName = CreateText(mode.transform, string.Empty, 48, StickerInk, middleLeft, new Vector2(300f, 0f), new Vector2(300f, 80f), false, TextAnchor.MiddleLeft);
            _lobbyModeName.name = "Lobby_ModeName";

            // An online room's state while a seat is free or its match is being reached: a fact, not advice.
            Image listed = CreateStickerPlate(screen, "Lobby_ListedPlate", Center, new Vector2(0f, LobbyFootY), new Vector2(640f, 84f), StickerCream, 0.6f);
            _lobbyListedPlate = listed.gameObject;
            _lobbyListed = CreateText(listed.transform, Strings.WaitingListed, 36, StickerMuted, Center, Vector2.zero, new Vector2(590f, 70f), false);
            _lobbyListed.name = "Lobby_Listed";
            ShrinkToFit(_lobbyListed, 580f, 22);

            // Story 049: leaving is the round back button at the top left; ready is the pill at the foot,
            // right: pink while it is the thing to press, green once pressed (story 052).
            CreateBackArrow(_lobby, "Btn_LobbyLeave", Flow.ReturnToMenu);
            _lobbyReady = CreatePictureButton(screen, "Btn_Ready", Tone.Primary, Strings.Ready, 64, Center, ReadyUp, new Vector2(440f, 180f), ToggleReady, out _lobbyReadyFace);
            _lobbyReadyDrop = _lobbyReady.GetComponent<Shadow>();
            Text readyText = _lobbyReady.GetComponentInChildren<Text>();
            _lobbyReadyLabel = readyText.rectTransform;
            _lobbyReadyLabelHome = _lobbyReadyLabel.anchoredPosition;
            _lobbyReadyCheck = CreateIcon(_lobbyReady.transform, "Check", UiArt.Get("icon-check"), Center, new Vector2(-112f, 0f), new Vector2(64f, 64f), Color.white);
            _lobbyReadyCheck.preserveAspect = true;
            _lobbyReadyCheck.enabled = false;
            _lobby.SetActive(false);
        }

        /// <summary>One seat's card: its number, then either the player (face, name, monster, ready) or an open seat.</summary>
        void BuildLobbySeat(Transform screen, int seat, Vector2 position)
        {
            // The cards stand level (the user, 2026-11-30: stickers level, leaning only while pointed at).
            Image card = CreateStickerPlate(screen, "Lobby_Seat" + seat, Center, position, LobbySeatSize, StickerCream, BoardCorner);
            _lobbySeats[seat] = card.gameObject;
            _lobbyCards[seat] = card;
            _lobbyCardFrames[seat] = card.transform.Find("Frame").GetComponent<Image>();
            _lobbyCardDrops[seat] = card.GetComponent<Shadow>();

            // The player: a face on its colour's disc, the name (with "나" beside it), the monster's name, and ready.
            GameObject occupied = NewLobbyGroup(card.transform, "Occupied");
            _lobbyOccupied[seat] = occupied;
            _lobbyFaces[seat] = CreateMonsterFace(occupied.transform, "Lobby_Face" + seat, 0, 0, Center, new Vector2(0f, 114f), 240f);
            _lobbyFaceCharacters[seat] = -1;
            _lobbyNames[seat] = CreateText(occupied.transform, string.Empty, 51, StickerInk, Center, new Vector2(0f, LobbyNameY), new Vector2(LobbyNameWidth, 66f), false);
            _lobbyNames[seat].name = "Lobby_Name" + seat;

            // A name comes from another player's machine: it is shown as typed, never as markup.
            _lobbyNames[seat].supportRichText = false;
            FitToBox(_lobbyNames[seat], 28);
            _lobbyMonsters[seat] = CreateText(occupied.transform, string.Empty, 36, StickerMuted, Center, new Vector2(0f, -102f), new Vector2(330f, 50f), false);
            _lobbyMonsters[seat].name = "Lobby_Monster" + seat;
            FitToBox(_lobbyMonsters[seat], 22);

            Text you = CreateInkTag(occupied.transform, "Lobby_You" + seat, Strings.LobbyYouTagShort, 30, Center, new Vector2(0f, LobbyNameY));
            _lobbyYouTags[seat] = you.transform.parent.gameObject;
            _lobbyYouTagWidth[seat] = ((RectTransform)you.transform.parent).sizeDelta.x;

            // Ready: a green pill where the outlined one stood (story 052: green says done).
            Image ready = CreateStickerPlate(occupied.transform, "Lobby_ReadyTag" + seat, Center, new Vector2(0f, LobbyReadyTagY), LobbyReadyTagSize, StickerGoFace, PillRound(LobbyReadyTagSize.y));
            _lobbyReadyTags[seat] = ready.gameObject;
            _lobbyStates[seat] = CreateStickerText(ready.transform, Strings.LobbyReadyTag, 38, Center, new Vector2(0f, 2f), LobbyReadyTagSize - new Vector2(16f, 8f));
            _lobbyStates[seat].name = "Lobby_State" + seat;
            ShrinkToFit(_lobbyStates[seat], LobbyReadyTagSize.x - 24f, 22);

            // Not ready yet: an outlined, muted pill with the same word.
            Image waiting = CreateStickerPlate(occupied.transform, "Lobby_Waiting" + seat, Center, new Vector2(0f, -177f), new Vector2(156f, 66f), Color.clear, 0.6f);
            waiting.GetComponent<Shadow>().enabled = false;
            waiting.transform.Find("Frame").GetComponent<Image>().color = StickerMuted;
            Text waitingText = CreateText(waiting.transform, Strings.LobbyReadyTag, 39, StickerMuted, Center, Vector2.zero, new Vector2(140f, 56f), false);
            ShrinkToFit(waitingText, 136f, 22);
            _lobbyWaiting[seat] = waiting.gameObject;

            // An open seat: the players' picture and "open seat", on a paler card.
            GameObject empty = NewLobbyGroup(card.transform, "Empty");
            _lobbyEmpty[seat] = empty;
            Image people = CreateIcon(empty.transform, "Icon", UiArt.Get("icon-players"), Center, new Vector2(0f, 35f), new Vector2(144f, 144f), new Color(1f, 1f, 1f, 0.55f));
            people.preserveAspect = true;
            Text open = CreateText(empty.transform, Strings.LobbyEmptySeat, 45, StickerMuted, Center, new Vector2(0f, -81f), new Vector2(330f, 64f), false);
            open.name = "Lobby_Open" + seat;
            FitToBox(open, 26);

            // The seat's number sits on the card's top left corner, the host's tag on its top right.
            Image badge = CreateIcon(card.transform, "Badge", _circle, Center, new Vector2((-LobbySeatSize.x * 0.5f) + 15f, (LobbySeatSize.y * 0.5f) - 15f), new Vector2(72f, 72f), StickerInk);
            _lobbyBadges[seat] = badge;
            CreateText(badge.transform, (seat + 1).ToString(), 44, StickerCream, Center, Vector2.zero, new Vector2(70f, 60f), false);
            Text host = CreateInkTag(card.transform, "Lobby_Host" + seat, Strings.LobbyHostTagShort, 33, Center, Vector2.zero);
            var hostRect = (RectTransform)host.transform.parent;
            hostRect.anchoredPosition = new Vector2((LobbySeatSize.x * 0.5f) + 15f - (hostRect.sizeDelta.x * 0.5f), (LobbySeatSize.y * 0.5f) + 21f - (hostRect.sizeDelta.y * 0.5f));
            _lobbyHostTags[seat] = hostRect.gameObject;
        }

        /// <summary>An empty holder as big as its card, so a seat's two looks can be switched as one.</summary>
        static GameObject NewLobbyGroup(Transform card, string groupName)
        {
            var group = new GameObject(groupName, typeof(RectTransform));
            group.transform.SetParent(card, false);
            Stretch(group.GetComponent<RectTransform>(), 0f, 0f);
            return group;
        }

        void ToggleReady()
        {
            Flow.SetReady(!Flow.LocalReady);
        }

        /// <summary>Paints a seat card as taken (cream, ink border, shadow) or open (paler, faint border, no shadow).</summary>
        void SetLobbySeatLook(int seat, bool taken)
        {
            Image card = _lobbyCards[seat];
            card.color = taken ? StickerCream : new Color(StickerCream.r, StickerCream.g, StickerCream.b, 0.6f);
            _lobbyCardFrames[seat].color = taken ? StickerInk : new Color(StickerMuted.r, StickerMuted.g, StickerMuted.b, 0.8f);
            _lobbyCardDrops[seat].enabled = taken;
            _lobbyBadges[seat].color = taken ? StickerInk : StickerMuted;
        }

        /// <summary>Shows the room as it is now: called every frame while the lobby is up.</summary>
        void RefreshLobby()
        {
            if (!LobbyOpen)
            {
                return;
            }

            if (Flow.State == AppState.Room)
            {
                RefreshOnlineRoom();
                return;
            }

            NetSession session = Flow.Session;
            if (session == null)
            {
                return;
            }

            Roster roster = session.Roster;
            int size = session.RoomSize;
            for (int seat = 0; seat < NetProtocol.MaxPlayers; seat++)
            {
                RosterEntry entry = roster.Get(seat);
                bool taken = entry.Present;
                ShowLobbySeat(seat, size, taken, taken && seat == NetSession.HostSlot, taken && seat == session.LocalSlot, NetProtocol.CharacterOf(entry.Look),
                    View.ColourOf(seat), taken ? session.DisplayName(seat) : string.Empty, entry.Ready);
            }

            ShowLobbyFoot(size, session.LocalReady, null);
        }

        readonly int[] _roomPreferred = new int[NetProtocol.MaxPlayers];
        readonly List<MatchPlayer> _roomSeats = new List<MatchPlayer>(NetProtocol.MaxPlayers);
        readonly int[] _roomColours = new int[NetProtocol.MaxPlayers];

        // The names an online room's players sent, and as cleaned for the cards: cleaned once per change.
        readonly string[] _roomNamesSent = new string[NetProtocol.MaxPlayers];
        readonly string[] _roomNamesClean = new string[NetProtocol.MaxPlayers];

        /// <summary>
        /// An online room (story 090): its players in the order the match will seat them (story 113,
        /// <see cref="RoomPlan.SeatOrder"/>): the owner first, tagged as the room's maker, then the others as they came.
        /// Colours are settled as in a match, each monster in its own unless it is taken.
        /// </summary>
        void RefreshOnlineRoom()
        {
            OnlineMatchmaker room = Flow.Matchmaker;
            if (room == null)
            {
                return;
            }

            RoomPlan.SeatOrder(room.RoomPlayers, room.RoomOwner, _roomSeats);
            List<MatchPlayer> players = _roomSeats;
            int size = Mathf.Clamp(room.RoomSize, GameSimulation.MonsterCount, NetProtocol.MaxPlayers);
            for (int seat = 0; seat < NetProtocol.MaxPlayers; seat++)
            {
                _roomPreferred[seat] = seat < players.Count ? PlayerColors.OwnColourOf(NetProtocol.CharacterOf(players[seat].Look)) : PlayerColors.None;
            }

            PlayerColors.Assign(_roomPreferred, _roomColours);
            for (int seat = 0; seat < NetProtocol.MaxPlayers; seat++)
            {
                bool taken = seat < players.Count;
                MatchPlayer player = taken ? players[seat] : default;
                int character = NetProtocol.CharacterOf(player.Look);
                string name = taken ? RoomName(seat, player.Name) : string.Empty;
                ShowLobbySeat(seat, size, taken, taken && player.Id == room.RoomOwner, taken && player.Id == room.Me, character, _roomColours[seat],
                    name.Length > 0 ? name : CharacterName(character), player.Ready);
            }

            // Under the seats: that the room is on the list while a seat is free, or that its match is being reached.
            string state = room.RoomStarting ? Strings.Connecting : players.Count < size ? Strings.WaitingListed : null;
            ShowLobbyFoot(size, Flow.LocalReady, state);
        }

        /// <summary>The colour the lobby's seat card <paramref name="seat"/> last showed its monster in.</summary>
        public int LobbySeatColourOf(int seat)
        {
            return _lobbyFaceColours[seat];
        }

        /// <summary>A seat's name in an online room as it is shown: what the player sent, cleaned (SEC-004).</summary>
        string RoomName(int seat, string sent)
        {
            if (_roomNamesClean[seat] == null || sent != _roomNamesSent[seat])
            {
                _roomNamesSent[seat] = sent;
                _roomNamesClean[seat] = NetProtocol.SanitizeName(sent);
            }

            return _roomNamesClean[seat];
        }

        /// <summary>A monster's name, as <see cref="Strings.CharacterNames"/> has it.</summary>
        static string CharacterName(int character)
        {
            return Strings.CharacterNames[character];
        }

        /// <summary>One seat card: open or taken, and if taken, who sits there and whether they are ready.</summary>
        void ShowLobbySeat(int seat, int size, bool taken, bool isHost, bool isMe, int character, int colour, string name, bool ready)
        {
            bool open = seat < size;
            SetActive(_lobbySeats[seat], open);
            if (!open)
            {
                return;
            }

            ((RectTransform)_lobbySeats[seat].transform).anchoredPosition = new Vector2(LobbySeatX(seat, size), LobbySeatY);
            SetActive(_lobbyOccupied[seat], taken);
            SetActive(_lobbyEmpty[seat], !taken);
            SetLobbySeatLook(seat, taken);
            SetActive(_lobbyHostTags[seat], isHost);
            SetActive(_lobbyYouTags[seat], isMe);
            if (!taken)
            {
                _lobbyNames[seat].text = string.Empty;
                _lobbyMonsters[seat].text = string.Empty;
                return;
            }

            if (character != _lobbyFaceCharacters[seat] || colour != _lobbyFaceColours[seat])
            {
                _lobbyFaceCharacters[seat] = character;
                _lobbyFaceColours[seat] = colour;
                SetMonsterFace(_lobbyFaces[seat], character, colour);
            }

            _lobbyNames[seat].text = name;
            _lobbyMonsters[seat].text = CharacterName(character);

            // The "나" tag stands at the right end of the name, which gives up that much of its width.
            float tag = isMe ? _lobbyYouTagWidth[seat] + 12f : 0f;
            RectTransform nameRect = _lobbyNames[seat].rectTransform;
            nameRect.sizeDelta = new Vector2(LobbyNameWidth - tag, nameRect.sizeDelta.y);
            nameRect.anchoredPosition = new Vector2(-tag * 0.5f, LobbyNameY);
            ((RectTransform)_lobbyYouTags[seat].transform).anchoredPosition = new Vector2((LobbyNameWidth * 0.5f) - (_lobbyYouTagWidth[seat] * 0.5f), LobbyNameY);
            SetActive(_lobbyReadyTags[seat], ready);
            SetActive(_lobbyWaiting[seat], !ready);
        }

        /// <summary>The foot of the lobby: the mode's plate, the ready pill, and a line about the room or none.</summary>
        void ShowLobbyFoot(int size, bool ready, string state)
        {
            // The mode's name follows the room's size, and its plate follows the name. The name is made only
            // when the size or the language changes.
            int mode = Mathf.Clamp(size - 2, 0, 2);
            if (mode != _lobbyModeIndex || Strings.Language != _lobbyModeLanguage)
            {
                _lobbyModeIndex = mode;
                _lobbyModeLanguage = Strings.Language;
                string modeName = MenuModes.NameOf((MenuMode)mode);
                if (modeName != _lobbyModeShown)
                {
                    _lobbyModeShown = modeName;
                    _lobbyModeName.fontSize = 48;
                    _lobbyModeName.text = modeName;
                    ShrinkToFit(_lobbyModeName, 520f, 28);
                    float width = Mathf.Min(_lobbyModeName.preferredWidth, 520f) + 6f;
                    _lobbyModeName.rectTransform.sizeDelta = new Vector2(width, 80f);
                    _lobbyModeName.rectTransform.anchoredPosition = new Vector2(105f + (width * 0.5f), 0f);
                    float plateWidth = 105f + width + 36f;
                    _lobbyModePlate.sizeDelta = new Vector2(plateWidth, _lobbyModePlate.sizeDelta.y);
                    _lobbyModePlate.anchoredPosition = new Vector2(-960f + 129f + (plateWidth * 0.5f), LobbyFootY);
                }
            }

            // Pressed in while ready: the pill sinks onto its shadow, darker, with a check before its word.
            ((RectTransform)_lobbyReady.transform).anchoredPosition = ready ? ReadyUp + ReadyPress : ReadyUp;
            _lobbyReadyLabel.anchoredPosition = _lobbyReadyLabelHome + (ready ? new Vector2(36f, 0f) : Vector2.zero);
            _lobbyReadyCheck.enabled = ready;
            if (_lobbyReadyDrop != null)
            {
                _lobbyReadyDrop.enabled = !ready;
            }

            _lobbyReadyFace.color = ready ? StickerGoFace : UiPink;
            SetActive(_lobbyListedPlate, state != null);
            if (state != null && _lobbyListed.text != state)
            {
                _lobbyListed.text = state;
                _lobbyListed.fontSize = 36;
                ShrinkToFit(_lobbyListed, 580f, 22);
            }
        }
    }
}
