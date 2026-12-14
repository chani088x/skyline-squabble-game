using System.Linq;
using NUnit.Framework;
using SkylineSquabble.Presentation;
using UnityEngine;

namespace SkylineSquabble.Tests
{
    /// <summary>The shape of the two sounds of pulling a building up: the rumble and the pop (story 031).</summary>
    public sealed class SoundSynthTests
    {
        const int SampleRate = 44100;
        const float Quiet = 0.05f;

        static float Peak(float[] data, int from, int to)
        {
            float peak = 0f;
            for (int i = from; i < to; i++)
            {
                peak = Mathf.Max(peak, Mathf.Abs(data[i]));
            }

            return peak;
        }

        [Test]
        public void Rumble_IsARunOfSeparateThuds()
        {
            // Act
            float[] rumble = SoundSynth.GrabRumble(SampleRate);

            // Assert
            Assert.AreEqual(SoundSynth.RumblePulsesPerLoop, SoundSynth.CountBursts(rumble, SampleRate), "each thud stands apart from the next");
            float seconds = rumble.Length / (float)SampleRate;
            Assert.AreEqual(SoundSynth.RumblePulsesPerLoop / SoundSynth.RumblePulsesPerSecond, seconds, 0.005f);
            Assert.Greater(Peak(rumble, 0, rumble.Length), 0.4f, "it is loud enough to hear");
            Assert.LessOrEqual(Peak(rumble, 0, rumble.Length), 1f, "and does not clip");
        }

        [Test]
        public void Rumble_ThudsComeAboutTwentyTimesASecond()
        {
            // "D-d-d-d": slow enough to hear each one, too fast to count.
            Assert.GreaterOrEqual(SoundSynth.RumblePulsesPerSecond, 15f);
            Assert.LessOrEqual(SoundSynth.RumblePulsesPerSecond, 30f);
        }

        [Test]
        public void Rumble_JoinsUpWhenItRepeats()
        {
            // Act
            float[] rumble = SoundSynth.GrabRumble(SampleRate);

            // Assert: it ends quiet, and starts from nothing, so the repeat has no click in it.
            int tail = SampleRate / 500;
            Assert.Less(Peak(rumble, rumble.Length - tail, rumble.Length), Quiet);
            Assert.Less(Mathf.Abs(rumble[0]), Quiet);
        }

        [Test]
        public void Rumble_IsTheSameEveryTime()
        {
            CollectionAssert.AreEqual(SoundSynth.GrabRumble(SampleRate), SoundSynth.GrabRumble(SampleRate));
        }

        [Test]
        public void Pop_IsOneShortBurst_ThatDiesAway()
        {
            // Act
            float[] pop = SoundSynth.Pop(SampleRate);

            // Assert
            Assert.AreEqual(1, SoundSynth.CountBursts(pop, SampleRate));
            Assert.LessOrEqual(pop.Length / (float)SampleRate, 0.15f, "a pop is over in a moment");
            Assert.Greater(Peak(pop, 0, pop.Length), 0.5f);
            Assert.LessOrEqual(Peak(pop, 0, pop.Length), 1f);
            Assert.Less(Peak(pop, pop.Length - (pop.Length / 10), pop.Length), Quiet, "it has faded by the end");
        }

        [Test]
        public void Pop_RisesInPitch()
        {
            // Act
            float[] pop = SoundSynth.Pop(SampleRate);
            float start = SoundSynth.CrossingsPerSecond(pop, SampleRate, 0, SampleRate / 100);
            float later = SoundSynth.CrossingsPerSecond(pop, SampleRate, SampleRate / 50, SampleRate / 20);

            // Assert: the upward sweep is what makes it a pop rather than a thump.
            Assert.Greater(later, start * 1.5f, "the pitch climbs: " + start + " then " + later + " crossings a second");
        }

        [Test]
        public void Rumble_IsLow_AndPopIsHigh()
        {
            // Arrange
            float[] pop = SoundSynth.Pop(SampleRate);
            float[] rumble = SoundSynth.GrabRumble(SampleRate);

            // Act: how much of each sound's energy is left after everything above a low hum is taken out.
            float rumbleLow = LowShare(rumble);
            float popLow = LowShare(pop);

            // Assert
            Assert.Greater(rumbleLow, popLow * 1.5f, "the rumble sits lower than the pop: " + rumbleLow + " against " + popLow);
            Assert.IsTrue(pop.All(sample => !float.IsNaN(sample)) && rumble.All(sample => !float.IsNaN(sample)));
        }

        /// <summary>The share of a sound's energy below roughly 200 Hz.</summary>
        static float LowShare(float[] data)
        {
            const float smoothing = 0.03f;
            float low = 0f;
            double kept = 0.0;
            double all = 0.0;
            foreach (float sample in data)
            {
                low += (sample - low) * smoothing;
                kept += low * low;
                all += sample * sample;
            }

            return (float)(kept / all);
        }
    }
}
