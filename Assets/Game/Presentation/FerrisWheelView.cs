using SkylineSquabble.Gameplay;
using SkylineSquabble.Networking;
using UnityEngine;

namespace SkylineSquabble.Presentation
{
    /// <summary>
    /// Draws the Ferris wheel off its stand (story 078), on the host and on clients alike, from the drawn
    /// state: ridden or rolling alone it stands on the ground where the rules have it, turned the way it rolls
    /// and turned over by the metres it has rolled; gone, it is not drawn; on its stand the city turns it
    /// slowly as before. Its boarding, breaking, sinking and return come with a burst and a sound.
    /// </summary>
    public sealed class FerrisWheelView : MonoBehaviour
    {
        public GameView View;
        public AudioDirector Audio;
        public ParticleFx Particles;

        [Tooltip("How high the axle of a rolling wheel is: its radius and its cabins, so the cabins skim the road.")]
        public float RollingAxleHeight = 20.4f;

        [Tooltip("The radius it turns over by as it rolls (its rim's).")]
        public float RollRadius = 18f;

        WheelPhase _shown = WheelPhase.OnStand;
        bool _subscribed;

        // While the player at this screen holds a ticket the wheel on its stand glows and pulses, to say it can be
        // ridden (stories 084, 087, 089).
        static readonly int GlowId = Shader.PropertyToID("_Glow");
        static readonly int OutlineWidthId = Shader.PropertyToID("_OutlineWidth");
        static readonly int OutlineColorId = Shader.PropertyToID("_OutlineColor");
        static readonly Color OpenGlow = new Color(0.45f, 0.3f, 0.12f, 1f);
        static readonly Color OpenOutline = new Color(1f, 0.8f, 0.3f, 1f);
        const float OpenOutlinePixels = 5f;
        const float PulseSpeed = 4f;
        MaterialPropertyBlock _glowBlock;
        Renderer _wheelRenderer;
        bool _glowing;

        /// <summary>True while the wheel glows as open to the player at this screen. For tests.</summary>
        public bool Glowing => _glowing;

        /// <summary>The phase drawn now. For tests.</summary>
        public WheelPhase Shown => _shown;

        void LateUpdate()
        {
            if (!_subscribed && View != null)
            {
                View.EventRaised += OnEvent;
                View.MapChanged += OnMapChanged;
                _subscribed = true;
            }

            CityRuntime city = View != null ? View.City : null;
            Transform wheel = city != null ? city.WheelTransform : null;
            if (wheel == null)
            {
                return;
            }

            WheelPhase phase = View.InSession && View.HasSnapshot ? View.DrawnFrame.Wheel : WheelPhase.OnStand;
            // Lit for the player at this screen while it holds a ticket (story 087).
            bool open = View.InSession && View.HasSnapshot && View.LocalSlot >= 0 && View.Latest.Monster(View.LocalSlot).HasTicket;
            ShowOpen(wheel, phase == WheelPhase.OnStand && open);
            if (phase != _shown)
            {
                if (phase == WheelPhase.OnStand)
                {
                    wheel.position = city.WheelStandPosition;
                    wheel.rotation = Quaternion.identity;
                }

                wheel.gameObject.SetActive(phase != WheelPhase.Gone);
                city.WheelHeld = phase != WheelPhase.OnStand;
                _shown = phase;
            }

            if (phase != WheelPhase.Ridden && phase != WheelPhase.Rolling)
            {
                return;
            }

            Snapshot drawn = View.DrawnFrame;
            var heading = new Vector3(Mathf.Cos(drawn.WheelHeading), 0f, Mathf.Sin(drawn.WheelHeading));
            float rolledDegrees = RollRadius > 0f ? drawn.WheelRolled / RollRadius * Mathf.Rad2Deg : 0f;
            wheel.position = new Vector3(drawn.WheelPosition.x, RollingAxleHeight, drawn.WheelPosition.y);
            wheel.rotation = Quaternion.LookRotation(heading, Vector3.up) * Quaternion.Euler(rolledDegrees, 0f, 0f);
        }

        void ShowOpen(Transform wheel, bool open)
        {
            if (_wheelRenderer == null || _wheelRenderer.transform != wheel)
            {
                _wheelRenderer = wheel.GetComponent<Renderer>();
            }

            if (_wheelRenderer == null || (!open && !_glowing))
            {
                return;
            }

            _glowing = open;
            if (!open)
            {
                _wheelRenderer.SetPropertyBlock(null);
                return;
            }

            float pulse = 0.6f + (0.4f * Mathf.Sin(Time.time * PulseSpeed));
            _glowBlock ??= new MaterialPropertyBlock();
            _glowBlock.SetColor(GlowId, OpenGlow * pulse);
            _glowBlock.SetFloat(OutlineWidthId, OpenOutlinePixels);
            _glowBlock.SetColor(OutlineColorId, OpenOutline);
            _wheelRenderer.SetPropertyBlock(_glowBlock);
        }

        void OnDestroy()
        {
            if (_subscribed && View != null)
            {
                View.EventRaised -= OnEvent;
                View.MapChanged -= OnMapChanged;
            }
        }

        /// <summary>The map came or went (story 118): a new map's wheel stands on its stand, unlit.</summary>
        void OnMapChanged()
        {
            _shown = WheelPhase.OnStand;
            _glowing = false;
            _wheelRenderer = null;
        }

        void OnEvent(SimEvent simEvent)
        {
            var at = new Vector3(simEvent.A.x, 0f, simEvent.A.y);
            switch (simEvent.Kind)
            {
                case SimEventKind.WheelBoarded:
                    Particles?.Sparkle(at + (Vector3.up * 20f), 14f);
                    Audio?.PlayAt(AudioDirector.Cue.Go, at + (Vector3.up * 10f));
                    break;

                case SimEventKind.WheelBroken:
                    Particles?.Impact(at, 4);
                    Particles?.Smoke(at + (Vector3.up * 8f), 20, 6f);
                    Audio?.PlayAt(AudioDirector.Cue.ImpactLarge, at + (Vector3.up * 6f));
                    Audio?.PlayAt(AudioDirector.Cue.Crumble, at + (Vector3.up * 6f));
                    break;

                case SimEventKind.WheelSunk:
                    Particles?.Splash(at, 6f);
                    Audio?.PlayAt(AudioDirector.Cue.Splash, at + Vector3.up);
                    break;

                case SimEventKind.WheelRestored:
                    Particles?.Sparkle(at + (Vector3.up * 20f), 16f);
                    Audio?.PlayAt(AudioDirector.Cue.Regrow, at + (Vector3.up * 10f));
                    break;
            }
        }
    }
}
