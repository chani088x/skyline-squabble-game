using System;
using System.Globalization;
using System.Text;
using SkylineSquabble.Gameplay;
using Unity.Netcode;
using UnityEngine;

namespace SkylineSquabble.Networking
{
    /// <summary>
    /// Wire format and connection rules. Replication strategy: snapshots go unreliable at
    /// <see cref="SendRateHz"/> and are interpolated on clients; gameplay events go reliable once;
    /// input goes unreliable at the same rate and repeats its button counters, so losses are harmless.
    /// Building state travels only in reliable events, so its cost does not grow with the city.
    /// Budget: about 100 bytes per snapshot, roughly 3 KB/s each way; with the city defence's six tanks
    /// (story 073, <see cref="TankSnapshot.Bytes"/> each) about 190 bytes, roughly 6 KB/s to each client.
    /// Rooms are listed outside a session, by Unity Lobby (story 090), whose data does not touch <see cref="Version"/>.
    /// </summary>
    public static class NetProtocol
    {
        /// <summary>
        /// Bump whenever a message layout or the rules change. 5: the session carries its room's id.
        /// 6: a state carries the host's clock, which clients draw it by, and up to four monsters;
        /// the session carries a roster of up to four players (2026-11-28 improvements).
        /// 7: a look may name four monsters, not two (story 047); an older build would draw the new
        /// two as Todol, so the two do not meet.
        /// 8: a state carries the city defence's tanks, and tanks fire, sound the alarm and are flattened
        /// in events (story 073: tanks in LAN matches).
        /// 9: a monster may hold a tank and fire it, so its state carries the tank and the shells left, and
        /// a tank may be hidden (story 074).
        /// 10: things rise from the ground and are picked up in events, a monster carries a snack in its
        /// pouch and may be eating it, and a client can press eat (story 075).
        /// 11: weapons rise too, a monster may hold one with its uses left, and swings and water shots are
        /// events (story 076).
        /// 12: a state says which buildings are special and each monster's boost, and boosts and special
        /// landings are events (story 077).
        /// 13: a state carries the Ferris wheel, which can be ridden off its stand and rolls through the city,
        /// and its boarding, breaking and sinking are events (story 078).
        /// 14: a room is played on a chosen map; its announcement and the request to join name it (story 080).
        /// 15: the downtown towers are buildings of a fourth size, lifted with the power boost and flattened by
        /// the wheel, and a grab a tower refuses is an event (story 081).
        /// 16: the special buildings and boosts are gone, so a state no longer says which buildings are special
        /// or what boost a monster has, and boosts and special landings are no longer events; instead a state
        /// says whether the finale is open, which the wheel and the towers now wait for (story 083).
        /// 17: a state carries the rising sea (its stage, the dry circle and the next one) and the finale gift, the
        /// sea's rising and the finale's opening are events, and a client says while its action button is held,
        /// which a tower's pull needs (story 084).
        /// 18: a monster's state carries its rage and the seconds left, and rage starting and ending are events
        /// (story 086).
        /// 19: a Ferris wheel ticket rises as a sixth kind of thing on the ground, and a monster's state says whether
        /// it carries one (story 087).
        /// 20: the finale and its gift are gone, so a state no longer carries them and the finale's opening is no
        /// longer an event; a monster's rage is a yes or no with no seconds; a client counts presses of its board
        /// key, which gets on the Ferris wheel with a ticket (story 089).
        /// 21: rooms are online (Unity Lobby), so a session no longer carries the id of a room announced on the network;
        /// a client's request to join carries its device key, and a device already in the match is refused (story 090).
        /// 22: a monster's hit says what hit it (story 095), and a client says whether it aims with a finger or a
        /// stick, which lets the crosshair be a little off a building or tank it pulls up (story 096).
        /// 23: the slap has its own key, so a client sends its presses of it, and a slap at nobody swings at the air
        /// (story 097).
        /// 24: a weapon or tank in hand runs out of time, so a monster's state says how long it has been held (story 099).
        /// 25: the lobby's owner hosts and writes the code to its match into the lobby's own data, where before every
        /// player wrote a score and a code about themselves; a game of the old rules and one of the new would wait
        /// for each other for ever, and lobbies are found by this number (security review 2026-12-05, finding 2).
        /// 26: a flight that runs into a building stops there (story 101), so the start of a flight says how high it
        /// ends (an event's Value4), and a landing how high it was.
        /// 27: a state says how long the host has acted on the input it acknowledges, so a client measures its
        /// prediction against the same moment (story 105, a joined player's stutter and late input).
        /// 28: a client's request to join carries its place in the room, so the match seats everyone as the room lists
        /// them (story 113).
        /// 29: a client's input says how high its crosshair's point is, so the host's water stream flies straight to
        /// it (story 112).
        /// 30: every round's map is loaded again on every machine (story 118): the room's list carries the load asked
        /// for and who has it, a client says when it has, and the host begins the round only then. A game of the old
        /// rules would never say so, and would be waited for at every round.
        /// 31: a state says what the Ferris wheel can still take (story 122), one more byte an older game would
        /// not read. A host of this number also tells what the sea took from a monster standing in it (story 123,
        /// the event SeaHurt); no game of 31 had gone out before that was added, so the number stayed.
        /// 32: a match's first round holds the map's introduction on its countdown's clock (story 126). Nothing new
        /// is sent, but an older game would count that round down from nine while the others watch the city.
        /// </summary>
        public const ushort Version = 32;

        /// <summary>Longest name a player may use, in text units.</summary>
        public const int MaxNameLength = 12;

        public const ushort DefaultPort = 7777;

        /// <summary>The most players a room holds, and the most monsters a state carries.</summary>
        public const int MaxPlayers = 4;
        public const float SendRateHz = 30f;

        /// <summary>
        /// How often a client sends its input, a second; a press of a button is sent at once besides. Twice the
        /// rate of states: an input that waits for its turn is that much later on the host.
        /// </summary>
        public const float InputRateHz = 60f;
        public const float PredictionSnapDistance = 8f;

        /// <summary>
        /// How fast a client's own monster closes on where the host has it, as a share of what is left a second.
        /// Spread over every frame: it used to take a fifth of the error in one frame each time a state came,
        /// thirty pushes a second that the camera, fixed to the monster, showed as stutter.
        /// </summary>
        public const float PredictionCorrectionRate = 10f;

        /// <summary>The longest a state may say the host has acted on an input, in seconds; past it the answer is the same.</summary>
        public const float MaximumAckAge = 1f;
        public const string RejectVersion = "version";

        /// <summary>The reason given to a client whose world was built for another map than the room's (story 080).</summary>
        public const string RejectMap = "map";
        public const string RejectFull = "full";

        /// <summary>The reason given to a device that is already in the match (story 090: one seat per device).</summary>
        public const string RejectSameDevice = "device";

        /// <summary>
        /// How far a client's own monster is from where the host has it: the host's position against where the
        /// client had foreseen it for the same moment. An error too large to smooth is a snap: it is taken at once.
        /// </summary>
        public static Vector2 PredictionError(Vector2 reference, Vector2 server, out bool snapped)
        {
            Vector2 error = server - reference;
            snapped = error.magnitude > PredictionSnapDistance;
            return error;
        }

        /// <summary>The share of an error still to close that one frame of <paramref name="deltaTime"/> seconds takes: the same in a second at any frame rate.</summary>
        public static float CorrectionShare(float deltaTime)
        {
            return 1f - Mathf.Exp(-PredictionCorrectionRate * Mathf.Max(0f, deltaTime));
        }

        /// <summary>The player colours: pink, green, yellow, blue (see PlayerColors).</summary>
        public const int LookTintCount = PlayerColors.Count;
        public const int LookHatCount = 5;
        public const int LookDanceCount = 3;

        /// <summary>
        /// The monsters a player can play: 0 Mungchi, 1 Todol (2026-11-28 improvements, phase 3),
        /// 2 Joreumi, 3 Suyeomi (story 047).
        /// </summary>
        public const int LookCharacterCount = 4;

        /// <summary>
        /// Packs a colour, a hat (0 for none), a victory dance and a monster into one number. The look
        /// already travels and is cleaned on the way, so the monster a player chose goes with it.
        /// </summary>
        public static int PackLook(int tint, int hat, int dance, int character = 0)
        {
            return Mathf.Clamp(tint, 0, LookTintCount - 1) | (Mathf.Clamp(hat, 0, LookHatCount - 1) << 8) | (Mathf.Clamp(dance, 0, LookDanceCount - 1) << 16)
                | (Mathf.Clamp(character, 0, LookCharacterCount - 1) << 24);
        }

        /// <summary>Unpacks a look, clamping every part to what exists, so bad input cannot break drawing.</summary>
        public static void UnpackLook(int packed, out int tint, out int hat, out int dance)
        {
            UnpackLook(packed, out tint, out hat, out dance, out int _);
        }

        /// <summary>Unpacks a look with the monster it is worn by.</summary>
        public static void UnpackLook(int packed, out int tint, out int hat, out int dance, out int character)
        {
            tint = Mathf.Clamp(packed & 0xFF, 0, LookTintCount - 1);
            hat = Mathf.Clamp((packed >> 8) & 0xFF, 0, LookHatCount - 1);
            dance = Mathf.Clamp((packed >> 16) & 0xFF, 0, LookDanceCount - 1);
            character = Mathf.Clamp((packed >> 24) & 0xFF, 0, LookCharacterCount - 1);
        }

        /// <summary>The monster a look is worn by.</summary>
        public static int CharacterOf(int packed)
        {
            UnpackLook(packed, out int _, out int _, out int _, out int character);
            return character;
        }

        /// <summary>The colour a look asks for.</summary>
        public static int ColourOf(int packed)
        {
            UnpackLook(packed, out int tint, out int _, out int _, out int _);
            return tint;
        }

        /// <summary>Returns a look with every part forced into range.</summary>
        public static int SanitizeLook(int packed)
        {
            UnpackLook(packed, out int tint, out int hat, out int dance, out int character);
            return PackLook(tint, hat, dance, character);
        }

        /// <summary>
        /// Cleans a player name: trims it, limits its length, and drops what has no business in a
        /// name shown on someone else's screen (SEC-004) — control characters, characters that are
        /// not drawn but change how the rest is (direction overrides, zero-width marks, line
        /// separators), and the angle brackets text markup is written with.
        /// </summary>
        public static string SanitizeName(string raw)
        {
            if (string.IsNullOrWhiteSpace(raw))
            {
                return string.Empty;
            }

            string trimmed = raw.Trim();
            var clean = new StringBuilder(MaxNameLength);
            for (int i = 0; i < trimmed.Length && clean.Length < MaxNameLength; i++)
            {
                bool pair = char.IsSurrogatePair(trimmed, i);
                if (!IsNameCharacter(trimmed, i))
                {
                    i += pair ? 1 : 0;
                    continue;
                }

                if (pair)
                {
                    // Both halves or neither: half a pair is not a character.
                    if (clean.Length + 2 > MaxNameLength)
                    {
                        break;
                    }

                    clean.Append(trimmed[i]).Append(trimmed[i + 1]);
                    i++;
                }
                else
                {
                    clean.Append(trimmed[i]);
                }
            }

            return clean.ToString().Trim();
        }

        static bool IsNameCharacter(string text, int index)
        {
            char character = text[index];
            if (character == '<' || character == '>')
            {
                return false;
            }

            // A surrogate with no partner is not a character at all.
            if (char.IsSurrogate(character) && !char.IsSurrogatePair(text, index))
            {
                return false;
            }

            switch (char.GetUnicodeCategory(text, index))
            {
                case UnicodeCategory.Control:
                case UnicodeCategory.Format:
                case UnicodeCategory.LineSeparator:
                case UnicodeCategory.ParagraphSeparator:
                case UnicodeCategory.OtherNotAssigned:
                    return false;
                default:
                    return true;
            }
        }

        /// <summary>
        /// Connection payload a client presents to the host: its protocol, the map its world was built for, its
        /// device key (story 090, <see cref="DeviceKey"/>: a hash, never the device's own id), and its place in the
        /// room it came from (story 113), or <see cref="NoPlace"/>.
        /// </summary>
        public static byte[] CreatePayload(ushort version, byte map = 0, ulong deviceKey = 0UL, byte place = NoPlace)
        {
            byte[] payload = new byte[PayloadLength];
            BitConverter.GetBytes(version).CopyTo(payload, 0);
            payload[sizeof(ushort)] = map;
            BitConverter.GetBytes(deviceKey).CopyTo(payload, DeviceKeyOffset);
            payload[PlaceOffset] = place;
            return payload;
        }

        const int DeviceKeyOffset = sizeof(ushort) + 1;
        const int PlaceOffset = DeviceKeyOffset + sizeof(ulong);
        const int PayloadLength = PlaceOffset + 1;

        /// <summary>True when a client's payload matches this build's protocol.</summary>
        public static bool IsCompatible(byte[] payload)
        {
            return payload != null && payload.Length == PayloadLength && BitConverter.ToUInt16(payload, 0) == Version;
        }

        /// <summary>The map a compatible client's world was built for.</summary>
        public static int MapOf(byte[] payload)
        {
            return IsCompatible(payload) ? payload[sizeof(ushort)] : -1;
        }

        /// <summary>The device key a compatible client presented, or 0 (which no device has).</summary>
        public static ulong DeviceKeyOf(byte[] payload)
        {
            return IsCompatible(payload) ? BitConverter.ToUInt64(payload, DeviceKeyOffset) : 0UL;
        }

        /// <summary>A client's payload with no place in a room: it is seated after those with one.</summary>
        public const byte NoPlace = byte.MaxValue;

        /// <summary>
        /// The place in its room a compatible client presented (story 113, <see cref="RoomPlan.SeatRankOf"/>), from 1:
        /// place 0 is the host's own, so a client asking for it is given 1. <see cref="NoPlace"/> when it has none.
        /// </summary>
        public static byte PlaceOf(byte[] payload)
        {
            if (!IsCompatible(payload))
            {
                return NoPlace;
            }

            byte place = payload[PlaceOffset];
            return place == 0 ? (byte)1 : place;
        }

        /// <summary>Validates a client-supplied input and clamps it into legal ranges.</summary>
        public static bool TrySanitize(ref InputPacket packet, float arenaHalfSize)
        {
            if (!IsFinite(packet.Move) || !IsFinite(packet.Aim) || !IsFinite(packet.AimHeight))
            {
                return false;
            }

            packet.Move = Vector2.ClampMagnitude(packet.Move, 1f);
            packet.Aim.x = Mathf.Clamp(packet.Aim.x, -arenaHalfSize * 2f, arenaHalfSize * 2f);
            packet.Aim.y = Mathf.Clamp(packet.Aim.y, -arenaHalfSize * 2f, arenaHalfSize * 2f);

            // The crosshair's point (story 112) is no lower than the ground and no higher than the aim reaches across.
            packet.AimHeight = Mathf.Clamp(packet.AimHeight, 0f, arenaHalfSize * 2f);
            return true;
        }

        /// <summary>
        /// Validates a state the host sent before a client draws from it (SEC-002). A client used to
        /// take every field as it came, and several are used to index arrays.
        /// </summary>
        /// <param name="buildingCount">How many building slots the arena has.</param>
        /// <param name="arenaHalfSize">Half the arena's width; positions are clamped to twice this.</param>
        /// <returns>False when the snapshot must be dropped.</returns>
        public static bool TrySanitize(ref Snapshot snapshot, int buildingCount, float arenaHalfSize)
        {
            if (snapshot.Phase > (byte)MatchPhase.Finished
                || snapshot.Count < 2 || snapshot.Count > MaxPlayers
                || snapshot.Winner < MatchRules.Undecided || snapshot.Winner >= snapshot.Count
                || !IsFinite(snapshot.PhaseTimer) || !IsFinite(snapshot.HostTime) || !IsFinite(snapshot.AckAge))
            {
                return false;
            }

            snapshot.AckAge = Mathf.Clamp(snapshot.AckAge, 0f, MaximumAckAge);

            // A tank's position and turns come packed in whole numbers, which are always in range.
            if (snapshot.TankCount > GameSimulation.MaxTanks)
            {
                return false;
            }

            // The sea (story 084): numbers.
            if (!IsFinite(snapshot.SeaCenter) || !IsFinite(snapshot.SeaRadius) || !IsFinite(snapshot.SeaNextCenter) || !IsFinite(snapshot.SeaNextRadius))
            {
                return false;
            }

            float seaLimit = arenaHalfSize * 4f;
            snapshot.SeaRadius = Mathf.Clamp(snapshot.SeaRadius, 0f, seaLimit);
            snapshot.SeaNextRadius = Mathf.Clamp(snapshot.SeaNextRadius, 0f, seaLimit);
            snapshot.SeaCenter = Vector2.ClampMagnitude(snapshot.SeaCenter, seaLimit);
            snapshot.SeaNextCenter = Vector2.ClampMagnitude(snapshot.SeaNextCenter, seaLimit);

            // The Ferris wheel (story 078): a phase there is, a rider who is there or none, numbers.
            if (snapshot.WheelPhaseCode > (byte)WheelPhase.Gone || snapshot.WheelRider < -1 || snapshot.WheelRider >= snapshot.Count
                || !IsFinite(snapshot.WheelPosition) || !IsFinite(snapshot.WheelHeading) || !IsFinite(snapshot.WheelRolled))
            {
                return false;
            }

            float wheelLimit = arenaHalfSize * 2f;
            snapshot.WheelPosition.x = Mathf.Clamp(snapshot.WheelPosition.x, -wheelLimit, wheelLimit);
            snapshot.WheelPosition.y = Mathf.Clamp(snapshot.WheelPosition.y, -wheelLimit, wheelLimit);

            for (int i = 0; i < snapshot.TankCount; i++)
            {
                if ((snapshot.Tank(i).Alert & TankSnapshot.AlertMask) >= TankAlertStates)
                {
                    return false;
                }
            }

            return TrySanitize(ref snapshot.Monster0, buildingCount, arenaHalfSize)
                && TrySanitize(ref snapshot.Monster1, buildingCount, arenaHalfSize)
                && (snapshot.Count < 3 || TrySanitize(ref snapshot.Monster2, buildingCount, arenaHalfSize))
                && (snapshot.Count < 4 || TrySanitize(ref snapshot.Monster3, buildingCount, arenaHalfSize));
        }

        /// <summary>How many alert states a tank has (the defence's AlertState: patrol to disabled).</summary>
        const byte TankAlertStates = 5;

        /// <summary>The longest a shell may be said to fly, in seconds.</summary>
        const float LongestShellFlight = 10f;

        static bool TrySanitize(ref MonsterSnapshot monster, int buildingCount, float arenaHalfSize)
        {
            if (!IsFinite(monster.Position) || !IsFinite(monster.Facing)
                || !IsFinite(monster.Health) || !IsFinite(monster.DashCooldown) || !IsFinite(monster.GrabProgress) || !IsFinite(monster.Height)
                || monster.Action > (byte)MonsterAction.Eating
                || monster.PouchCode > GroundItem.SnackKindCount
                || (monster.WeaponCode != 0 && !GroundItem.IsWeapon((GroundItemKind)(monster.WeaponCode - 1)))
                || !IsBuildingOrNone(monster.Held, buildingCount) || !IsBuildingOrNone(monster.Grabbing, buildingCount)
                || monster.HeldTankCode > GameSimulation.MaxTanks || monster.GrabTankCode > GameSimulation.MaxTanks)
            {
                return false;
            }

            // In range but absurd is brought back rather than refused: the picture stays sane and the
            // match goes on.
            float limit = arenaHalfSize * 2f;
            monster.Position.x = Mathf.Clamp(monster.Position.x, -limit, limit);
            monster.Position.y = Mathf.Clamp(monster.Position.y, -limit, limit);
            monster.GrabProgress = Mathf.Clamp01(monster.GrabProgress);
            monster.Height = Mathf.Clamp(monster.Height, 0f, MaxDrawnHeight);
            return true;
        }

        /// <summary>Higher than anything in the game can jump or be thrown; a height past it is drawn at it.</summary>
        public const float MaxDrawnHeight = 500f;

        /// <summary>Validates an event the host sent before a client acts on it (SEC-002).</summary>
        /// <param name="buildingCount">How many building slots the arena has.</param>
        /// <param name="deviceCount">How many devices the course has; none outside the training ground.</param>
        /// <param name="sizeCount">How many building sizes there are.</param>
        /// <returns>False when the event must be dropped.</returns>
        public static bool TrySanitize(ref SimEvent simEvent, int buildingCount, int deviceCount, int sizeCount)
        {
            // Every event names a monster, even where it does not use it (it is then slot 0); the
            // other monster may be nobody.
            if (simEvent.Monster < 0 || simEvent.Monster >= MaxPlayers
                || simEvent.Other < -1 || simEvent.Other >= MaxPlayers
                || !IsFinite(simEvent.A) || !IsFinite(simEvent.B)
                || !IsFinite(simEvent.Value) || !IsFinite(simEvent.Value2) || !IsFinite(simEvent.Value3) || !IsFinite(simEvent.Value4))
            {
                return false;
            }

            switch (simEvent.Kind)
            {
                // These are about one building, which must exist.
                case SimEventKind.GrabStarted:
                case SimEventKind.Grabbed:
                    return simEvent.Building >= 0 && simEvent.Building < buildingCount;

                // These also carry its size, which is used to pick effects.
                case SimEventKind.ThrowStarted:
                case SimEventKind.ThrowLanded:
                case SimEventKind.BuildingBroken:
                case SimEventKind.BuildingRegrown:
                    return simEvent.Building >= 0 && simEvent.Building < buildingCount && simEvent.Size < sizeCount;

                // A tower that shuddered at a grab too weak for it (story 081).
                case SimEventKind.GrabRefused:
                    return simEvent.Building >= 0 && simEvent.Building < buildingCount && simEvent.Size == (byte)BuildingSize.Huge;

                // A pull can end with its building already gone.
                case SimEventKind.GrabCancelled:
                    return IsBuildingOrNone(simEvent.Building, buildingCount);

                // Here "Building" is a device of the course.
                case SimEventKind.DeviceChanged:
                case SimEventKind.CheckpointReached:
                    return simEvent.Building >= 0 && simEvent.Building < deviceCount;

                case SimEventKind.PickupTaken:
                    return simEvent.Building >= 0 && simEvent.Building < deviceCount && simEvent.Size < GameConfig.ItemKindCount;

                case SimEventKind.ItemUsed:
                    return simEvent.Size < GameConfig.ItemKindCount;

                // "Building" is the tank.
                case SimEventKind.TankFired:
                    return IsTank(simEvent.Building) && simEvent.Value > 0f && simEvent.Value <= LongestShellFlight;

                case SimEventKind.TankAlert:
                case SimEventKind.TankFlattened:
                case SimEventKind.TankGrabbed:
                case SimEventKind.TankBroken:
                    return IsTank(simEvent.Building);

                // A shell from a tank in hand (story 074).
                case SimEventKind.ShotFired:
                    return IsTank(simEvent.Building) && simEvent.Value > 0f && simEvent.Value <= LongestShellFlight;

                case SimEventKind.ShotLanded:
                    return true;

                // Things on the ground and the pouch (story 075): "Size" is the kind.
                case SimEventKind.ItemSpawned:
                case SimEventKind.ItemPicked:
                    return simEvent.Size < GroundItem.KindCount;

                case SimEventKind.SnackEaten:
                    return simEvent.Size < GroundItem.SnackKindCount;

                // The weapon in hand (story 076): "Size" is its kind.
                case SimEventKind.WeaponSwung:
                case SimEventKind.WeaponBroken:
                    return GroundItem.IsWeapon((GroundItemKind)simEvent.Size);

                case SimEventKind.WaterFired:
                    return simEvent.Value > 0f && simEvent.Value <= LongestShellFlight;

                // The Ferris wheel (story 078).
                case SimEventKind.WheelBoarded:
                case SimEventKind.WheelLeft:
                case SimEventKind.WheelSunk:
                case SimEventKind.WheelRestored:
                    return true;

                case SimEventKind.WheelBroken:
                    return simEvent.Value >= WheelState.BrokenByBuildings && simEvent.Value <= WheelState.BrokenByABlow;

                case SimEventKind.WaterLanded:
                    return true;

                // The rising sea (story 084).
                case SimEventKind.SeaRising:
                    return simEvent.Size >= 1 && simEvent.Value > 0f && simEvent.Value <= LongestSeaReach
                        && simEvent.Value2 >= 0f && simEvent.Value2 <= LongestSeaRise;

                // What the sea took from a monster standing in it (story 123).
                case SimEventKind.SeaHurt:
                    return simEvent.Value > 0f && simEvent.Value <= MostSeaHurt;

                // Rage (story 086): about the monster the event names.
                case SimEventKind.RageStarted:
                case SimEventKind.RageEnded:
                    return true;

                case SimEventKind.PhaseChanged:
                case SimEventKind.Dashed:
                case SimEventKind.MonsterHit:
                case SimEventKind.Slapped:
                case SimEventKind.SlapMissed:
                case SimEventKind.Jumped:
                case SimEventKind.Landed:
                case SimEventKind.HazardHit:
                    return true;

                // A kind this build does not know.
                default:
                    return false;
            }
        }

        /// <summary>The widest a dry circle and the longest a rise may be said to be (story 084).</summary>
        const float LongestSeaReach = 2000f;
        const float LongestSeaRise = 600f;

        /// <summary>More than the sea could take from any monster between two notes of it (story 123).</summary>
        const float MostSeaHurt = 1000f;

        static bool IsTank(int tank)
        {
            return tank >= 0 && tank < GameSimulation.MaxTanks;
        }

        static bool IsBuildingOrNone(int building, int buildingCount)
        {
            return building >= MonsterState.NoBuilding && building < buildingCount;
        }

        static bool IsFinite(float value)
        {
            return !float.IsNaN(value) && !float.IsInfinity(value);
        }

        static bool IsFinite(Vector2 value)
        {
            return !float.IsNaN(value.x) && !float.IsInfinity(value.x) && !float.IsNaN(value.y) && !float.IsInfinity(value.y);
        }
    }

    /// <summary>Client intent. Button presses are counters so a lost packet cannot lose a press.</summary>
    public struct InputPacket : INetworkSerializable
    {
        public ushort Sequence;
        public Vector2 Move;
        public Vector2 Aim;
        public byte ActionCount;
        public byte DashCount;
        public byte CancelCount;
        public byte JumpCount;
        public bool JumpHeld;

        /// <summary>True while the action button is down (story 084): a tower is only pulled up while it is held.</summary>
        public bool ActionHeld;

        /// <summary>Presses of eat (story 075).</summary>
        public byte UseItemCount;

        /// <summary>Presses of the board key, which gets on the Ferris wheel with a ticket (story 089).</summary>
        public byte BoardCount;

        /// <summary>True when the client's view was last turned with a finger or a stick (story 096).</summary>
        public bool AimLeeway;

        /// <summary>Presses of the slap key (story 097).</summary>
        public byte SlapCount;

        /// <summary>How high the crosshair's point is (story 112): a water stream flies straight toward it.</summary>
        public float AimHeight;

        public void NetworkSerialize<T>(BufferSerializer<T> serializer) where T : IReaderWriter
        {
            serializer.SerializeValue(ref UseItemCount);
            serializer.SerializeValue(ref BoardCount);
            serializer.SerializeValue(ref Sequence);
            serializer.SerializeValue(ref Move);
            serializer.SerializeValue(ref Aim);
            serializer.SerializeValue(ref ActionCount);
            serializer.SerializeValue(ref DashCount);
            serializer.SerializeValue(ref CancelCount);
            serializer.SerializeValue(ref JumpCount);
            serializer.SerializeValue(ref JumpHeld);
            serializer.SerializeValue(ref ActionHeld);
            serializer.SerializeValue(ref AimLeeway);
            serializer.SerializeValue(ref SlapCount);
            serializer.SerializeValue(ref AimHeight);
        }
    }

    /// <summary>Replicated state of one monster.</summary>
    public struct MonsterSnapshot : INetworkSerializable
    {
        public Vector2 Position;
        public Vector2 Facing;
        public float Health;
        public float DashCooldown;
        public float GrabProgress;
        public float Height;
        public byte Action;
        public short Held;
        public short Grabbing;
        public bool Dashing;

        /// <summary>The defence tank in hand plus one, 0 for none (story 074): a state made empty holds no tank.</summary>
        public byte HeldTankCode;

        /// <summary>The tank being pulled up plus one, 0 for none.</summary>
        public byte GrabTankCode;

        /// <summary>Shells left in the tank in hand.</summary>
        public byte Shots;

        /// <summary>The snack in the pouch plus one, 0 for none (story 075).</summary>
        public byte PouchCode;

        /// <summary>The weapon in hand plus one, 0 for none (story 076).</summary>
        public byte WeaponCode;

        /// <summary>Swings or shots left in the weapon in hand.</summary>
        public byte WeaponUses;

        /// <summary>How long the weapon or tank in hand has been held, in tenths of a second (story 099).</summary>
        public byte HandTenths;

        /// <summary>How long the weapon or tank in hand has been held, in seconds.</summary>
        public float HandSeconds => HandTenths * 0.1f;

        /// <summary>True while the monster rages (stories 086, 089).</summary>
        public bool Raging;

        /// <summary>True while the monster carries a Ferris wheel ticket (story 087).</summary>
        public bool HasTicket;

        /// <summary>True while the state shows a gauge filling: something pulled up, or a snack eaten.</summary>
        public bool Pulling => Action == (byte)MonsterAction.Eating
            || (Action == (byte)MonsterAction.Grabbing && (Grabbing != MonsterState.NoBuilding || GrabTankCode != 0));

        /// <summary>The weapon in hand, a <see cref="GroundItemKind"/>, or <see cref="MonsterState.NoItem"/>.</summary>
        public int Weapon
        {
            get => WeaponCode - 1;
            set => WeaponCode = (byte)Mathf.Clamp(value + 1, 0, byte.MaxValue);
        }

        /// <summary>The snack in the pouch, a <see cref="GroundItemKind"/>, or <see cref="MonsterState.NoItem"/>.</summary>
        public int Pouch
        {
            get => PouchCode - 1;
            set => PouchCode = (byte)Mathf.Clamp(value + 1, 0, byte.MaxValue);
        }

        /// <summary>The defence tank in hand, or <see cref="MonsterState.NoTank"/>.</summary>
        public int HeldTank
        {
            get => HeldTankCode - 1;
            set => HeldTankCode = (byte)Mathf.Clamp(value + 1, 0, byte.MaxValue);
        }

        /// <summary>The tank being pulled up, or <see cref="MonsterState.NoTank"/>.</summary>
        public int GrabTank
        {
            get => GrabTankCode - 1;
            set => GrabTankCode = (byte)Mathf.Clamp(value + 1, 0, byte.MaxValue);
        }

        public void NetworkSerialize<T>(BufferSerializer<T> serializer) where T : IReaderWriter
        {
            serializer.SerializeValue(ref HeldTankCode);
            serializer.SerializeValue(ref GrabTankCode);
            serializer.SerializeValue(ref Shots);
            serializer.SerializeValue(ref PouchCode);
            serializer.SerializeValue(ref WeaponCode);
            serializer.SerializeValue(ref WeaponUses);
            serializer.SerializeValue(ref HandTenths);
            serializer.SerializeValue(ref Raging);
            serializer.SerializeValue(ref HasTicket);
            serializer.SerializeValue(ref Position);
            serializer.SerializeValue(ref Facing);
            serializer.SerializeValue(ref Health);
            serializer.SerializeValue(ref DashCooldown);
            serializer.SerializeValue(ref GrabProgress);
            serializer.SerializeValue(ref Height);
            serializer.SerializeValue(ref Action);
            serializer.SerializeValue(ref Held);
            serializer.SerializeValue(ref Grabbing);
            serializer.SerializeValue(ref Dashing);
        }

        public static MonsterSnapshot From(MonsterState monster)
        {
            return new MonsterSnapshot
            {
                Position = monster.Position,
                Facing = monster.Facing,
                Health = monster.Health,
                DashCooldown = monster.DashCooldown,
                GrabProgress = monster.GrabProgress,
                Height = monster.Height,
                Action = (byte)monster.Action,
                Held = (short)monster.HeldBuilding,
                Grabbing = (short)monster.GrabTarget,
                Dashing = monster.IsDashing,
                HeldTank = monster.HeldTank,
                GrabTank = monster.GrabTank,
                Shots = (byte)Mathf.Clamp(monster.TankShots, 0, byte.MaxValue),
                Pouch = monster.Pouch,
                Weapon = monster.Weapon,
                WeaponUses = (byte)Mathf.Clamp(monster.WeaponUses, 0, byte.MaxValue),
                HandTenths = (byte)Mathf.Clamp(Mathf.RoundToInt(monster.HandSeconds * 10f), 0, byte.MaxValue),
                Raging = monster.Raging,
                HasTicket = monster.HasWheelTicket
            };
        }

        /// <summary>Blends continuous fields; discrete fields follow the newer snapshot.</summary>
        public static MonsterSnapshot Lerp(in MonsterSnapshot from, in MonsterSnapshot to, float t)
        {
            MonsterSnapshot result = to;
            result.Position = Vector2.Lerp(from.Position, to.Position, t);
            result.Facing = Vector2.Lerp(from.Facing, to.Facing, t);
            result.Height = Mathf.Lerp(from.Height, to.Height, t);
            if (to.Pulling)
            {
                // Story 117: a gauge fills between two states too. Drawn as it arrived it stood still on most frames,
                // and so did the building coming up with it.
                result.GrabProgress = Mathf.Lerp(CarriesOn(in from, in to) ? from.GrabProgress : 0f, to.GrabProgress, t);
            }

            return result;
        }

        /// <summary>
        /// Carries the newer snapshot on along the way it was going, for a moment past it: used when
        /// the next state is late, so a monster keeps moving instead of stopping dead and then jumping.
        /// </summary>
        /// <param name="t">How far past <paramref name="to"/>, in steps the size of the one between the two.</param>
        public static MonsterSnapshot Extrapolate(in MonsterSnapshot from, in MonsterSnapshot to, float t)
        {
            MonsterSnapshot result = to;
            result.Position = Vector2.LerpUnclamped(from.Position, to.Position, 1f + t);
            result.Height = Mathf.Max(0f, Mathf.LerpUnclamped(from.Height, to.Height, 1f + t));
            if (to.Pulling && CarriesOn(in from, in to))
            {
                result.GrabProgress = Mathf.Clamp01(Mathf.LerpUnclamped(from.GrabProgress, to.GrabProgress, 1f + t));
            }

            return result;
        }

        /// <summary>
        /// True when the newer state shows the pull the older one showed, further on. A gauge that stands lower is a
        /// pull begun again, and one on something else is another pull: both fill from empty.
        /// </summary>
        static bool CarriesOn(in MonsterSnapshot from, in MonsterSnapshot to)
        {
            return from.Pulling && from.Action == to.Action && from.Grabbing == to.Grabbing && from.GrabTankCode == to.GrabTankCode
                && to.GrabProgress >= from.GrabProgress;
        }
    }

    /// <summary>
    /// One defence tank packed for the wire (story 073): its position to two centimetres, its turns to a
    /// hundredth of a degree, its alert state. <see cref="Bytes"/> bytes.
    /// </summary>
    public struct TankSnapshot : INetworkSerializable
    {
        /// <summary>What one tank costs on the wire, in bytes.</summary>
        public const int Bytes = 15;

        /// <summary>The alert state's bits of <see cref="Alert"/>; the top bit says the tank is hidden (story 074).</summary>
        public const byte AlertMask = 0x7F;
        const byte HiddenBit = 0x80;

        /// <summary>A step of position, in metres.</summary>
        const float Step = 0.02f;

        /// <summary>How far from the middle of the world a tank can be told to be, in metres; one flung further is kept at it.</summary>
        public const float Reach = short.MaxValue * Step;

        /// <summary>A step of turn: a whole turn in 65536.</summary>
        const float TurnStep = 360f / 65536f;

        /// <summary>A jump this long between two states is a tank put back on its route, not one moving: it is not blended.</summary>
        const float TeleportDistance = 12f;

        public short X;
        public short Y;
        public short Z;
        public ushort Yaw;
        public ushort Pitch;
        public ushort Roll;
        public ushort TurretYaw;
        public byte Alert;

        public void NetworkSerialize<T>(BufferSerializer<T> serializer) where T : IReaderWriter
        {
            serializer.SerializeValue(ref X);
            serializer.SerializeValue(ref Y);
            serializer.SerializeValue(ref Z);
            serializer.SerializeValue(ref Yaw);
            serializer.SerializeValue(ref Pitch);
            serializer.SerializeValue(ref Roll);
            serializer.SerializeValue(ref TurretYaw);
            serializer.SerializeValue(ref Alert);
        }

        public static TankSnapshot From(in TankState state)
        {
            return new TankSnapshot
            {
                X = PackLength(state.Position.x),
                Y = PackLength(state.Position.y),
                Z = PackLength(state.Position.z),
                Yaw = PackTurn(state.Yaw),
                Pitch = PackTurn(state.Pitch),
                Roll = PackTurn(state.Roll),
                TurretYaw = PackTurn(state.TurretYaw),
                Alert = (byte)((state.Alert & AlertMask) | (state.Hidden ? HiddenBit : 0))
            };
        }

        public TankState ToState()
        {
            return new TankState
            {
                Position = new Vector3(X * Step, Y * Step, Z * Step),
                Yaw = Yaw * TurnStep,
                Pitch = Pitch * TurnStep,
                Roll = Roll * TurnStep,
                TurretYaw = TurretYaw * TurnStep,
                Alert = (byte)(Alert & AlertMask),
                Hidden = (Alert & HiddenBit) != 0
            };
        }

        /// <summary>Blends the pose the short way round; the alert state follows the newer. A tank put back on its route moves straight there.</summary>
        public static TankSnapshot Lerp(in TankSnapshot from, in TankSnapshot to, float t)
        {
            TankState a = from.ToState();
            TankState b = to.ToState();
            if ((b.Position - a.Position).sqrMagnitude > TeleportDistance * TeleportDistance)
            {
                return to;
            }

            var blended = new TankState
            {
                Position = Vector3.Lerp(a.Position, b.Position, t),
                Yaw = Mathf.LerpAngle(a.Yaw, b.Yaw, t),
                Pitch = Mathf.LerpAngle(a.Pitch, b.Pitch, t),
                Roll = Mathf.LerpAngle(a.Roll, b.Roll, t),
                TurretYaw = Mathf.LerpAngle(a.TurretYaw, b.TurretYaw, t),
                Alert = b.Alert,
                Hidden = b.Hidden
            };
            return From(in blended);
        }

        static short PackLength(float metres)
        {
            return (short)Mathf.Clamp(Mathf.RoundToInt(metres / Step), -short.MaxValue, short.MaxValue);
        }

        static ushort PackTurn(float degrees)
        {
            return (ushort)(Mathf.RoundToInt(Mathf.Repeat(degrees, 360f) / TurnStep) & 0xFFFF);
        }
    }

    /// <summary>Everything a client needs to draw the current moment.</summary>
    public struct Snapshot : INetworkSerializable
    {
        public uint Sequence;

        /// <summary>Seconds on the host's clock when this state was taken; clients draw states in this time.</summary>
        public float HostTime;
        public byte Phase;
        public float PhaseTimer;
        public sbyte Winner;
        public byte RematchVotes;
        public ushort AckInput;

        /// <summary>Seconds of the match the host has played with <see cref="AckInput"/> in hand, this state's step included.</summary>
        public float AckAge;

        /// <summary>How many monsters the game holds: 2 to <see cref="NetProtocol.MaxPlayers"/>. Only that many are sent.</summary>
        public byte Count;
        public MonsterSnapshot Monster0;
        public MonsterSnapshot Monster1;
        public MonsterSnapshot Monster2;
        public MonsterSnapshot Monster3;

        /// <summary>
        /// The Ferris wheel (story 078): its phase, where it touches the ground, the way it rolls (radians from
        /// +x), its rider or -1, and the metres it has rolled (it turns by these over its radius).
        /// </summary>
        public byte WheelPhaseCode;
        public Vector2 WheelPosition;
        public float WheelHeading;
        public sbyte WheelRider;
        public float WheelRolled;

        /// <summary>What the wheel can still take (story 122), from 0 (broken) to 255 (whole).</summary>
        public byte WheelDurability;

        /// <summary>That, from 0 to 1.</summary>
        public float WheelDurabilityShare => WheelDurability / (float)byte.MaxValue;

        public WheelPhase Wheel => (WheelPhase)WheelPhaseCode;

        /// <summary>
        /// The rising sea (story 084): whether this round has one, how many stages have begun, the dry circle,
        /// and where the water stops next (radius 0 while none is shown).
        /// </summary>
        public bool SeaActive;
        public byte SeaStage;
        public Vector2 SeaCenter;
        public float SeaRadius;
        public Vector2 SeaNextCenter;
        public float SeaNextRadius;

        /// <summary>True on dry ground as this state has it: always without a sea.</summary>
        public bool IsDry(Vector2 point)
        {
            return !SeaActive || (point - SeaCenter).sqrMagnitude <= SeaRadius * SeaRadius;
        }

        /// <summary>How many defence tanks follow (story 073): none outside a match with the defence, up to <see cref="GameSimulation.MaxTanks"/>.</summary>
        public byte TankCount;
        public TankSnapshot Tank0;
        public TankSnapshot Tank1;
        public TankSnapshot Tank2;
        public TankSnapshot Tank3;
        public TankSnapshot Tank4;
        public TankSnapshot Tank5;
        public TankSnapshot Tank6;
        public TankSnapshot Tank7;

        public MatchPhase MatchPhase => (MatchPhase)Phase;

        /// <summary>A tank. Fields, not an array, for the same reason as the monsters.</summary>
        public TankSnapshot Tank(int index)
        {
            switch (index)
            {
                case 0: return Tank0;
                case 1: return Tank1;
                case 2: return Tank2;
                case 3: return Tank3;
                case 4: return Tank4;
                case 5: return Tank5;
                case 6: return Tank6;
                default: return Tank7;
            }
        }

        /// <summary>Puts a tank.</summary>
        public void SetTank(int index, in TankSnapshot tank)
        {
            switch (index)
            {
                case 0: Tank0 = tank; break;
                case 1: Tank1 = tank; break;
                case 2: Tank2 = tank; break;
                case 3: Tank3 = tank; break;
                case 4: Tank4 = tank; break;
                case 5: Tank5 = tank; break;
                case 6: Tank6 = tank; break;
                default: Tank7 = tank; break;
            }
        }

        /// <summary>Puts into <paramref name="target"/> the tanks between two states, <paramref name="t"/> of the way.</summary>
        public static void BlendTanks(ref Snapshot target, in Snapshot from, in Snapshot to, float t)
        {
            target.TankCount = to.TankCount;
            for (int i = 0; i < to.TankCount; i++)
            {
                target.SetTank(i, i < from.TankCount ? TankSnapshot.Lerp(from.Tank(i), to.Tank(i), t) : to.Tank(i));
            }
        }

        /// <summary>
        /// The rolling wheel between two states (story 078): its place and its roll blended, so it rolls on
        /// smoothly between the states; its phase and rider from the newer.
        /// </summary>
        public static void BlendWheel(ref Snapshot target, in Snapshot from, in Snapshot to, float t)
        {
            target.WheelPhaseCode = to.WheelPhaseCode;
            target.WheelRider = to.WheelRider;
            target.WheelDurability = to.WheelDurability;
            if (from.WheelPhaseCode == to.WheelPhaseCode && (to.WheelPosition - from.WheelPosition).sqrMagnitude < WheelTeleportMetres * WheelTeleportMetres)
            {
                target.WheelPosition = Vector2.Lerp(from.WheelPosition, to.WheelPosition, t);
                target.WheelRolled = Mathf.Lerp(from.WheelRolled, to.WheelRolled, t);
                target.WheelHeading = Mathf.LerpAngle(from.WheelHeading * Mathf.Rad2Deg, to.WheelHeading * Mathf.Rad2Deg, t) * Mathf.Deg2Rad;
            }
            else
            {
                target.WheelPosition = to.WheelPosition;
                target.WheelRolled = to.WheelRolled;
                target.WheelHeading = to.WheelHeading;
            }
        }

        /// <summary>Farther than this between two states, the wheel jumped (back to its stand): it is not blended.</summary>
        const float WheelTeleportMetres = 12f;

        /// <summary>Puts into <paramref name="target"/> the tanks of <paramref name="source"/>.</summary>
        public static void CopyTanks(ref Snapshot target, in Snapshot source)
        {
            target.TankCount = source.TankCount;
            for (int i = 0; i < source.TankCount; i++)
            {
                target.SetTank(i, source.Tank(i));
            }
        }


        /// <summary>How many monsters to read from this state: its count, kept between 2 and <see cref="NetProtocol.MaxPlayers"/>.</summary>
        public int MonsterCount => Mathf.Clamp(Count, 2, NetProtocol.MaxPlayers);

        /// <summary>True when a monster holds or is pulling up this tank, as this state has it (story 074).</summary>
        public bool TankTaken(int tank)
        {
            for (int slot = 0; slot < MonsterCount; slot++)
            {
                MonsterSnapshot monster = Monster(slot);
                if (monster.HeldTank == tank || monster.GrabTank == tank)
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>True when a monster other than <paramref name="self"/> is pulling the building up, as this state has it (story 096).</summary>
        public bool BuildingPulledByAnother(int building, int self)
        {
            for (int slot = 0; slot < MonsterCount; slot++)
            {
                if (slot != self && Monster(slot).Grabbing == building)
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>A slot's monster. Fields, not an array, so a copy of a state is a copy and not a second name for it.</summary>
        public MonsterSnapshot Monster(int slot)
        {
            switch (slot)
            {
                case 0: return Monster0;
                case 1: return Monster1;
                case 2: return Monster2;
                default: return Monster3;
            }
        }

        /// <summary>Puts a slot's monster.</summary>
        public void SetMonster(int slot, in MonsterSnapshot monster)
        {
            switch (slot)
            {
                case 0: Monster0 = monster; break;
                case 1: Monster1 = monster; break;
                case 2: Monster2 = monster; break;
                default: Monster3 = monster; break;
            }
        }

        public void NetworkSerialize<T>(BufferSerializer<T> serializer) where T : IReaderWriter
        {
            serializer.SerializeValue(ref Sequence);
            serializer.SerializeValue(ref HostTime);
            serializer.SerializeValue(ref Phase);
            serializer.SerializeValue(ref PhaseTimer);
            serializer.SerializeValue(ref Winner);
            serializer.SerializeValue(ref RematchVotes);
            serializer.SerializeValue(ref AckInput);
            serializer.SerializeValue(ref AckAge);
            serializer.SerializeValue(ref Count);
            Monster0.NetworkSerialize(serializer);
            Monster1.NetworkSerialize(serializer);

            // A game of two costs what it always did; a state that claims more than four carries no more.
            if (Count >= 3)
            {
                Monster2.NetworkSerialize(serializer);
            }

            if (Count >= 4)
            {
                Monster3.NetworkSerialize(serializer);
            }

            serializer.SerializeValue(ref WheelPhaseCode);
            serializer.SerializeValue(ref WheelPosition);
            serializer.SerializeValue(ref WheelHeading);
            serializer.SerializeValue(ref WheelRider);
            serializer.SerializeValue(ref WheelRolled);
            serializer.SerializeValue(ref WheelDurability);
            serializer.SerializeValue(ref SeaActive);
            if (SeaActive)
            {
                serializer.SerializeValue(ref SeaStage);
                serializer.SerializeValue(ref SeaCenter);
                serializer.SerializeValue(ref SeaRadius);
                serializer.SerializeValue(ref SeaNextCenter);
                serializer.SerializeValue(ref SeaNextRadius);
            }

            // Only as many tanks as there are; a state that claims more than the most carries no more.
            serializer.SerializeValue(ref TankCount);
            int tanks = Mathf.Min(TankCount, GameSimulation.MaxTanks);
            for (int i = 0; i < tanks; i++)
            {
                TankSnapshot tank = Tank(i);
                tank.NetworkSerialize(serializer);
                SetTank(i, tank);
            }
        }

        /// <summary>Captures the simulation.</summary>
        public static Snapshot From(GameSimulation simulation, uint sequence, byte rematchVotes, ushort ackInput)
        {
            var snapshot = new Snapshot
            {
                Sequence = sequence,
                Phase = (byte)simulation.Phase,
                PhaseTimer = simulation.PhaseTimer,
                Winner = (sbyte)simulation.Winner,
                RematchVotes = rematchVotes,
                AckInput = ackInput,
                Count = (byte)simulation.PlayerCount
            };
            for (int slot = 0; slot < simulation.PlayerCount; slot++)
            {
                snapshot.SetMonster(slot, MonsterSnapshot.From(simulation.Monsters[slot]));
            }

            WheelState wheel = simulation.Wheel;
            snapshot.WheelPhaseCode = (byte)wheel.Phase;
            snapshot.WheelPosition = wheel.Position;
            snapshot.WheelHeading = Mathf.Atan2(wheel.Heading.y, wheel.Heading.x);
            snapshot.WheelRider = (sbyte)wheel.Rider;
            snapshot.WheelRolled = wheel.Rolled;
            snapshot.WheelDurability = WheelState.DurabilityByte(wheel.Durability, simulation.Config.WheelDurability);
            SeaState sea = simulation.Sea;
            snapshot.SeaActive = sea.Active;
            if (sea.Active)
            {
                snapshot.SeaStage = (byte)Mathf.Clamp(sea.Stage, 0, byte.MaxValue);
                snapshot.SeaCenter = sea.Center;
                snapshot.SeaRadius = sea.Radius;
                snapshot.SeaNextCenter = sea.NextCenter;
                snapshot.SeaNextRadius = sea.NextShown ? sea.NextRadius : 0f;
            }

            snapshot.TankCount = (byte)simulation.TankCount;
            for (int i = 0; i < simulation.TankCount; i++)
            {
                TankState tank = simulation.Tank(i);
                snapshot.SetTank(i, TankSnapshot.From(in tank));
            }

            return snapshot;
        }
    }
}
