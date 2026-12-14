using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;
using NUnit.Framework;
using SkylineSquabble.App;
using UnityEngine;

namespace SkylineSquabble.Tests
{
    /// <summary>Checks that every player-facing text exists in both languages (story 026).</summary>
    public sealed class StringsTests
    {
        static readonly Regex Hangul = new Regex("[\\uAC00-\\uD7A3\\u3131-\\u318E]");
        static readonly Regex Placeholder = new Regex("\\{(\\d+)[^}]*\\}");

        GameLanguage _before;

        [SetUp]
        public void RememberLanguage()
        {
            _before = Strings.Language;
        }

        [TearDown]
        public void RestoreLanguage()
        {
            Strings.Language = _before;
        }

        static IEnumerable<PropertyInfo> Texts()
        {
            return typeof(Strings).GetProperties(BindingFlags.Public | BindingFlags.Static)
                .Where(property => property.PropertyType == typeof(string) || property.PropertyType == typeof(string[]));
        }

        static string[] Read(PropertyInfo property, GameLanguage language)
        {
            Strings.Language = language;
            object value = property.GetValue(null);
            return value is string[] many ? many : new[] { (string)value };
        }

        [Test]
        public void EveryText_ExistsInBothLanguages()
        {
            int count = 0;
            foreach (PropertyInfo property in Texts())
            {
                string[] korean = Read(property, GameLanguage.Korean);
                string[] english = Read(property, GameLanguage.English);
                Assert.AreEqual(korean.Length, english.Length, property.Name + " has a different number of entries in each language");
                for (int i = 0; i < korean.Length; i++)
                {
                    Assert.IsFalse(string.IsNullOrWhiteSpace(korean[i]), property.Name + " is empty in Korean");
                    Assert.IsFalse(string.IsNullOrWhiteSpace(english[i]), property.Name + " is empty in English");
                    count++;
                }
            }

            Assert.Greater(count, 0, "no texts were found to check");
        }

        /// <summary>
        /// The language chips of the settings (story 050): each language is named in itself, in both
        /// languages, so a player who cannot read the one in use still finds their own.
        /// </summary>
        static readonly HashSet<string> NamedInItself = new HashSet<string> { nameof(Strings.LanguageKorean), nameof(Strings.LanguageEnglish) };

        [Test]
        public void EnglishTexts_HaveNoKoreanLeft()
        {
            foreach (PropertyInfo property in Texts().Where(text => !NamedInItself.Contains(text.Name)))
            {
                foreach (string english in Read(property, GameLanguage.English))
                {
                    Assert.IsFalse(Hangul.IsMatch(english), property.Name + " still has Korean in its English text: " + english);
                }
            }
        }

        [Test]
        public void Formats_TakeTheSameValuesInBothLanguages()
        {
            foreach (PropertyInfo property in Texts())
            {
                string[] korean = Read(property, GameLanguage.Korean);
                string[] english = Read(property, GameLanguage.English);
                for (int i = 0; i < korean.Length && i < english.Length; i++)
                {
                    CollectionAssert.AreEquivalent(Slots(korean[i]), Slots(english[i]), property.Name + " takes different values in each language");
                }
            }
        }

        /// <summary>
        /// The comic words where a monster is hit (story 095) are English on every screen, the way comic sound
        /// words are drawn (2026-12-04): "'퍽' 이란 효과음은 boom으로 바꿔라". Any other blow says "BOOM!" too.
        /// </summary>
        [TestCase(SkylineSquabble.Gameplay.HitKind.Slap, "SLAP!")]
        [TestCase(SkylineSquabble.Gameplay.HitKind.Hammer, "BONK!")]
        [TestCase(SkylineSquabble.Gameplay.HitKind.Building, "BOOM!")]
        [TestCase(SkylineSquabble.Gameplay.HitKind.Water, "SPLASH!")]
        [TestCase(SkylineSquabble.Gameplay.HitKind.Shell, "BANG!")]
        [TestCase(SkylineSquabble.Gameplay.HitKind.Wheel, "THUD!")]
        [TestCase(SkylineSquabble.Gameplay.HitKind.Other, "BOOM!")]
        public void HitWord_IsTheSameEnglishWordOnEveryScreen(SkylineSquabble.Gameplay.HitKind kind, string word)
        {
            Strings.Language = GameLanguage.Korean;
            Assert.AreEqual(word, Strings.HitWord(kind), "on a Korean screen");
            Strings.Language = GameLanguage.English;
            Assert.AreEqual(word, Strings.HitWord(kind), "on an English screen");
        }

        [Test]
        public void Pick_FallsBackToKorean_WhenEnglishIsMissing()
        {
            Strings.Language = GameLanguage.English;
            Assert.AreEqual("Gate", Strings.Pick("문", "Gate"));
            Assert.AreEqual("문", Strings.Pick("문", string.Empty));
            Strings.Language = GameLanguage.Korean;
            Assert.AreEqual("문", Strings.Pick("문", "Gate"));
        }

        [Test]
        public void FirstRunLanguage_IsKoreanOnAKoreanSystem_AndEnglishElsewhere()
        {
            Assert.AreEqual(GameLanguage.Korean, GameSettings.DefaultLanguage(SystemLanguage.Korean));
            Assert.AreEqual(GameLanguage.English, GameSettings.DefaultLanguage(SystemLanguage.English));
            Assert.AreEqual(GameLanguage.English, GameSettings.DefaultLanguage(SystemLanguage.Japanese));
            Assert.AreEqual(GameLanguage.English, GameSettings.DefaultLanguage(SystemLanguage.Unknown));
        }

        static List<string> Slots(string text)
        {
            return Placeholder.Matches(text).Cast<Match>().Select(match => match.Groups[1].Value).Distinct().OrderBy(slot => slot).ToList();
        }
    }
}
