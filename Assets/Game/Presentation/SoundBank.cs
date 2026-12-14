using System;
using UnityEngine;

namespace SkylineSquabble.Presentation
{
    /// <summary>
    /// The recorded sound effects of the game, as data: which clips play for each cue, how loud, and
    /// how much the pitch varies. Cues without an entry fall back to a synthesised sound.
    /// </summary>
    [CreateAssetMenu(fileName = "SoundBank", menuName = "Skyline Squabble/Sound Bank")]
    public sealed class SoundBank : ScriptableObject
    {
        /// <summary>The sounds for one cue.</summary>
        [Serializable]
        public struct Entry
        {
            public AudioDirector.Cue Cue;

            /// <summary>One of these is picked at random each time.</summary>
            public AudioClip[] Clips;

            /// <summary>Per-clip loudness correction, measured when the bank is built.</summary>
            public float[] Gains;

            /// <summary>Optional second sound played on top; one is picked at random.</summary>
            public AudioClip[] Layer;
            public float[] LayerGains;

            public float Volume;
            public float LayerVolume;
            public float PitchMin;
            public float PitchMax;
        }

        public Entry[] Entries = Array.Empty<Entry>();

        [Header("Music: each volume already includes the loudness correction measured at build time")]
        public AudioClip MenuMusic;
        public float MenuMusicVolume = 0.3f;
        public AudioClip[] BattleMusic = Array.Empty<AudioClip>();
        public float[] BattleMusicVolumes = Array.Empty<float>();
        public AudioClip ResultMusic;
        public float ResultMusicVolume = 0.3f;

        /// <summary>Finds the sounds for a cue.</summary>
        public bool TryGet(AudioDirector.Cue cue, out Entry entry)
        {
            foreach (Entry candidate in Entries)
            {
                if (candidate.Cue == cue && candidate.Clips != null && candidate.Clips.Length > 0)
                {
                    entry = candidate;
                    return true;
                }
            }

            entry = default;
            return false;
        }
    }
}
