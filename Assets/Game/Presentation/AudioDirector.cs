using System;
using System.Collections.Generic;
using UnityEngine;

namespace SkylineSquabble.Presentation
{
    /// <summary>
    /// Plays every sound in the game. Recorded effects come from the <see cref="SoundBank"/>; the music,
    /// the jingles and any cue the bank does not cover are synthesised at startup.
    /// </summary>
    public sealed class AudioDirector : MonoBehaviour
    {
        /// <summary>Named sounds the game can play.</summary>
        public enum Cue
        {
            Grab,
            Lift,
            Throw,
            ImpactSmall,
            ImpactLarge,
            Crumble,
            Regrow,
            Hit,
            Slap,
            Dash,
            Tick,
            Go,
            Win,
            Lose,
            Draw,
            Click,
            Footstep,
            CarKick,
            GrabCancel,
            UiHover,
            UiBack,
            UiToggle,
            UiOpen,
            UiClose,
            UiError,
            Jump,
            Land,
            TankFire,
            ShellHit,
            TankAlert,

            /// <summary>A toy hammer landing on a monster: a squeaky "boing" (story 076).</summary>
            Bonk,

            /// <summary>A water gun firing.</summary>
            Squirt,

            /// <summary>A water shot landing.</summary>
            Splash,

            /// <summary>The bubble round a thing on the ground bursting as it is picked up (story 091).</summary>
            BubblePop
        }

        /// <summary>What the music should suit.</summary>
        public enum MusicMood
        {
            Menu,
            Battle,
            Result
        }

        /// <summary>The recorded sound effects and music.</summary>
        public SoundBank Bank;

        const int SampleRate = 44100;
        const int VoiceCount = 8;
        const float MusicVolume = 0.16f;
        const float MusicFadeSeconds = 1.1f;
        const int SpatialVoiceCount = 10;
        const float SpatialNear = 30f;
        const float SpatialFar = 380f;
        const float GrabRumbleVolume = 0.9f;
        const float Tau = Mathf.PI * 2f;

        readonly Dictionary<Cue, AudioClip> _clips = new Dictionary<Cue, AudioClip>();
        readonly Dictionary<Cue, int> _played = new Dictionary<Cue, int>();
        readonly AudioSource[] _voices = new AudioSource[VoiceCount];
        readonly System.Random _noise = new System.Random(77);
        readonly AudioSource[] _spatial = new AudioSource[SpatialVoiceCount];
        readonly AudioSource[] _rumbles = new AudioSource[SkylineSquabble.Networking.NetProtocol.MaxPlayers];
        readonly Dictionary<Cue, Vector3> _lastPosition = new Dictionary<Cue, Vector3>();
        readonly List<AudioSource> _waterEmitters = new List<AudioSource>();
        int _nextVoice;
        int _nextSpatial;
        readonly AudioSource[] _musicSources = new AudioSource[2];
        AudioClip _synthMusic;
        int _activeMusic;
        float _musicFull = MusicVolume;
        float _musicLevel = 1f;
        float _musicDuck = 1f;
        int _musicVariation = -1;
        bool _musicStarted;

        /// <summary>What the current music was chosen for.</summary>
        public MusicMood Mood { get; private set; }

        /// <summary>The name of the track that is playing.</summary>
        public string MusicTrack => _musicSources[_activeMusic].clip.name;

        /// <summary>True when the track that is playing is a recording rather than the synthesised loop.</summary>
        public bool MusicIsRecorded => _musicSources[_activeMusic].clip != _synthMusic;

        /// <summary>True while the current track is audible and running.</summary>
        public bool MusicIsPlaying => _musicSources[_activeMusic].isPlaying;

        /// <summary>The music setting, 0 to 1.</summary>
        public float MusicLevel => _musicLevel;

        /// <summary>The volume the current track is heading for.</summary>
        public float MusicTargetVolume => _musicFull * _musicLevel * _musicDuck;

        /// <summary>The volume the current track has right now.</summary>
        public float MusicVolumeNow => _musicSources[_activeMusic].volume;
        AudioClip _noiseLoop;

        /// <summary>How many sounds have been played at a place in the world.</summary>
        public int SpatialPlayCount { get; private set; }

        /// <summary>The loudest the music gets, for comparing other sounds with it.</summary>
        public float MusicFullVolume => _musicFull;

        /// <summary>How many looping water sounds exist in the world.</summary>
        public int WaterEmitterCount => _waterEmitters.Count;

        void Awake()
        {
            for (int i = 0; i < _voices.Length; i++)
            {
                _voices[i] = gameObject.AddComponent<AudioSource>();
                _voices[i].playOnAwake = false;
            }

            // Pulling a building up: "d-d-d-d" for as long as it takes, then a pop as it comes free (story 031).
            _clips[Cue.Grab] = FromSamples("grab-rumble", SoundSynth.GrabRumble(SampleRate));
            _clips[Cue.Lift] = FromSamples("lift-pop", SoundSynth.Pop(SampleRate));
            _clips[Cue.Throw] = Whoosh("throw", 0.32f, 0.5f);
            _clips[Cue.ImpactSmall] = Impact("impact-small", 0.32f, 130f, 42f, 0.75f);
            _clips[Cue.ImpactLarge] = Impact("impact-large", 0.62f, 95f, 26f, 1f);
            _clips[Cue.Crumble] = Crumble("crumble", 0.38f);
            _clips[Cue.Regrow] = Sweep("regrow", 0.14f, 420f, 1250f, 0.35f);
            _clips[Cue.Hit] = Boing("hit", 0.32f);
            _clips[Cue.Slap] = Slap("slap", 0.09f);
            _clips[Cue.Dash] = Whoosh("dash", 0.18f, 0.35f);
            _clips[Cue.Tick] = Notes("tick", new[] { 659.25f }, 0.11f, 0.45f);
            _clips[Cue.Go] = Notes("go", new[] { 659.25f, 987.77f }, 0.14f, 0.55f);
            _clips[Cue.Win] = Notes("win", new[] { 523.25f, 659.25f, 783.99f, 1046.5f }, 0.17f, 0.55f);
            _clips[Cue.Lose] = Notes("lose", new[] { 523.25f, 440f, 349.23f, 293.66f }, 0.22f, 0.5f);
            _clips[Cue.Draw] = Notes("draw", new[] { 523.25f, 523.25f }, 0.2f, 0.5f);
            _clips[Cue.Click] = Sweep("click", 0.06f, 1050f, 760f, 0.4f);
            _clips[Cue.Footstep] = Impact("footstep", 0.16f, 90f, 40f, 0.5f);
            _clips[Cue.CarKick] = Impact("car-kick", 0.2f, 220f, 90f, 0.6f);
            _clips[Cue.GrabCancel] = Sweep("grab-cancel", 0.12f, 520f, 240f, 0.35f);
            _clips[Cue.UiHover] = Sweep("ui-hover", 0.04f, 900f, 980f, 0.18f);
            _clips[Cue.UiBack] = Sweep("ui-back", 0.07f, 760f, 520f, 0.35f);
            _clips[Cue.UiToggle] = Sweep("ui-toggle", 0.05f, 820f, 1100f, 0.35f);
            _clips[Cue.UiOpen] = Sweep("ui-open", 0.09f, 520f, 880f, 0.35f);
            _clips[Cue.UiClose] = Sweep("ui-close", 0.09f, 880f, 520f, 0.35f);
            _clips[Cue.Jump] = Sweep("jump", 0.12f, 300f, 640f, 0.35f);
            _clips[Cue.Land] = Impact("land", 0.22f, 80f, 34f, 0.6f);
            _clips[Cue.TankFire] = Impact("tank-fire", 0.18f, 260f, 120f, 0.5f);
            _clips[Cue.ShellHit] = Impact("shell-hit", 0.26f, 170f, 60f, 0.6f);
            _clips[Cue.TankAlert] = Notes("tank-alert", new[] { 880f, 1174.66f }, 0.08f, 0.4f);
            _clips[Cue.Bonk] = Sweep("bonk", 0.12f, 620f, 1500f, 0.5f);
            _clips[Cue.Squirt] = Whoosh("squirt", 0.12f, 0.3f);
            _clips[Cue.Splash] = Crumble("splash", 0.2f);
            _clips[Cue.BubblePop] = Sweep("bubble-pop", 0.05f, 700f, 1700f, 0.4f);
            _clips[Cue.UiError] = Notes("ui-error", new[] { 311.13f, 233.08f }, 0.12f, 0.45f);

            _synthMusic = BuildMusic();
            for (int i = 0; i < _musicSources.Length; i++)
            {
                _musicSources[i] = gameObject.AddComponent<AudioSource>();
                _musicSources[i].loop = true;
                _musicSources[i].playOnAwake = false;
                _musicSources[i].volume = 0f;
                _musicSources[i].clip = _synthMusic;
            }

            SetMusic(MusicMood.Menu);

            for (int i = 0; i < _spatial.Length; i++)
            {
                _spatial[i] = CreateWorldSource("SpatialVoice", SpatialNear, SpatialFar);
            }

            for (int i = 0; i < _rumbles.Length; i++)
            {
                _rumbles[i] = CreateWorldSource("GrabRumble", SpatialNear, SpatialFar);
                _rumbles[i].clip = _clips[Cue.Grab];
                _rumbles[i].loop = true;
            }

            float filtered = 0f;
            _noiseLoop = Create("noise-loop", 2f, (t, p) =>
            {
                filtered += (Noise() - filtered) * 0.55f;
                return filtered * 0.6f;
            });
        }

        AudioSource CreateWorldSource(string sourceName, float near, float far)
        {
            var host = new GameObject(sourceName);
            host.transform.SetParent(transform, false);
            var source = host.AddComponent<AudioSource>();
            source.playOnAwake = false;
            source.spatialBlend = 1f;
            source.rolloffMode = AudioRolloffMode.Linear;
            source.minDistance = near;
            source.maxDistance = far;
            source.dopplerLevel = 0f;
            source.spread = 50f;
            return source;
        }

        /// <summary>Plays a sound at a place in the world, so it is heard from that direction and distance.</summary>
        public void PlayAt(Cue cue, Vector3 position, float volume = 1f, float pitch = 1f)
        {
            AudioSource voice = _spatial[_nextSpatial];
            _nextSpatial = (_nextSpatial + 1) % _spatial.Length;
            voice.transform.position = position;
            Emit(voice, cue, volume, pitch);
            _lastPosition[cue] = position;
            SpatialPlayCount++;
        }

        /// <summary>
        /// Starts the rumble of a building being pulled up, at the monster doing the pulling. It goes on
        /// until <see cref="StopGrabRumble"/>; bigger buildings rumble lower.
        /// </summary>
        public void StartGrabRumble(int slot, Vector3 position, float pitch)
        {
            if (slot < 0 || slot >= _rumbles.Length)
            {
                return;
            }

            AudioSource rumble = _rumbles[slot];
            rumble.transform.position = position;
            rumble.pitch = pitch;
            rumble.volume = GrabRumbleVolume;
            rumble.time = 0f;
            rumble.Play();
            _played.TryGetValue(Cue.Grab, out int count);
            _played[Cue.Grab] = count + 1;
            _lastPosition[Cue.Grab] = position;
            SpatialPlayCount++;
        }

        public void StopGrabRumble(int slot)
        {
            if (slot >= 0 && slot < _rumbles.Length && _rumbles[slot].isPlaying)
            {
                _rumbles[slot].Stop();
            }
        }

        /// <summary>True while a monster's pulling rumble is sounding.</summary>
        public bool GrabRumblePlaying(int slot)
        {
            return slot >= 0 && slot < _rumbles.Length && _rumbles[slot].isPlaying;
        }

        /// <summary>Where a cue was last played in the world.</summary>
        public bool TryGetLastPosition(Cue cue, out Vector3 position)
        {
            return _lastPosition.TryGetValue(cue, out position);
        }

        /// <summary>True when every world voice is fully three-dimensional.</summary>
        public bool WorldVoicesAreSpatial()
        {
            foreach (AudioSource voice in _spatial)
            {
                if (voice.spatialBlend < 1f)
                {
                    return false;
                }
            }

            return true;
        }

        /// <summary>Takes every water sound away: the map they were heard on has gone (story 118).</summary>
        public void ClearWaterEmitters()
        {
            foreach (AudioSource source in _waterEmitters)
            {
                if (source != null)
                {
                    Destroy(source.gameObject);
                }
            }

            _waterEmitters.Clear();
        }

        /// <summary>Adds a looping water sound at a place in the world.</summary>
        public void AddWaterEmitter(Vector3 position)
        {
            AudioSource source = CreateWorldSource("WaterEmitter", 6f, 70f);
            source.transform.position = position;
            source.clip = _noiseLoop;
            source.loop = true;
            source.volume = 0.5f;
            source.pitch = 1.5f;
            source.Play();
            _waterEmitters.Add(source);
        }

        /// <summary>Sets the music level, from 0 to 1 of its normal volume. Takes effect at once.</summary>
        public void SetMusicVolume(float level)
        {
            _musicLevel = Mathf.Clamp01(level);
            _musicSources[_activeMusic].volume = MusicTargetVolume;
        }

        /// <summary>
        /// Chooses the music for a mood and cross-fades to it. The variation picks between battle
        /// tracks; duck lowers the volume, for example under the defeat jingle.
        /// </summary>
        public void SetMusic(MusicMood mood, int variation = 0, float duck = 1f)
        {
            _musicDuck = Mathf.Clamp01(duck);
            if (_musicStarted && mood == Mood && variation == _musicVariation)
            {
                return;
            }

            Mood = mood;
            _musicVariation = variation;
            AudioClip clip = _synthMusic;
            _musicFull = MusicVolume;
            if (Bank != null)
            {
                if (mood == MusicMood.Menu && Bank.MenuMusic != null)
                {
                    clip = Bank.MenuMusic;
                    _musicFull = Bank.MenuMusicVolume;
                }
                else if (mood == MusicMood.Battle && Bank.BattleMusic.Length > 0)
                {
                    int track = Mathf.Abs(variation) % Bank.BattleMusic.Length;
                    clip = Bank.BattleMusic[track];
                    _musicFull = Bank.BattleMusicVolumes[track];
                }
                else if (mood == MusicMood.Result && Bank.ResultMusic != null)
                {
                    clip = Bank.ResultMusic;
                    _musicFull = Bank.ResultMusicVolume;
                }
            }

            AudioSource current = _musicSources[_activeMusic];
            if (_musicStarted && current.clip == clip)
            {
                return;
            }

            if (!_musicStarted)
            {
                _musicStarted = true;
                current.clip = clip;
                current.volume = MusicTargetVolume;
                current.Play();
                return;
            }

            _activeMusic = 1 - _activeMusic;
            AudioSource next = _musicSources[_activeMusic];
            next.clip = clip;
            next.volume = 0f;
            next.Play();
        }

        void Update()
        {
            float step = Time.unscaledDeltaTime / MusicFadeSeconds;
            AudioSource current = _musicSources[_activeMusic];
            AudioSource previous = _musicSources[1 - _activeMusic];
            current.volume = Mathf.MoveTowards(current.volume, MusicTargetVolume, step * Mathf.Max(_musicFull, 0.05f));
            if (previous.isPlaying)
            {
                previous.volume = Mathf.MoveTowards(previous.volume, 0f, step * 0.4f);
                if (previous.volume <= 0f)
                {
                    previous.Stop();
                }
            }
        }

        /// <summary>Plays a sound on the next free voice, heard the same everywhere.</summary>
        /// <summary>Plays a cue by its number, so a scene-wired event can ask for one.</summary>
        public void PlayCueNumber(int cue)
        {
            Play((Cue)cue);
        }

        public void Play(Cue cue, float volume = 1f, float pitch = 1f)
        {
            AudioSource voice = _voices[_nextVoice];
            _nextVoice = (_nextVoice + 1) % _voices.Length;
            Emit(voice, cue, volume, pitch);
        }

        /// <summary>True when a cue plays a recorded effect rather than a synthesised one.</summary>
        public bool UsesRecording(Cue cue)
        {
            return Bank != null && Bank.TryGet(cue, out SoundBank.Entry _);
        }

        void Emit(AudioSource voice, Cue cue, float volume, float pitch)
        {
            _played.TryGetValue(cue, out int count);
            _played[cue] = count + 1;
            if (Bank == null || !Bank.TryGet(cue, out SoundBank.Entry entry))
            {
                voice.pitch = pitch;
                voice.PlayOneShot(_clips[cue], volume);
                return;
            }

            voice.pitch = pitch * UnityEngine.Random.Range(entry.PitchMin, entry.PitchMax);
            int pick = UnityEngine.Random.Range(0, entry.Clips.Length);
            voice.PlayOneShot(entry.Clips[pick], volume * entry.Volume * GainAt(entry.Gains, pick));
            if (entry.Layer != null && entry.Layer.Length > 0)
            {
                int layer = UnityEngine.Random.Range(0, entry.Layer.Length);
                voice.PlayOneShot(entry.Layer[layer], volume * entry.LayerVolume * GainAt(entry.LayerGains, layer));
            }
        }

        static float GainAt(float[] gains, int index)
        {
            return gains != null && index < gains.Length ? gains[index] : 1f;
        }

        /// <summary>How many times a cue has played, for diagnostics.</summary>
        public int TimesPlayed(Cue cue)
        {
            _played.TryGetValue(cue, out int count);
            return count;
        }

        /// <summary>True when a cue's waveform is audible.</summary>
        public bool HasAudibleSamples(Cue cue)
        {
            AudioClip clip = Bank != null && Bank.TryGet(cue, out SoundBank.Entry entry) ? entry.Clips[0] : _clips[cue];
            var data = new float[clip.samples * clip.channels];
            clip.GetData(data, 0);
            float peak = 0f;
            foreach (float sample in data)
            {
                peak = Mathf.Max(peak, Mathf.Abs(sample));
            }

            return peak > 0.05f;
        }

        static AudioClip FromSamples(string name, float[] samples)
        {
            AudioClip clip = AudioClip.Create(name, samples.Length, 1, SampleRate, false);
            clip.SetData(samples, 0);
            return clip;
        }

        static AudioClip Create(string name, float seconds, Func<float, float, float> generator)
        {
            int count = Mathf.CeilToInt(seconds * SampleRate);
            var data = new float[count];
            for (int i = 0; i < count; i++)
            {
                data[i] = generator(i / (float)SampleRate, i / (float)count);
            }

            AudioClip clip = AudioClip.Create(name, count, 1, SampleRate, false);
            clip.SetData(data, 0);
            return clip;
        }

        static AudioClip Sweep(string name, float seconds, float fromHz, float toHz, float volume)
        {
            float phase = 0f;
            return Create(name, seconds, (t, p) =>
            {
                phase += Tau * Mathf.Lerp(fromHz, toHz, p) / SampleRate;
                return Mathf.Sin(phase) * Decay(p) * volume;
            });
        }

        AudioClip Whoosh(string name, float seconds, float volume)
        {
            float filtered = 0f;
            return Create(name, seconds, (t, p) =>
            {
                filtered += (Noise() - filtered) * Mathf.Lerp(0.05f, 0.4f, Mathf.Sin(p * Mathf.PI));
                return filtered * Mathf.Sin(p * Mathf.PI) * volume * 2.4f;
            });
        }

        AudioClip Impact(string name, float seconds, float fromHz, float toHz, float volume)
        {
            float phase = 0f;
            float filtered = 0f;
            return Create(name, seconds, (t, p) =>
            {
                phase += Tau * Mathf.Lerp(fromHz, toHz, Mathf.Sqrt(p)) / SampleRate;
                filtered += (Noise() - filtered) * 0.35f;
                float body = Mathf.Sin(phase) * Decay(p) * 0.85f;
                float grit = filtered * Mathf.Pow(1f - p, 4f) * 0.7f;
                return Mathf.Clamp((body + grit) * volume, -1f, 1f);
            });
        }

        AudioClip Crumble(string name, float seconds)
        {
            float burst = 0f;
            return Create(name, seconds, (t, p) =>
            {
                if (Mathf.Repeat(t * 34f, 1f) < 0.02f)
                {
                    burst = 0.4f + (Noise() * 0.5f);
                }

                burst *= 0.9994f;
                return Noise() * burst * (1f - p) * 0.6f;
            });
        }

        static AudioClip Boing(string name, float seconds)
        {
            float phase = 0f;
            return Create(name, seconds, (t, p) =>
            {
                phase += Tau * (420f + (170f * Mathf.Sin(Tau * 19f * t))) / SampleRate;
                return Mathf.Sin(phase) * Decay(p) * 0.6f;
            });
        }

        AudioClip Slap(string name, float seconds)
        {
            return Create(name, seconds, (t, p) => Noise() * Mathf.Pow(1f - p, 3f) * 0.8f);
        }

        static AudioClip Notes(string name, float[] frequencies, float noteSeconds, float volume)
        {
            float phase = 0f;
            return Create(name, noteSeconds * frequencies.Length, (t, p) =>
            {
                float exact = t / noteSeconds;
                int index = Mathf.Min(frequencies.Length - 1, (int)exact);
                float local = exact - index;
                phase += Tau * frequencies[index] / SampleRate;
                return (Mathf.Sin(phase) + (0.35f * Mathf.Sign(Mathf.Sin(phase * 2f)))) * Mathf.Pow(1f - local, 1.2f) * volume * 0.6f;
            });
        }

        static AudioClip BuildMusic()
        {
            const float BeatsPerMinute = 132f;
            float beat = 60f / BeatsPerMinute;
            float[] roots = { 130.81f, 110f, 174.61f, 196f };
            int[][] chords =
            {
                new[] { 0, 4, 7, 12 },
                new[] { 0, 3, 7, 12 },
                new[] { 0, 4, 7, 12 },
                new[] { 0, 4, 7, 10 }
            };
            int[] melody = { 0, 2, 1, 3, 2, 1, 3, 2 };
            const int Bars = 8;
            float seconds = beat * 4f * Bars;
            float bassPhase = 0f;
            float leadPhase = 0f;
            return Create("music", seconds, (t, p) =>
            {
                float beats = t / beat;
                int bar = Mathf.FloorToInt(beats / 4f) % Bars;
                int chord = bar % roots.Length;
                float root = roots[chord];

                float stepLength = 0.5f;
                int step = Mathf.FloorToInt(beats / stepLength);
                float stepLocal = (beats / stepLength) - step;
                int tone = chords[chord][melody[step % melody.Length]];
                float lead = root * 4f * Mathf.Pow(2f, tone / 12f);

                leadPhase += Tau * lead / SampleRate;
                bassPhase += Tau * root * 0.5f / SampleRate;
                float bassEnvelope = Mathf.Pow(1f - Mathf.Repeat(beats, 1f), 0.6f);
                float triangle = Mathf.Asin(Mathf.Sin(bassPhase)) * 0.636f;
                float pulse = Mathf.Sin(leadPhase) > 0.2f ? 1f : -1f;
                return (triangle * bassEnvelope * 0.7f) + (pulse * Mathf.Pow(1f - stepLocal, 2f) * 0.22f);
            });
        }

        static float Decay(float progress)
        {
            return Mathf.Pow(1f - progress, 2f) * Mathf.Clamp01(progress * 80f);
        }

        float Noise()
        {
            return (float)((_noise.NextDouble() * 2.0) - 1.0);
        }
    }
}
