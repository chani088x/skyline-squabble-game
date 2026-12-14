using SkylineSquabble.App;
using SkylineSquabble.Gameplay;
using UnityEngine;
using UnityEngine.UI;

namespace SkylineSquabble.UI
{
    /// <summary>
    /// Story 095 (the hit-feel feedback "타격감이 없음"): a comic word where a monster is hit, saying what hit it
    /// ("SLAP!" for a slap, "BOOM!" for a building, in English on every screen), tilted, popping in with stars
    /// bursting out of it. A heavier blow draws it larger. It comes from the hit event, so a guest sees the same word
    /// as the host. With reduced motion it does not pop and its stars stay put. Story 123: a patrol tank's shell has
    /// its word too ("BANG!").
    /// </summary>
    public sealed partial class GameUI
    {
        const int HitWordCapacity = 6;
        const int HitStarsPerWord = 5;
        const int HitWordFontSize = 92;
        const float HitWordSeconds = 0.75f;
        const float HitWordPopSeconds = 0.12f;
        const float HitWordPopScale = 1.6f;
        const float HitWordTilt = 10f;
        const float HitWordSmallest = 0.85f;
        const float HitWordLargest = 1.4f;
        const float HitWordFullWeight = 0.35f;

        // Beside the body, below the head: the damage number rises from the head and the opponent's tag is over it.
        const float HitWordHeight = 2.6f;
        const float HitWordAside = 130f;

        // The words became English (2026-12-04, "'퍽' 이란 효과음은 boom으로 바꿔라"), up to twice as wide as the
        // Korean ones the gap above was set for. A word wider than HitWordWidest is drawn smaller to fit, and one
        // wider than HitWordFitWidth (the widest Korean word, "철썩!") moves out by its extra half, so its inner
        // edge stays where that word's was and the stars burst from its ends.
        const float HitWordWidest = 260f;
        const float HitWordFitWidth = 170f;

        const float HitStarSize = 46f;
        const float HitStarNear = 50f;
        const float HitStarFar = 150f;

        sealed class HitWord
        {
            public RectTransform Root;
            public Text Label;
            public Image[] Stars;
            public Vector2[] StarDirections;
            public Vector3 World;
            public float Age;
            public float Size;
            public float Aside;

            /// <summary>How much smaller than its font size the word is drawn, to fit HitWordWidest.</summary>
            public float Fit;

            /// <summary>Half of how much wider the word is than HitWordFitWidth, as drawn at size 1.</summary>
            public float Extra;
        }

        readonly HitWord[] _hitWords = new HitWord[HitWordCapacity];
        int _nextHitWord;

        /// <summary>The last comic word shown. For tests.</summary>
        public string LastHitWord { get; private set; }

        /// <summary>How many comic words have come up since the game started. For tests.</summary>
        public int HitWordsShown { get; private set; }

        /// <summary>How many comic words are on screen. For tests.</summary>
        public int VisibleHitWords
        {
            get
            {
                int count = 0;
                foreach (HitWord word in _hitWords)
                {
                    count += word.Root.gameObject.activeSelf ? 1 : 0;
                }

                return count;
            }
        }

        void BuildHitWords()
        {
            Sprite star = UiArt.Get("icon-star");
            for (int i = 0; i < _hitWords.Length; i++)
            {
                var root = new GameObject("HitWord" + i, typeof(RectTransform));
                root.transform.SetParent(_root, false);
                var rect = root.GetComponent<RectTransform>();
                rect.anchorMin = Center;
                rect.anchorMax = Center;
                rect.sizeDelta = Vector2.zero;
                var word = new HitWord
                {
                    Root = rect,
                    Stars = new Image[HitStarsPerWord],
                    StarDirections = new Vector2[HitStarsPerWord]
                };

                for (int s = 0; s < HitStarsPerWord; s++)
                {
                    // Spread round the word, each a little off its share of the circle.
                    float angle = ((s + 0.5f) / HitStarsPerWord * Mathf.PI * 2f) + (s % 2 == 0 ? 0.2f : -0.25f);
                    word.StarDirections[s] = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle));
                    word.Stars[s] = CreateIcon(rect, "Star" + s, star, Center, Vector2.zero, new Vector2(HitStarSize, HitStarSize), Color.white);
                    word.Stars[s].raycastTarget = false;
                }

                word.Label = CreateText(rect, string.Empty, HitWordFontSize, StickerYellowFace, Center, Vector2.zero, new Vector2(360f, 130f), true);
                root.SetActive(false);
                _hitWords[i] = word;
            }
        }

        /// <summary>The comic word of a blow of this kind over the monster it landed on; a blow that knocks out is drawn largest.</summary>
        void ShowHitWord(int monster, HitKind kind, float damage, float healthAfter)
        {
            HitWord word = _hitWords[_nextHitWord];
            _nextHitWord = (_nextHitWord + 1) % _hitWords.Length;
            word.Age = 0f;
            word.World = View.Monsters[monster].transform.position + (Vector3.up * (HitWordHeight * Flow.Config.MonsterScale));
            word.Label.text = Strings.HitWord(kind);
            LastHitWord = word.Label.text;
            HitWordsShown++;

            float weight = Mathf.Clamp01(damage / (Flow.Config.MaxHealth * HitWordFullWeight));
            word.Size = healthAfter <= 0f ? HitWordLargest : Mathf.Lerp(HitWordSmallest, HitWordLargest, weight);
            float width = word.Label.preferredWidth;
            word.Fit = width > HitWordWidest ? HitWordWidest / width : 1f;
            word.Extra = Mathf.Max(0f, (width * word.Fit) - HitWordFitWidth) * 0.5f;

            // Every other word leans and sits the other way, so two quick blows do not stack.
            bool left = _nextHitWord % 2 == 0;
            float aside = HitWordAside + (word.Extra * word.Size);
            word.Aside = left ? -aside : aside;
            word.Label.rectTransform.localRotation = Quaternion.Euler(0f, 0f, left ? HitWordTilt : -HitWordTilt);
            word.Root.gameObject.SetActive(true);
            PlaceHitWord(word);
        }

        void UpdateHitWords()
        {
            bool resultShown = _result.activeSelf || (_trainingDone != null && _trainingDone.activeSelf);
            foreach (HitWord word in _hitWords)
            {
                if (!word.Root.gameObject.activeSelf)
                {
                    continue;
                }

                word.Age += Time.deltaTime;
                if (resultShown || word.Age >= HitWordSeconds || !PlaceHitWord(word))
                {
                    word.Root.gameObject.SetActive(false);
                }
            }
        }

        /// <summary>Puts the word over its monster and animates it; false when its place is off the screen.</summary>
        bool PlaceHitWord(HitWord word)
        {
            Vector3 screen = View.MainCamera.WorldToScreenPoint(word.World);
            if (screen.z < 0f || screen.x < 120f || screen.x > Screen.width - 120f || screen.y < 60f || screen.y > Screen.height - 60f)
            {
                return false;
            }

            float t = Mathf.Clamp01(word.Age / HitWordSeconds);
            bool still = SignMotion.Reduced;
            word.Root.position = new Vector3(screen.x, screen.y, 0f);
            word.Label.rectTransform.anchoredPosition = new Vector2(word.Aside, 0f);

            // A pop: drawn large, then settling to its size; it fades over the last third.
            float pop = still ? 1f : Mathf.Lerp(HitWordPopScale, 1f, Mathf.Clamp01(word.Age / HitWordPopSeconds));
            float size = word.Size * pop;
            word.Label.rectTransform.localScale = new Vector3(size * word.Fit, size * word.Fit, 1f);
            float fade = Mathf.Clamp01((1f - t) * 3f);
            Color colour = word.Label.color;
            colour.a = fade;
            word.Label.color = colour;

            // The stars burst out of the word and fade as they go.
            float reach = still ? HitStarFar * 0.6f : Mathf.Lerp(HitStarNear, HitStarFar, 1f - ((1f - t) * (1f - t)));
            for (int s = 0; s < word.Stars.Length; s++)
            {
                Image star = word.Stars[s];
                Vector2 direction = word.StarDirections[s];
                star.rectTransform.anchoredPosition = new Vector2(word.Aside, 0f) + (new Vector2(direction.x * (reach + word.Extra), direction.y * reach) * word.Size);
                float starSize = word.Size * (s % 2 == 0 ? 1f : 0.7f);
                star.rectTransform.localScale = new Vector3(starSize, starSize, 1f);
                star.rectTransform.localRotation = Quaternion.Euler(0f, 0f, still ? 0f : t * (s % 2 == 0 ? 160f : -160f));
                Color starColour = star.color;
                starColour.a = Mathf.Clamp01((1f - t) * 2f);
                star.color = starColour;
            }

            return true;
        }
    }
}
