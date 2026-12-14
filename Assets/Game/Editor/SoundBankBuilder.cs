using System.Collections.Generic;
using System.Linq;
using SkylineSquabble.Presentation;
using UnityEditor;
using UnityEngine;
using Cue = SkylineSquabble.Presentation.AudioDirector.Cue;

namespace SkylineSquabble.EditorTools
{
    /// <summary>
    /// Builds the sound bank from the recorded effects in Assets/ThirdParty and measures each clip so
    /// that all of them play at a comparable loudness.
    /// </summary>
    public static class SoundBankBuilder
    {
        const string AudioRoot = "Assets/ThirdParty/Kenney";
        const float TargetRms = 0.16f;
        const string MusicRoot = "Assets/ThirdParty/JuhaniJunkala/Music";
        const float MusicTargetRms = 0.055f;

        public static SoundBank Build(string path)
        {
            var entries = new List<SoundBank.Entry>
            {
                // Pulling a building up and its coming free are not here: those two are made in code
                // (SoundSynth), a rumble that lasts as long as the pull and a pop at the end.
                Entry(Cue.Throw, "rpg-audio/knifeSlice", "rpg-audio/drawKnife", 0.8f, 0.35f, 0.5f, 0.62f),
                Entry(Cue.ImpactSmall, "sci-fi-sounds/explosionCrunch", "impact-sounds/impactPlate_heavy", 0.85f, 0.5f, 1f, 1.15f),
                Entry(Cue.ImpactLarge, "sci-fi-sounds/lowFrequency_explosion", "sci-fi-sounds/explosionCrunch", 1f, 0.7f, 0.85f, 1f),
                Entry(Cue.Crumble, "impact-sounds/impactGlass_medium", "impact-sounds/impactMining", 0.7f, 0.6f, 0.8f, 1f),
                Entry(Cue.Regrow, "interface-sounds/maximize", null, 0.55f, 0f, 1f, 1.15f),
                Entry(Cue.Hit, "impact-sounds/impactPunch_heavy", "sci-fi-sounds/slime_000", 0.95f, 0.6f, 0.85f, 1.05f),
                Entry(Cue.Slap, "impact-sounds/impactPunch_medium", "impact-sounds/impactSoft_heavy", 0.9f, 0.6f, 0.9f, 1.1f),
                Entry(Cue.Dash, "rpg-audio/cloth", null, 0.7f, 0f, 0.7f, 0.9f),
                Entry(Cue.Click, "interface-sounds/click", null, 0.9f, 0f, 0.96f, 1.04f),
                Entry(Cue.Footstep, "impact-sounds/footstep_concrete", "impact-sounds/impactSoft_heavy", 0.6f, 0.5f, 0.5f, 0.62f),
                Entry(Cue.CarKick, "impact-sounds/impactMetal_medium", null, 0.8f, 0f, 0.9f, 1.1f),
                Entry(Cue.GrabCancel, "interface-sounds/drop", null, 0.6f, 0f, 0.9f, 1.05f),
                Entry(Cue.UiHover, "interface-sounds/select_001|interface-sounds/select_002", null, 0.35f, 0f, 1f, 1.06f),
                Entry(Cue.UiBack, "interface-sounds/back", null, 0.6f, 0f, 1f, 1f),
                Entry(Cue.UiToggle, "interface-sounds/switch", null, 0.6f, 0f, 1f, 1f),
                Entry(Cue.UiOpen, "interface-sounds/open", null, 0.6f, 0f, 1f, 1f),
                Entry(Cue.UiClose, "interface-sounds/close", null, 0.6f, 0f, 1f, 1f),
                Entry(Cue.UiError, "interface-sounds/error", null, 0.6f, 0f, 1f, 1f),
                Entry(Cue.Jump, "rpg-audio/drawKnife", null, 0.5f, 0f, 1.1f, 1.25f),
                Entry(Cue.Land, "impact-sounds/impactSoft_heavy", "impact-sounds/impactWood_heavy", 0.8f, 0.4f, 0.6f, 0.75f),
                Entry(Cue.TankFire, "impact-sounds/impactPlate_heavy", "sci-fi-sounds/explosionCrunch", 0.55f, 0.3f, 1.3f, 1.5f),
                Entry(Cue.ShellHit, "sci-fi-sounds/explosionCrunch", null, 0.5f, 0f, 1.4f, 1.6f),
                Entry(Cue.TankAlert, "interface-sounds/error", null, 0.5f, 0f, 1.4f, 1.5f),

                // The toy weapons (story 076): a squeaky bonk, a squirt and a splash.
                Entry(Cue.Bonk, "impact-sounds/impactSoft_heavy", "interface-sounds/maximize", 0.9f, 0.55f, 1.5f, 1.7f),
                Entry(Cue.Squirt, "sci-fi-sounds/slime", null, 0.45f, 0f, 1.5f, 1.7f),
                Entry(Cue.Splash, "sci-fi-sounds/slime", "interface-sounds/drop", 0.6f, 0.4f, 0.8f, 0.95f),

                // No recording of a bubble: a water drop pitched up with a little slime under it (story 091).
                Entry(Cue.BubblePop, "interface-sounds/drop", "sci-fi-sounds/slime", 0.6f, 0.25f, 1.4f, 1.65f)
            };

            SoundBank bank = AssetDatabase.LoadAssetAtPath<SoundBank>(path);
            if (bank == null)
            {
                bank = ScriptableObject.CreateInstance<SoundBank>();
                AssetDatabase.CreateAsset(bank, path);
            }

            bank.Entries = entries.Where(entry => entry.Clips.Length > 0).ToArray();
            bank.MenuMusic = LoadMusic("TitleScreen", out bank.MenuMusicVolume);
            bank.ResultMusic = LoadMusic("Ending", out bank.ResultMusicVolume);
            var battle = new List<AudioClip>();
            var battleVolumes = new List<float>();
            foreach (string track in new[] { "Level1", "Level2", "Level3" })
            {
                AudioClip clip = LoadMusic(track, out float volume);
                if (clip != null)
                {
                    battle.Add(clip);
                    battleVolumes.Add(volume);
                }
            }

            bank.BattleMusic = battle.ToArray();
            bank.BattleMusicVolumes = battleVolumes.ToArray();
            EditorUtility.SetDirty(bank);
            AssetDatabase.SaveAssets();
            Debug.Log("[SoundBankBuilder] " + bank.Entries.Length + " cues use recorded sounds.");
            return bank;
        }

        /// <summary>
        /// Loads a music track and works out the volume at which it sits under the sound effects. The
        /// loudness is read from the WAV file itself, because music is imported compressed.
        /// </summary>
        static AudioClip LoadMusic(string track, out float volume)
        {
            string path = MusicRoot + "/" + track + ".wav";
            volume = MusicTargetRms;
            var importer = AssetImporter.GetAtPath(path) as AudioImporter;
            if (importer == null)
            {
                Debug.LogWarning("[SoundBankBuilder] music track missing: " + path);
                return null;
            }

            AudioImporterSampleSettings settings = importer.defaultSampleSettings;
            if (importer.forceToMono || settings.loadType != AudioClipLoadType.CompressedInMemory || settings.compressionFormat != AudioCompressionFormat.Vorbis)
            {
                importer.forceToMono = false;
                settings.loadType = AudioClipLoadType.CompressedInMemory;
                settings.compressionFormat = AudioCompressionFormat.Vorbis;
                settings.quality = 0.6f;
                settings.preloadAudioData = true;
                importer.defaultSampleSettings = settings;
                importer.SaveAndReimport();
            }

            float rms = WavRms(path);
            volume = rms > 0.0001f ? Mathf.Clamp(MusicTargetRms / rms, 0.08f, 1f) : 0.3f;
            Debug.Log("[SoundBankBuilder] music " + track + " rms " + rms.ToString("F3") + " volume " + volume.ToString("F2"));
            return AssetDatabase.LoadAssetAtPath<AudioClip>(path);
        }

        /// <summary>Root-mean-square level of a 16-bit PCM WAV file, 0 to 1.</summary>
        static float WavRms(string path)
        {
            byte[] bytes = System.IO.File.ReadAllBytes(path);
            int position = 12;
            while (position + 8 <= bytes.Length)
            {
                string chunk = System.Text.Encoding.ASCII.GetString(bytes, position, 4);
                int size = System.BitConverter.ToInt32(bytes, position + 4);
                if (chunk == "data")
                {
                    int end = Mathf.Min(bytes.Length, position + 8 + size);
                    double sum = 0.0;
                    long count = 0;
                    for (int i = position + 8; i + 1 < end; i += 2 * 16)
                    {
                        float sample = System.BitConverter.ToInt16(bytes, i) / 32768f;
                        sum += sample * sample;
                        count++;
                    }

                    return count > 0 ? Mathf.Sqrt((float)(sum / count)) : 0f;
                }

                position += 8 + size + (size & 1);
            }

            return 0f;
        }

        static SoundBank.Entry Entry(Cue cue, string clips, string layer, float volume, float layerVolume, float pitchMin, float pitchMax)
        {
            AudioClip[] main = Load(clips);
            AudioClip[] extra = layer != null ? Load(layer) : new AudioClip[0];
            return new SoundBank.Entry
            {
                Cue = cue,
                Clips = main,
                Gains = main.Select(Gain).ToArray(),
                Layer = extra,
                LayerGains = extra.Select(Gain).ToArray(),
                Volume = volume,
                LayerVolume = layerVolume,
                PitchMin = pitchMin,
                PitchMax = pitchMax
            };
        }

        /// <summary>
        /// Loads every clip whose file name starts with the given prefix, e.g. "pack/impactMining".
        /// Several prefixes may be joined with '|'.
        /// </summary>
        static AudioClip[] Load(string prefixes)
        {
            if (prefixes.Contains("|"))
            {
                return prefixes.Split('|').SelectMany(Load).ToArray();
            }

            string prefix = prefixes;
            int slash = prefix.IndexOf('/');
            string folder = AudioRoot + "/" + prefix.Substring(0, slash);
            string stem = prefix.Substring(slash + 1);
            var clips = new List<AudioClip>();
            foreach (string guid in AssetDatabase.FindAssets("t:AudioClip", new[] { folder }))
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                string file = System.IO.Path.GetFileNameWithoutExtension(path);
                if (!file.StartsWith(stem) || (file.Length > stem.Length && char.IsLetter(file[stem.Length])))
                {
                    continue;
                }

                ConfigureImport(path);
                clips.Add(AssetDatabase.LoadAssetAtPath<AudioClip>(path));
            }

            if (clips.Count == 0)
            {
                Debug.LogWarning("[SoundBankBuilder] no clips found for " + prefix);
            }

            return clips.OrderBy(clip => clip.name).ToArray();
        }

        static void ConfigureImport(string path)
        {
            var importer = (AudioImporter)AssetImporter.GetAtPath(path);
            AudioImporterSampleSettings settings = importer.defaultSampleSettings;
            if (importer.forceToMono && settings.loadType == AudioClipLoadType.DecompressOnLoad && settings.preloadAudioData)
            {
                return;
            }

            importer.forceToMono = true;
            settings.loadType = AudioClipLoadType.DecompressOnLoad;
            settings.preloadAudioData = true;
            settings.compressionFormat = AudioCompressionFormat.Vorbis;
            settings.quality = 0.7f;
            importer.defaultSampleSettings = settings;
            importer.SaveAndReimport();
        }

        /// <summary>A volume factor, at most 1, that brings a loud clip down to the common loudness.</summary>
        static float Gain(AudioClip clip)
        {
            var data = new float[clip.samples * clip.channels];
            if (data.Length == 0 || !clip.LoadAudioData() || !clip.GetData(data, 0))
            {
                Debug.LogWarning("[SoundBankBuilder] could not measure " + clip.name);
                return 1f;
            }

            // Loudness of the loudest tenth of a second, so short hits and long tails compare fairly.
            int window = Mathf.Max(1, clip.frequency * clip.channels / 10);
            double best = 0.0;
            for (int start = 0; start < data.Length; start += window / 2)
            {
                double sum = 0.0;
                int end = Mathf.Min(data.Length, start + window);
                for (int i = start; i < end; i++)
                {
                    sum += data[i] * data[i];
                }

                best = System.Math.Max(best, sum / Mathf.Max(1, end - start));
            }

            float rms = Mathf.Sqrt((float)best);
            float gain = rms > 0.0001f ? Mathf.Clamp(TargetRms / rms, 0.25f, 1f) : 1f;
            Debug.Log("[SoundBankBuilder] " + clip.name + " " + clip.length.ToString("F2") + "s rms " + rms.ToString("F3") + " gain " + gain.ToString("F2"));
            return gain;
        }
    }
}
