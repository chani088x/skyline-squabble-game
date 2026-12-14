#if AUTOTEST
using System.Collections;
using SkylineSquabble.App;
using SkylineSquabble.Gameplay;
using SkylineSquabble.Presentation;
using SkylineSquabble.UI;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace SkylineSquabble.AutoTest
{
    /// <summary>
    /// <c>shoulder-side</c> (story 124, the feedback session's 2026-12-07 items 4 and 13, "버튼말고 설정에서 바꾸도록
    /// 해"): the settings' general tab has a row for the water gun's shoulder, left at first; a slider's fill there is
    /// a pink pill with a dark line round it and a lighter top. With the right shoulder chosen (and saved), a hammer is
    /// still in the right hand, but the water gun is in the left: the view comes in over the right shoulder, the
    /// monster stands left of the crosshair with the gun clear of it, and the stream still flies straight to an
    /// opponent ahead. Chosen back from the match's settings, the view and the gun go back to where they were.
    /// A picture of each.
    /// </summary>
    public sealed partial class AutoPlayDriver
    {
        // Where across a slider's fill its colours are read, from its left end, clear of the round end and the knob.
        const float SliderFillReadAcross = 0.35f;

        // Where up the fill its face and its lighter top are read, in half-heights from its middle.
        const float SliderFillFaceAt = -0.4f;
        const float SliderFillTopAt = 0.45f;

        // How near a colour read off the screen must be to the one drawn, and how much darker than the face the line is.
        const float SliderFillColourSlack = 0.08f;
        const float SliderFillLineDarker = 0.2f;

        // How far along a slider the fill is drawn for its picture.
        const float SliderFillShown = 0.7f;

        static float Brightness(Color colour)
        {
            return (colour.r + colour.g + colour.b) / 3f;
        }

        static bool NearColour(Color a, Color b)
        {
            return Mathf.Abs(a.r - b.r) < SliderFillColourSlack && Mathf.Abs(a.g - b.g) < SliderFillColourSlack && Mathf.Abs(a.b - b.b) < SliderFillColourSlack;
        }

        /// <summary>The arm the local monster's weapon is drawn in, by its name, or "none".</summary>
        string WeaponHand()
        {
            Transform weapon = View.HeldWeapons.HeldBy(View.LocalSlot);
            return weapon == null ? "none" : weapon.parent == MyView.ArmLeft ? "left" : weapon.parent == MyView.ArmRight ? "right" : weapon.parent.name;
        }

        /// <summary>
        /// Reads a slider's fill off the screen: its own picture, the face pink, the part over the middle a lighter
        /// pink, and a dark line along its top edge.
        /// </summary>
        IEnumerator CheckSliderFill(string sliderName)
        {
            GameObject slider = MenuFind(sliderName);
            Transform fillAt = slider != null ? slider.transform.Find("FillArea/Fill") : null;
            if (fillAt == null)
            {
                Fail("no fill in " + sliderName);
                yield break;
            }

            var fill = fillAt.GetComponent<Image>();
            var corners = new Vector3[4];
            fill.rectTransform.GetWorldCorners(corners);
            float half = (corners[2].y - corners[0].y) * 0.5f;
            float middle = (corners[0].y + corners[2].y) * 0.5f;
            int across = Mathf.RoundToInt(Mathf.Lerp(corners[0].x, corners[2].x, SliderFillReadAcross));
            yield return new WaitForEndOfFrame();
            Texture2D screen = ScreenCapture.CaptureScreenshotAsTexture();
            Color face = screen.GetPixel(across, Mathf.FloorToInt(middle + (half * SliderFillFaceAt)));
            Color top = screen.GetPixel(across, Mathf.FloorToInt(middle + (half * SliderFillTopAt)));

            // The line is a pixel or two wide on a small screen: the darkest of the fill's own rows from the top of its
            // face up to its edge (the track's line, a little above the fill, is not one of them). The rows logged run
            // from just under the fill to just over it.
            Color line = Color.white;
            var rows = new System.Text.StringBuilder();
            for (int y = Mathf.FloorToInt(middle - half) - 1; y <= Mathf.CeilToInt(middle + half) + 1; y++)
            {
                Color at = screen.GetPixel(across, y);
                rows.Append(rows.Length > 0 ? " " : string.Empty).Append(Brightness(at).ToString("F2"));
                float rowMiddle = y + 0.5f;
                if (rowMiddle > middle + (half * (1f - (SliderFill.LineShare * 1.5f))) && rowMiddle < middle + half && Brightness(at) < Brightness(line))
                {
                    line = at;
                }
            }

            Destroy(screen);
            Log("[fill] " + sliderName + ": " + (half * 2f).ToString("F1") + " px high on the screen, drawn " + fill.rectTransform.rect.height.ToString("F1") + " high; face " + face + ", top " + top + ", line " + line
                + "; brightness up the fill: " + rows);
            Check(fill.sprite != null && fill.sprite.name == "SliderFill", "the fill is a picture of its own: " + (fill.sprite != null ? fill.sprite.name : "none"));
            Check(Mathf.Abs(fill.rectTransform.rect.height - SliderFill.Height) < 0.5f, "it is drawn at the height its picture is made for: " + fill.rectTransform.rect.height.ToString("F1"));
            Check(NearColour(face, SliderFill.FaceColour), "the fill's face is pink: " + face);
            Check(NearColour(top, SliderFill.TopColour) && Brightness(top) > Brightness(face), "its upper part is a lighter pink: " + top);
            Check(Brightness(line) < Brightness(face) - SliderFillLineDarker, "a dark line runs along its top edge: " + line);
        }

        IEnumerator ShoulderSideScenario()
        {
            // On the menu: the settings' row, and a slider's fill.
            yield return WaitSeconds(1f);
            yield return ClickButton("Btn_Settings");
            yield return WaitSeconds(0.2f);
            GameCamera rig = View.CameraRig;
            Check(GameObject.Find("Btn_AimShoulder") != null, "the settings' general tab has a row for the water gun's shoulder");
            Check(Ui.SettingValueText("Btn_AimShoulder") == Strings.ShoulderLeft, "the left shoulder is the one chosen at first: " + Ui.SettingValueText("Btn_AimShoulder"));
            Check(!Flow.Settings.AimShoulderRight && !rig.AimOnRight && !View.HeldWeapons.GunOnLeft, "and the view and the gun's hand are as they were made");
            yield return ClickSlider("Slider_Sensitivity", SliderFillShown);
            yield return WaitSeconds(0.1f);
            yield return CheckSliderFill("Slider_Sensitivity");
            CheckUiFitsScreen("settings with the shoulder row");
            yield return Screenshot("01-settings-shoulder-row");

            yield return ClickButton("Btn_AimShoulder");
            yield return WaitSeconds(0.1f);
            Check(Flow.Settings.AimShoulderRight && Ui.SettingValueText("Btn_AimShoulder") == Strings.ShoulderRight, "the right shoulder is chosen: " + Ui.SettingValueText("Btn_AimShoulder"));
            Check(GameSettings.Load().AimShoulderRight, "and it is saved");
            Check(rig.AimOnRight && View.HeldWeapons.GunOnLeft, "the view and the gun's hand take it at once");
            yield return Screenshot("02-right-shoulder-chosen");
            yield return ClickButton("Btn_CloseSettings");

            // In a match: a hammer is still the right hand's.
            yield return StartPassiveSingle();
            SetUpBlocked();
            GameConfig game = Flow.Config;
            GameSimulation sim = Flow.Session.Simulation;
            int foe = 1 - View.LocalSlot;
            yield return StandInTheOpen();
            Vector2 ahead = Ahead();
            Vector2 stand = SimMe.Position;
            Vector2 foeAt = stand + (ahead * ShoulderFoeAhead);
            var onTheFoe = new Vector3(foeAt.x, ShoulderBodyHeight, foeAt.y);
            sim.SpawnGroundItem(GroundItemKind.Hammer, stand);
            yield return WaitUntil(() => SimMe.Weapon == (int)GroundItemKind.Hammer, 2f, "picked the hammer up");
            yield return WaitSeconds(0.3f);
            Check(WeaponHand() == "right", "with the right shoulder chosen a hammer is still in the right hand: " + WeaponHand());
            Check(rig.ShoulderShown == 0f, "and the view stays the plain one: " + rig.ShoulderShown.ToString("F2"));
            yield return PressDrop();
            yield return WaitUntil(() => SimMe.Weapon == MonsterState.NoItem, 1f, "threw the hammer away");

            // The water gun: in the left hand, the view over the right shoulder.
            sim.SpawnGroundItem(GroundItemKind.WaterGun, stand);
            yield return WaitUntil(() => SimMe.Weapon == (int)GroundItemKind.WaterGun, 2f, "picked the water gun up");
            yield return LookAtPoint(onTheFoe, stand, foeAt, ShoulderLookSeconds + 0.5f);
            Vector3 monster = MonsterOnScreen();
            Vector2 crosshair = CrosshairOnScreen();
            Rect gun = GunOnScreen();
            Log("[shoulder-side] right shoulder: monster at " + monster.x.ToString("F2") + " across, crosshair at " + crosshair.ToString("F2") + ", the gun " + gun.ToString("F2") + " in the " + WeaponHand() + " hand");
            Check(rig.ShoulderShown == 1f && Flow.LocalInput.AimStraight, "with the gun the view is all the way over the shoulder: " + rig.ShoulderShown.ToString("F2"));
            Check(monster.z > 0f && monster.x < 1f - ShoulderMonsterRightOf, "the monster stands left of the crosshair: " + monster.x.ToString("F2"));
            Check((crosshair - new Vector2(0.5f, 0.5f)).magnitude < ShoulderCentreSlack, "the crosshair is in the middle: " + crosshair.ToString("F2"));
            Check(WeaponHand() == "left", "the water gun is in the left hand: " + WeaponHand());
            Check(gun.width > 0f && gun.xMax < 0.5f - ShoulderGunClearance, "the gun in hand is clear of the crosshair, on its left: " + gun.ToString("F2"));
            yield return CheckViewOpen("the right shoulder view");
            yield return Screenshot("03-right-shoulder-view");

            // At the opponent ahead: the stream flies straight along the crosshair and splashes on its body.
            float health = SimFoe.Health;
            int starts = _blockedStarts;
            int landings = _blockedLandings;
            yield return PressAction();
            yield return PictureNearTheEnd(starts, landings, "04-stream-from-the-left-hand");
            yield return WaitUntil(() => _blockedLandings > landings, 3f, "the stream lands");
            yield return WaitSeconds(BlockedBurstDelay);
            yield return Screenshot("05-splash-on-the-opponent");
            float offBody = (_blockedLanding.A - foeAt).magnitude;
            Check(_blockedStart.Kind == SimEventKind.WaterFired && Mathf.Abs(_blockedStart.Value3) < 0.001f, "the stream flies straight: arc " + _blockedStart.Value3.ToString("F2"));
            Check(_blockedLanding.Kind == SimEventKind.WaterLanded && _blockedLanding.Other == foe, "it splashes on the opponent: " + _blockedLanding.Other);
            Check(SimFoe.Health < health - 0.01f, "the opponent is hurt: " + health.ToString("F0") + " to " + SimFoe.Health.ToString("F0"));
            Check(offBody <= game.MonsterRadius + game.WaterStreamRadius + ShoulderBodySlack, "on its body: " + offBody.ToString("F1") + " m from its middle");

            // From the match's own settings: the left shoulder again, and the gun back in the right hand.
            yield return PulseKey(Key.Escape);
            yield return WaitSeconds(0.3f);
            Check(GameObject.Find("Btn_AimShoulder") != null, "the row is in the match's settings too");
            yield return ClickButton("Btn_AimShoulder");
            yield return WaitSeconds(0.1f);
            Check(!Flow.Settings.AimShoulderRight && !GameSettings.Load().AimShoulderRight, "the left shoulder is chosen again, and saved");
            yield return Screenshot("06-chosen-in-the-match");
            yield return ClickButton("Btn_CloseSettings");
            yield return LookAtPoint(onTheFoe, stand, foeAt, ShoulderLookSeconds + 0.8f);
            monster = MonsterOnScreen();
            gun = GunOnScreen();
            Log("[shoulder-side] left shoulder again: monster at " + monster.x.ToString("F2") + " across, the gun " + gun.ToString("F2") + " in the " + WeaponHand() + " hand");
            Check(monster.z > 0f && monster.x > ShoulderMonsterRightOf, "the monster stands right of the crosshair again: " + monster.x.ToString("F2"));
            Check(WeaponHand() == "right", "the water gun is back in the right hand: " + WeaponHand());
            Check(gun.width > 0f && gun.xMin > 0.5f + ShoulderGunClearance, "and clear of the crosshair, on its right: " + gun.ToString("F2"));
            yield return Screenshot("07-left-shoulder-again");
            _lookTarget = null;
            View.EventRaised -= RecordBlocked;
        }
    }
}
#endif
