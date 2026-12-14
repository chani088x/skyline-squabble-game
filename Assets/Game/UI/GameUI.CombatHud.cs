using SkylineSquabble.App;
using SkylineSquabble.Gameplay;
using SkylineSquabble.Input;
using SkylineSquabble.Networking;
using SkylineSquabble.Presentation;
using UnityEngine;
using UnityEngine.UI;

namespace SkylineSquabble.UI
{
    /// <summary>The third-person combat overlay: the crosshair, the pull's ring and the hand item's time.</summary>
    public sealed partial class GameUI
    {
        /// <summary>The hand item's time ring on its disc (story 099); where it sits is <see cref="HudBottomRow"/>'s.</summary>
        const float HandRingSize = 54f;

        static readonly Color CrosshairIdle = new Color(1f, 1f, 1f, 0.9f);
        static readonly Color CrosshairOnFoe = new Color32(0xFF, 0x6A, 0x55, 0xFF);

        Sprite _circle;
        Sprite _outlinedDot;
        Image _crosshair;
        Image _grabRing;
        Image _grabTrack;
        Image _handRing;
        Image _handTrack;
        Image _handDisc;
        System.Func<int, bool> _isStanding;

        // The tank searches of the grab, made once: they read the state last drawn, put here just before each search.
        Snapshot _offerDrawn;
        System.Func<int, TankState> _tankAt;
        System.Func<int, bool> _tankTaken;

        // What the pouch and the hand's count say now: their words are made only when these change.
        int _pouchShown;
        string _pouchFormat;
        int _handShown;
        string _handFormat;

        /// <summary>Whether the local monster rages as last drawn: a tower is only marked then (stories 081, 083, 089).</summary>
        bool _raging;

        void BuildCombatHud()
        {
            // A building someone else has begun to pull up is theirs, and is not marked (story 096).
            _isStanding = index => View.IsStanding(index) && GrabTargeting.CanLift(View.Layout[index].Size, _raging) && !View.DrawnFrame.BuildingPulledByAnother(index, View.LocalSlot);
            _tankAt = index => _offerDrawn.Tank(index).ToState();
            _tankTaken = index => _offerDrawn.TankTaken(index);

            Sprite ringSprite = CreateDiscSprite(256, 0.8f);
            _grabTrack = CreateIcon(_hud.transform, "Hud_GrabTrack", ringSprite, Center, Vector2.zero, new Vector2(120f, 120f), new Color(StickerInk.r, StickerInk.g, StickerInk.b, 0.7f));
            _grabTrack.gameObject.SetActive(false);

            _grabRing = CreateIcon(_hud.transform, "Hud_GrabRing", ringSprite, Center, Vector2.zero, new Vector2(120f, 120f), BrightYellow);
            _grabRing.type = Image.Type.Filled;
            _grabRing.fillMethod = Image.FillMethod.Radial360;
            _grabRing.fillOrigin = (int)Image.Origin360.Top;
            _grabRing.fillClockwise = true;
            _grabRing.gameObject.SetActive(false);

            // The time left on the weapon or tank in hand (story 099): a ring beside its plate that empties.
            // A cream sticker disc with a navy track, and the yellow time on it.
            Vector2 handAt = HudBottomRow.HandRingPlace;
            var handSize = new Vector2(HandRingSize, HandRingSize);
            Sprite thickRing = CreateDiscSprite(128, 0.56f);
            _handDisc = CreateIcon(_hud.transform, "Hud_HandTimeDisc", _outlinedDot, new Vector2(0f, 0f), handAt, new Vector2(HudBottomRow.HandDiscSize, HudBottomRow.HandDiscSize), StickerCream);
            _handDisc.gameObject.SetActive(false);
            _handTrack = CreateIcon(_hud.transform, "Hud_HandTimeTrack", thickRing, new Vector2(0f, 0f), handAt, handSize, new Color(StickerInk.r, StickerInk.g, StickerInk.b, 0.35f));
            _handTrack.gameObject.SetActive(false);
            _handRing = CreateIcon(_hud.transform, "Hud_HandTime", thickRing, new Vector2(0f, 0f), handAt, handSize, BrightYellow);
            _handRing.type = Image.Type.Filled;
            _handRing.fillMethod = Image.FillMethod.Radial360;
            _handRing.fillOrigin = (int)Image.Origin360.Top;
            _handRing.fillClockwise = false;
            _handRing.gameObject.SetActive(false);

            _crosshair = CreateIcon(_hud.transform, "Hud_Crosshair", _outlinedDot, Center, Vector2.zero, new Vector2(22f, 22f), CrosshairIdle);

            // No map, no tag over the opponent and no warning of a building on its way (story 103): the city and the
            // sky are looked at instead.
        }

        /// <summary>
        /// The opponent the crosshair turns red on: the nearest standing; with nobody standing, the next seat.
        /// </summary>
        int FoeSlot(in Snapshot snapshot)
        {
            int nearest = View.FoeSlot;
            int count = snapshot.MonsterCount;
            return nearest >= 0 && nearest < count && nearest != View.LocalSlot ? nearest : (View.LocalSlot + 1) % count;
        }

        void UpdateCombatHud(in Snapshot snapshot)
        {
            SetActive(_crosshair.gameObject, !_watching);
            if (_watching)
            {
                PutControlsAway();
                return;
            }

            int localSlot = View.LocalSlot;
            int foeSlot = FoeSlot(in snapshot);
            MonsterSnapshot me = snapshot.Monster(localSlot);
            MonsterSnapshot foe = snapshot.Monster(foeSlot);
            Vector2 selfPosition = View.LocalMonsterPosition;
            UpdateOffer(me, foe, selfPosition);
            _crosshair.color = (Flow.LocalInput.LastAim - foe.Position).magnitude < 4f ? CrosshairOnFoe : CrosshairIdle;
        }

        /// <summary>
        /// Watching another monster (story 114): nothing is offered to the local monster, which is down, and nothing of
        /// its hands, pouch or ticket is shown.
        /// </summary>
        void PutControlsAway()
        {
            Offered = OfferedAction.None;
            OfferedBuilding = -1;
            OfferedTank = -1;
            _inReach.Clear();
            View.MarkBuildings(_inReach, -1);
            Flow.Defence?.MarkTarget(-1);
            BoardOffered = false;
            Flow.LocalInput.BoardOffered = false;
            SetActive(_grabRing.gameObject, false);
            SetActive(_grabTrack.gameObject, false);
            SetActive(_ticketPlate.gameObject, false);
            SetActive(WheelGauge, false);
            SetActive(_tankShotsPlate.gameObject, false);
            SetActive(_tankShotsLabel.gameObject, false);
            SetActive(_handDisc.gameObject, false);
            SetActive(_handTrack.gameObject, false);
            SetActive(_handRing.gameObject, false);
        }

        /// <summary>What a press of the action key would do at this moment.</summary>
        public enum OfferedAction
        {
            None,
            Grab,
            Throw,
            Pulling,

            /// <summary>A defence tank in hand fires (story 074); so does a water gun (story 076).</summary>
            Shoot,

            /// <summary>The toy hammer in hand swings (story 076).</summary>
            Swing
        }

        /// <summary>
        /// What the action key would do right now. The HUD does not spell it out (story 034): the
        /// building that would come up is lit in the world, and a pull in progress is the ring round
        /// the crosshair. Kept readable here for tests.
        /// </summary>
        public OfferedAction Offered { get; private set; }

        /// <summary>True while the board key would get the local monster on the Ferris wheel (story 089). For tests.</summary>
        public bool BoardOffered { get; private set; }

        /// <summary>The building that would be pulled up, or -1. For tests.</summary>
        public int OfferedBuilding { get; private set; } = -1;

        /// <summary>The defence tank that would be pulled up, or -1 (story 074). For tests.</summary>
        public int OfferedTank { get; private set; } = -1;

        readonly System.Collections.Generic.List<int> _inReach = new System.Collections.Generic.List<int>(8);

        /// <summary>How many buildings are outlined as within reach, the grab target included. For tests.</summary>
        public int BuildingsInReach => _inReach.Count;

        void UpdateOffer(in MonsterSnapshot me, in MonsterSnapshot foe, Vector2 selfPosition)
        {
            var offered = OfferedAction.None;
            int highlight = -1;
            _inReach.Clear();
            GameConfig config = Flow.Config;
            _raging = me.Raging;
            bool grabbing = me.Grabbing != MonsterState.NoBuilding || me.GrabTank != MonsterState.NoTank || me.Action == (byte)MonsterAction.Eating;
            int tankOffered = -1;
            SetActive(_grabRing.gameObject, grabbing);
            SetActive(_grabTrack.gameObject, grabbing);
            if (grabbing)
            {
                _grabRing.fillAmount = me.GrabProgress;
                offered = OfferedAction.Pulling;
            }
            else if (_snapshotFighting)
            {
                if (me.Held != MonsterState.NoBuilding)
                {
                    offered = OfferedAction.Throw;
                }
                else if (me.HeldTank != MonsterState.NoTank)
                {
                    offered = OfferedAction.Shoot;
                }
                else if (me.Weapon != MonsterState.NoItem)
                {
                    offered = me.Weapon == (int)GroundItemKind.Hammer ? OfferedAction.Swing : OfferedAction.Shoot;
                }
                else if (me.Action == (byte)MonsterAction.Free)
                {
                    // Everything a grab could take from here is outlined (story 036); the one it would take is lit.
                    // The one it would take is the one the crosshair is on (story 096).
                    GrabTargeting.FindAllInReach(selfPosition, config.MonsterRadius + config.GrabReach, View.Layout, config, _isStanding, _inReach);
                    // A defence tank the aim is nearer than the building would come up instead (story 074). The
                    // choice is the rules' own (PullRules), so what is lit is what the key takes.
                    _offerDrawn = View.DrawnFrame;
                    PullRules.Choose(selfPosition, Flow.LocalInput.LastAim, PullRules.AimSlack(config, Flow.LocalInput.AimLeeway), View.Layout, config, _isStanding,
                        _offerDrawn.TankCount, _tankAt, _tankTaken, out int building, out tankOffered);

                    // The action key never slaps (story 097): that has its own key.
                    if (building >= 0 || tankOffered >= 0)
                    {
                        offered = OfferedAction.Grab;
                        highlight = building;
                    }
                }
            }

            View.MarkBuildings(_inReach, highlight);
            Offered = offered;
            OfferedBuilding = highlight;
            OfferedTank = offered == OfferedAction.Grab ? tankOffered : -1;

            // A tank the grab would take is lit like a building (story 096); with anything in hand, tanks are not aimed at.
            Flow.Defence?.MarkTarget(OfferedTank);
            Flow.LocalInput.AimAtTanks = me.HeldTank == MonsterState.NoTank && me.Held == MonsterState.NoBuilding && me.Weapon == MonsterState.NoItem;

            // The Ferris wheel ticket carried (story 087).
            SetActive(_ticketPlate.gameObject, _snapshotFighting && me.HasTicket);

            // On the wheel, what it can still take stands where the ticket was (story 122).
            bool riding = _snapshotFighting && View.HasSnapshot && View.Latest.Wheel == WheelPhase.Ridden && View.Latest.WheelRider == View.LocalSlot;
            SetActive(WheelGauge, riding);
            if (riding)
            {
                SetBar(_wheelFill, View.Latest.WheelDurabilityShare, false);
            }

            // With it, beside the wheel on its stand, the board key gets on (story 089); on the on-screen controller
            // the action button does.
            BoardOffered = _snapshotFighting && me.HasTicket && me.Health > 0f && View.HasSnapshot
                && View.Latest.Wheel == WheelPhase.OnStand
                && WheelState.InBoardingReach(selfPosition, WheelState.HomeOf(config), WheelState.PlaneOf(config), config);
            Flow.LocalInput.BoardOffered = BoardOffered;

            // What is left in the hand: a tank's shells, or a weapon's swings or shots (story 076).
            bool shells = _snapshotFighting && (me.HeldTank != MonsterState.NoTank || me.Weapon != MonsterState.NoItem);
            SetActive(_tankShotsPlate.gameObject, shells);
            SetActive(_tankShotsLabel.gameObject, shells);
            SetActive(_handDisc.gameObject, shells);
            SetActive(_handTrack.gameObject, shells);
            SetActive(_handRing.gameObject, shells);
            if (shells)
            {
                _handRing.fillAmount = HandTimeLeft(View.LocalHandSeconds, Flow.Config.HandItemSeconds);
                bool tankInHand = me.HeldTank != MonsterState.NoTank;
                int left = tankInHand ? me.Shots : me.WeaponUses;
                string format = tankInHand ? Strings.TankShotsFormat
                    : me.Weapon == (int)GroundItemKind.Hammer ? Strings.HammerUsesFormat
                    : Strings.WaterShotsFormat;
                if (left != _handShown || format != _handFormat)
                {
                    _handShown = left;
                    _handFormat = format;
                    _tankShotsLabel.text = string.Format(format, left);
                }
            }
        }

        /// <summary>The share of a hand item's time still left, 1 when just taken and 0 when it is gone (story 099).</summary>
        public static float HandTimeLeft(float heldSeconds, float itemSeconds)
        {
            return itemSeconds > 0f ? Mathf.Clamp01(1f - (heldSeconds / itemSeconds)) : 0f;
        }

        /// <summary>True while the time ring of the weapon or tank in hand shows. For tests.</summary>
        public bool HandTimeShown => _handRing != null && _handRing.gameObject.activeSelf;

        /// <summary>How full the time ring of the weapon or tank in hand is, 0 to 1. For tests.</summary>
        public float HandTimeFill => _handRing != null ? _handRing.fillAmount : 0f;

        /// <summary>
        /// Seconds until the sea next begins to rise (story 084): only while that rise's circle is shown and the
        /// water is not rising now; zero otherwise.
        /// </summary>
        static float SecondsToSeaRise(in Snapshot snapshot, GameConfig config)
        {
            SeaStage[] stages = config.SeaStages;
            if (!snapshot.SeaActive || snapshot.SeaNextRadius <= 0f || stages == null || snapshot.SeaStage >= stages.Length)
            {
                return 0f;
            }

            if (snapshot.SeaStage > 0)
            {
                SeaStage current = stages[snapshot.SeaStage - 1];
                if (snapshot.PhaseTimer > current.StartsAt - current.Seconds)
                {
                    return 0f;
                }
            }

            return Mathf.Max(0f, snapshot.PhaseTimer - stages[snapshot.SeaStage].StartsAt);
        }

        /// <summary>
        /// The sea plate's words (story 103): the sea is coming, and the seconds until it next rises, only while that
        /// rise's circle is shown and the water is still; empty otherwise.
        /// </summary>
        public static string SeaRiseLabel(in Snapshot snapshot, GameConfig config)
        {
            float rise = SecondsToSeaRise(in snapshot, config);
            return rise > 0f ? SeaRiseWords(Mathf.CeilToInt(rise)) : string.Empty;
        }

        /// <summary>The sea plate's words for this many whole seconds to the rise.</summary>
        static string SeaRiseWords(int seconds)
        {
            return string.Format(Strings.SeaRisingFormat, seconds);
        }

        /// <summary>True while the HUD shows what the Ferris wheel under the player can still take (story 122). For tests.</summary>
        public bool WheelGaugeShown => _wheelFill != null && WheelGauge.activeInHierarchy;

        /// <summary>How full that gauge is drawn, from 0 to 1. For tests.</summary>
        public float WheelGaugeFill => WheelGaugeShown && _wheelFill.enabled ? _wheelFill.rectTransform.anchorMax.x : 0f;

        /// <summary>True while the HUD shows the Ferris wheel ticket. For tests.</summary>
        public bool TicketShown => _ticketPlate != null && _ticketPlate.gameObject.activeInHierarchy;

        /// <summary>The words the HUD shows until the sea next rises, or none. For tests.</summary>
        public string SeaRiseText => _seaPlate != null && _seaPlate.gameObject.activeSelf ? _seaLabel.text : string.Empty;

        /// <summary>
        /// False only for the scripted tests, whose windows play side by side without the focus: the cursor then
        /// locks during play whatever has the focus.
        /// </summary>
        public static bool CursorFollowsFocus { get; set; } = true;

        /// <summary>
        /// Whether the cursor is locked to the game: during play, not with the on-screen controller (its pointer has
        /// buttons to press), and only while the game has the focus. Something that takes the focus (a Windows
        /// question, another window) gets a free cursor, and the lock comes back with the focus (2026-12-02: the
        /// cursor showed and the controls stopped until then). Whether the system's cursor shows while it is free
        /// is <see cref="GameCursor"/>'s, which draws the game's own in its place (story 129).
        /// </summary>
        public static bool CursorLocks(bool playing, bool touch, bool focused, bool followFocus)
        {
            return playing && !touch && (focused || !followFocus);
        }

        void UpdateCursor(bool playing)
        {
            playing = CursorLocks(playing, TouchActive, Application.isFocused, CursorFollowsFocus);
            CursorLockMode wanted = playing ? CursorLockMode.Locked : CursorLockMode.None;
            if (Cursor.lockState != wanted)
            {
                if (playing)
                {
                    Flow.LocalInput.IgnoreMouseWhileCursorLocks();
                }

                Cursor.lockState = wanted;
            }
        }

        /// <summary>A smooth disc, or a ring when innerFraction is above zero.</summary>
        static Sprite CreateDiscSprite(int size, float innerFraction)
        {
            var pixels = new Color32[size * size];
            float outer = size * 0.5f;
            float inner = outer * innerFraction;
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float distance = Mathf.Sqrt(Sqr(x + 0.5f - outer) + Sqr(y + 0.5f - outer));
                    float alpha = Mathf.Clamp01(outer - distance);
                    if (innerFraction > 0f)
                    {
                        alpha *= Mathf.Clamp01(distance - inner);
                    }

                    pixels[(y * size) + x] = new Color32(255, 255, 255, (byte)(alpha * 255f));
                }
            }

            return BuildSprite(size, pixels);
        }

        /// <summary>A white dot with a dark edge. Tinting recolours the dot and leaves the edge dark.</summary>
        static Sprite CreateOutlinedDotSprite(int size)
        {
            var pixels = new Color32[size * size];
            float outer = size * 0.5f;
            float inner = outer * 0.66f;
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float distance = Mathf.Sqrt(Sqr(x + 0.5f - outer) + Sqr(y + 0.5f - outer));
                    Color color = Color.Lerp(StickerInk, Color.white, Mathf.Clamp01(inner - distance + 0.5f));
                    color.a = Mathf.Clamp01(outer - distance);
                    pixels[(y * size) + x] = color;
                }
            }

            return BuildSprite(size, pixels);
        }

        /// <summary>The player's arrow on the map, with a dark edge.</summary>
        static Sprite CreateArrowSprite(int size)
        {
            const int Samples = 4;
            var pixels = new Color32[size * size];
            float sampleCount = Samples * Samples;
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    int edgeHits = 0;
                    int fillHits = 0;
                    for (int sy = 0; sy < Samples; sy++)
                    {
                        for (int sx = 0; sx < Samples; sx++)
                        {
                            var point = new Vector2(((x + ((sx + 0.5f) / Samples)) / size * 2f) - 1f, ((y + ((sy + 0.5f) / Samples)) / size * 2f) - 1f);
                            edgeHits += IsInsideArrow(point) ? 1 : 0;
                            fillHits += IsInsideArrow(point / 0.62f) ? 1 : 0;
                        }
                    }

                    Color color = Color.Lerp(StickerInk, StickerYellowFace, edgeHits > 0 ? fillHits / (float)edgeHits : 0f);
                    color.a = edgeHits / sampleCount;
                    pixels[(y * size) + x] = color;
                }
            }

            return BuildSprite(size, pixels);
        }

        static bool IsInsideArrow(Vector2 point)
        {
            var tip = new Vector2(0f, 0.92f);
            var right = new Vector2(0.74f, -0.82f);
            var notch = new Vector2(0f, -0.42f);
            var left = new Vector2(-0.74f, -0.82f);
            return IsInsideTriangle(point, tip, right, notch) || IsInsideTriangle(point, tip, notch, left);
        }

        static bool IsInsideTriangle(Vector2 point, Vector2 a, Vector2 b, Vector2 c)
        {
            float first = Cross(b - a, point - a);
            float second = Cross(c - b, point - b);
            float third = Cross(a - c, point - c);
            return (first <= 0f && second <= 0f && third <= 0f) || (first >= 0f && second >= 0f && third >= 0f);
        }

        static float Cross(Vector2 a, Vector2 b)
        {
            return (a.x * b.y) - (a.y * b.x);
        }

        static float Sqr(float value)
        {
            return value * value;
        }

        /// <summary>Makes a sprite with mip levels, so it stays clean when drawn much smaller than its texture.</summary>
        static Sprite BuildSprite(int size, Color32[] pixels)
        {
            var texture = new Texture2D(size, size, TextureFormat.RGBA32, true)
            {
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Trilinear
            };
            texture.SetPixels32(pixels);
            texture.Apply(true, true);
            return Sprite.Create(texture, new Rect(0f, 0f, size, size), new Vector2(0.5f, 0.5f), 100f, 0u, SpriteMeshType.FullRect);
        }
    }
}
