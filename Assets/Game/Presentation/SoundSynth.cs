using System;
using UnityEngine;

namespace SkylineSquabble.Presentation
{
    /// <summary>
    /// The two sounds of pulling a building out of the ground, made from numbers rather than
    /// recordings: a shuddering rumble while it is being pulled ("d-d-d-d") and a pop when it comes
    /// free. Story 031. Plain functions over sample arrays, so their shape can be tested.
    /// </summary>
    public static class SoundSynth
    {
        /// <summary>Shudders in a second of the rumble.</summary>
        public const float RumblePulsesPerSecond = 22f;

        /// <summary>Shudders in one loop of the rumble; the loop joins up because each has died away.</summary>
        public const int RumblePulsesPerLoop = 8;

        /// <summary>How long the pop lasts.</summary>
        public const float PopSeconds = 0.13f;

        const float Tau = Mathf.PI * 2f;
        const int NoiseSeed = 31;

        /// <summary>One loop of the rumble: evenly spaced low thuds, each with a rattle of noise on it.</summary>
        public static float[] GrabRumble(int sampleRate)
        {
            float period = 1f / RumblePulsesPerSecond;
            int perPulse = Mathf.RoundToInt(period * sampleRate);
            var data = new float[perPulse * RumblePulsesPerLoop];
            var random = new System.Random(NoiseSeed);
            float rattle = 0f;
            for (int pulse = 0; pulse < RumblePulsesPerLoop; pulse++)
            {
                // Each thud sits at a slightly different pitch and strength, like something heavy juddering.
                float pitch = 78f + ((float)random.NextDouble() * 22f);
                float strength = 0.8f + ((float)random.NextDouble() * 0.2f);
                for (int i = 0; i < perPulse; i++)
                {
                    float t = i / (float)sampleRate;
                    float attack = Mathf.Clamp01(t / 0.002f);
                    float envelope = attack * Mathf.Exp(-t / 0.011f);
                    // Heavily smoothed noise: a dull rattle of earth and concrete, not a hiss.
                    rattle += (((float)random.NextDouble() * 2f) - 1f - rattle) * 0.07f;
                    float thud = Mathf.Sin(Tau * pitch * t) + (0.4f * Mathf.Sin(Tau * pitch * 2.02f * t));
                    data[(pulse * perPulse) + i] = ((thud * 0.62f) + (rattle * 1.6f)) * envelope * strength * 0.8f;
                }
            }

            return data;
        }

        /// <summary>The pop: a pitch that shoots upwards and is gone, with a small knock underneath.</summary>
        public static float[] Pop(int sampleRate)
        {
            int count = Mathf.CeilToInt(PopSeconds * sampleRate);
            var data = new float[count];
            float phase = 0f;
            for (int i = 0; i < count; i++)
            {
                float t = i / (float)sampleRate;
                float frequency = 280f + (980f * (1f - Mathf.Exp(-t / 0.016f)));
                phase += Tau * frequency / sampleRate;
                float attack = Mathf.Clamp01(t / 0.0015f);
                float body = Mathf.Sin(phase) * attack * Mathf.Exp(-t / 0.024f);
                float knock = Mathf.Sin(Tau * 150f * t) * Mathf.Exp(-t / 0.03f) * 0.45f;
                data[i] = Mathf.Clamp((body * 0.85f) + knock, -1f, 1f) * 0.9f;
            }

            return data;
        }

        /// <summary>How many separate bursts of sound an array holds: places where the level rises from quiet to loud.</summary>
        public static int CountBursts(float[] data, int sampleRate, float quiet = 0.08f, float loud = 0.3f)
        {
            int window = Mathf.Max(1, sampleRate / 400);
            int bursts = 0;
            bool inBurst = false;
            for (int start = 0; start + window <= data.Length; start += window)
            {
                float peak = 0f;
                for (int i = start; i < start + window; i++)
                {
                    peak = Mathf.Max(peak, Mathf.Abs(data[i]));
                }

                if (!inBurst && peak >= loud)
                {
                    inBurst = true;
                    bursts++;
                }
                else if (inBurst && peak <= quiet)
                {
                    inBurst = false;
                }
            }

            return bursts;
        }

        /// <summary>How often the wave crosses zero in a stretch of it, per second: a rough measure of pitch.</summary>
        public static float CrossingsPerSecond(float[] data, int sampleRate, int from, int to)
        {
            from = Mathf.Clamp(from, 1, data.Length - 1);
            to = Mathf.Clamp(to, from + 1, data.Length);
            int crossings = 0;
            for (int i = from; i < to; i++)
            {
                if ((data[i - 1] < 0f) != (data[i] < 0f))
                {
                    crossings++;
                }
            }

            return crossings / ((to - from) / (float)sampleRate);
        }
    }
}
