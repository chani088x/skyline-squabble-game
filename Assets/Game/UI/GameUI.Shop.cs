using SkylineSquabble.App;
using SkylineSquabble.Gameplay;
using SkylineSquabble.Presentation;
using UnityEngine;
using UnityEngine.UI;

namespace SkylineSquabble.UI
{
    /// <summary>
    /// The shop and the battle pass (story 050). Both are screens only: the user chose to have them
    /// drawn (canvas boards V2Shop and BattlePass) and marked "준비 중", with nothing to buy or
    /// collect yet. There are no gems in the game, so nothing here changes anything. The battle
    /// pass's level and bar show the experience rounds have brought (story 051).
    /// </summary>
    public sealed partial class GameUI
    {
        const int ShopCards = 4;
        const int PassTiers = 7;

        GameObject _shop;
        GameObject _battlePass;
        Text _passLevel;
        Text _passNumbers;
        Image _passFill;
        readonly Button[] _shopTabs = new Button[3];
        readonly GameObject[] _shopCards = new GameObject[ShopCards];
        readonly Text[] _shopNames = new Text[ShopCards];
        readonly Image[] _shopPictures = new Image[ShopCards];
        int _shopTab;

        /// <summary>Where the shop's tabs stand: under the title plate's shadow, clear of the cards (story 054).</summary>
        const float ShopTabY = 222f;

        bool ShopOpen => _shop.activeSelf;

        bool BattlePassOpen => _battlePass.activeSelf;

        void BuildShop()
        {
            _shop = CreateScreen("Shop", Scrim);
            Transform card = CreateBoard(_shop, "ShopCard", new Vector2(WindowWidth, 800f), Strings.Shop, out Text _);

            string[] tabs = { Strings.LookHat, Strings.LookDance, Strings.PodiumWord };
            for (int i = 0; i < tabs.Length; i++)
            {
                int tab = i;
                _shopTabs[i] = CreateChip(card, "Btn_ShopTab" + i, tabs[i], 34, Center, new Vector2(-560f + (i * 210f), ShopTabY), new Vector2(190f, 64f), () => ShowShopTab(tab));
            }

            for (int i = 0; i < ShopCards; i++)
            {
                Image plate = CreateStickerPlate(card, "Shop_Item" + i, Center, new Vector2(-495f + (i * 330f), -88f), new Vector2(300f, 486f), StickerCream, 0.5f);
                Image picture = CreatePlate(plate.transform, "Picture", Center, new Vector2(0f, 92f), new Vector2(248f, 250f), StickerTint);
                picture.pixelsPerUnitMultiplier = 0.7f;
                _shopPictures[i] = CreateIcon(picture.transform, "Icon", UiArt.Get("icon-crown"), Center, Vector2.zero, new Vector2(150f, 150f), Color.white);
                _shopPictures[i].preserveAspect = true;
                _shopNames[i] = CreateText(plate.transform, string.Empty, 40, StickerInk, Center, new Vector2(0f, -82f), new Vector2(270f, 54f), false);
                ShrinkToFit(_shopNames[i], 266f, 22);

                // The price: a gem and a dash, since nothing has a price yet.
                Image price = CreatePlate(plate.transform, "Price", Center, new Vector2(0f, -170f), new Vector2(220f, 70f), StickerRim);
                price.pixelsPerUnitMultiplier = 1f;
                CreateIcon(price.transform, "Gem", UiArt.Get("icon-gem"), Center, new Vector2(-50f, 2f), new Vector2(50f, 50f), Color.white);
                CreateText(price.transform, "-", 40, StickerMuted, Center, new Vector2(24f, 0f), new Vector2(90f, 50f), false);
                _shopCards[i] = plate.gameObject;
            }

            Text soon = CreateComingSoon(card, Center, new Vector2(470f, ShopTabY));
            soon.name = "Shop_Soon";
            CreateBackArrow(_shop, "Btn_CloseShop", CloseShop);
            ShowShopTab(0);
            _shop.SetActive(false);
        }

        /// <summary>Shows one kind of thing on the shop's cards: hats, dances or podiums.</summary>
        void ShowShopTab(int tab)
        {
            _shopTab = tab;
            for (int i = 0; i < _shopTabs.Length; i++)
            {
                SetChipOn(_shopTabs[i], i == tab);
            }

            // What the game has of each kind: every hat but "none", every dance, the one podium.
            string[] names = tab == 0 ? Strings.HatNames : tab == 1 ? Strings.DanceNames : new[] { Strings.PodiumWord };
            int first = tab == 0 ? 1 : 0;
            Sprite picture = UiArt.Get(tab == 0 ? "icon-crown" : tab == 1 ? "icon-jump" : "icon-star");
            for (int i = 0; i < ShopCards; i++)
            {
                bool shown = first + i < names.Length;
                SetActive(_shopCards[i], shown);
                if (shown)
                {
                    _shopNames[i].text = names[first + i];
                    _shopPictures[i].sprite = picture;
                }
            }
        }

        void OpenShop()
        {
            _shop.SetActive(true);
            Audio.Play(AudioDirector.Cue.UiOpen);
        }

        void CloseShop()
        {
            _shop.SetActive(false);
            Audio.Play(AudioDirector.Cue.UiClose);
        }

        void BuildBattlePass()
        {
            _battlePass = CreateScreen("BattlePass", Scrim);
            Transform screen = _battlePass.transform;
            var top = new Vector2(0.5f, 1f);
            CreateTitlePlate(screen, "Ribbon", Strings.BattlePass, top, new Vector2(0f, PageTitleY), 780f, UiNavy);

            // The season's line: its name, the level and the bar to the next one, from the experience the
            // rounds have brought (story 051). The rewards are still not in the game.
            Image line = CreateStickerPlate(screen, "Pass_Season", top, new Vector2(0f, -342f), new Vector2(1560f, 126f), StickerCream, 0.4f);
            CreateInkTag(line.transform, "Tag_Season", string.Format(Strings.SeasonFormat, 1), 30, new Vector2(0f, 0.5f), new Vector2(120f, 0f));
            _passLevel = CreateText(line.transform, string.Empty, 54, StickerInk, new Vector2(0f, 0.5f), new Vector2(330f, 4f), new Vector2(240f, 80f), false);
            _passLevel.name = "Pass_Level";
            _passFill = CreateStickerBar(line.transform, Center, new Vector2(20f, 0f), new Vector2(660f, 44f), CharacterTheme.RingYellow, "Pass_Fill", out Image _);
            _passFill.transform.parent.parent.GetComponent<Shadow>().enabled = false;
            _passNumbers = CreateText(line.transform, string.Empty, 30, StickerInk, Center, new Vector2(20f, 0f), new Vector2(620f, 40f), false);
            _passNumbers.name = "Pass_Experience";
            Text soon = CreateComingSoon(line.transform, new Vector2(1f, 0.5f), new Vector2(-190f, 0f));
            soon.name = "Pass_Soon";

            // The rewards, level after level to the right, none of them reached.
            Image rail = CreateStickerPlate(screen, "Pass_Rail", Center, new Vector2(0f, -306f), new Vector2(1760f, 40f), StickerCream, 1.8f);
            rail.GetComponent<Shadow>().enabled = false;
            string[] labels = { Strings.LookHat, Strings.PassEmote, Strings.PodiumWord, Strings.LookDance, Strings.PassNameTag };
            string[] icons = { "icon-crown", "icon-heart", "icon-star", "icon-jump", "icon-player" };
            for (int i = 0; i < PassTiers; i++)
            {
                float x = -810f + (i * 270f);
                // Not reached: a solid card with its picture and name faded, so nothing behind shows through it (story 052).
                Image reward = CreateStickerPlate(screen, "Pass_Tier" + (i + 1), Center, new Vector2(x, -81f), new Vector2(225f, 294f), StickerCream, 0.5f);
                CreateIcon(reward.transform, "Icon", UiArt.Get(icons[i % icons.Length]), Center, new Vector2(0f, 40f), new Vector2(126f, 126f), new Color(1f, 1f, 1f, 0.45f)).preserveAspect = true;
                Text label = CreateText(reward.transform, labels[i % labels.Length], 38, StickerMuted, Center, new Vector2(0f, -84f), new Vector2(200f, 50f), false);
                ShrinkToFit(label, 196f, 20);
                var group = reward.gameObject.AddComponent<CanvasGroup>();
                group.blocksRaycasts = false;

                Image node = CreateIcon(screen, "Pass_Node" + (i + 1), _circle, Center, new Vector2(x, -306f), new Vector2(84f, 84f), StickerInk);
                CreateIcon(node.transform, "Face", _circle, Center, Vector2.zero, new Vector2(70f, 70f), StickerCream);
                CreateText(node.transform, (i + 1).ToString(), 38, StickerInk, Center, Vector2.zero, new Vector2(70f, 60f), false);
            }

            CreateBackArrow(_battlePass, "Btn_CloseBattlePass", CloseBattlePass);
            _battlePass.SetActive(false);
        }

        void OpenBattlePass()
        {
            int total = Flow.Settings.Experience;
            int into = PlayerExperience.IntoLevel(total);
            _passLevel.text = string.Format(Strings.LevelFormat, PlayerExperience.LevelOf(total));
            _passNumbers.text = string.Format(Strings.ExperienceProgressFormat, into, PlayerExperience.PerLevel);
            SetBar(_passFill, into / (float)PlayerExperience.PerLevel, false);
            _battlePass.SetActive(true);
            Audio.Play(AudioDirector.Cue.UiOpen);
        }

        void CloseBattlePass()
        {
            _battlePass.SetActive(false);
            Audio.Play(AudioDirector.Cue.UiClose);
        }
    }
}
