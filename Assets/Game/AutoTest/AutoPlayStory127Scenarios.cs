#if AUTOTEST
using System.Collections;
using SkylineSquabble.App;
using SkylineSquabble.Gameplay;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace SkylineSquabble.AutoTest
{
    /// <summary>
    /// Story 127: the three snacks are three toy foods (a donut, a burger, a cake), and the snack in the pouch is
    /// shown in a slot of the training ground's kind instead of the words at the bottom of the screen. With a
    /// snack the slot shows its picture, what it heals and the control that eats it; with none it stays, its
    /// picture pale. With a mouse it stands in the bottom right corner; on a touch screen (touch=1) clear of the
    /// on-screen controller.
    /// </summary>
    public sealed partial class AutoPlayDriver
    {
        static readonly string[] SnackPictures = { "snack-donut", "snack-burger", "snack-cake" };
        static readonly string[] SnackModelNames = { "SnackDonut", "SnackBurger", "SnackCake" };

        /// <summary>Every part of the on-screen controller a slot could be under.</summary>
        static readonly string[] SnackTouchParts = { "Touch_StickBase", "Touch_Action", "Touch_Jump", "Touch_Dash", "Touch_Cancel", "Touch_Slap", "Touch_Snack" };

        /// <summary>A pale picture is less than half there; a snack's own is all there.</summary>
        const float SnackPaleAlpha = 0.5f;
        const float SnackFullAlpha = 0.95f;

        /// <summary>The corner the slot stands in with a mouse: the last sixth of the width, the lowest fifth of the height.</summary>
        const float SnackCornerFromLeft = 5f / 6f;
        const float SnackCornerFromBottom = 1f / 5f;

        /// <summary>
        /// Where the three snacks are put for a look: on the open ground of the plaza in the middle of the map, in a
        /// row across the view of a monster standing at the plaza's corner. In metres.
        /// </summary>
        const float SnackRowFromCorner = 15.5f;
        const float SnackApartMetres = 8f;
        const float SnackCloseMetres = 11f;

        void SelectStory127(string scenario, ref IEnumerator routine)
        {
            switch (scenario)
            {
                case "snack-slot": routine = SnackSlotScenario(); break;
                case "snack-models": routine = SnackModelsScenario(); break;
            }
        }

        static Image SnackIcon()
        {
            GameObject found = GameObject.Find("Hud_SnackIcon");
            return found != null && found.activeInHierarchy ? found.GetComponent<Image>() : null;
        }

        static string SnackIconName()
        {
            Image icon = SnackIcon();
            return icon == null ? "(no picture)" : icon.sprite == null ? "(empty)" : icon.sprite.name + " at " + icon.color.a.ToString("F2");
        }

        /// <summary>The place on the screen of a shown part of the UI, or nothing when it is not shown.</summary>
        static bool SnackShownRect(string name, out Rect rect)
        {
            rect = default;
            GameObject found = GameObject.Find(name);
            if (found == null || !found.activeInHierarchy)
            {
                return false;
            }

            var corners = new Vector3[4];
            found.GetComponent<RectTransform>().GetWorldCorners(corners);
            rect = Rect.MinMaxRect(corners[0].x, corners[0].y, corners[2].x, corners[2].y);
            return true;
        }

        /// <summary>True when a shown part of the slot stands wholly inside the slot.</summary>
        static bool SnackInsideSlot(string name)
        {
            return SnackShownRect("Hud_SnackSlot", out Rect slot) && SnackShownRect(name, out Rect part)
                && part.xMin >= slot.xMin - 1f && part.xMax <= slot.xMax + 1f && part.yMin >= slot.yMin - 1f && part.yMax <= slot.yMax + 1f;
        }

        /// <summary>The names of the shown parts among those given that reach into the slot.</summary>
        static string SnackUnderSlot(string[] names)
        {
            return SnackUnder("Hud_SnackSlot", names);
        }

        /// <summary>The names of the shown parts among those given that reach into a shown piece of the HUD.</summary>
        static string SnackUnder(string piece, string[] names)
        {
            string under = string.Empty;
            if (!SnackShownRect(piece, out Rect slot))
            {
                return "(no " + piece + ")";
            }

            foreach (string name in names)
            {
                if (SnackShownRect(name, out Rect part) && part.Overlaps(slot))
                {
                    under += (under.Length > 0 ? ", " : string.Empty) + name;
                }
            }

            return under;
        }

        /// <summary>The slot, alone and on a touch screen: empty, with each snack, and after eating.</summary>
        IEnumerator SnackSlotScenario()
        {
            yield return StartPassiveSingle();
            GameConfig game = Flow.Config;

            // Nothing rises by itself here: the pouch is filled by hand.
            game.GroundItemFirstSeconds = 999f;
            game.GroundItemIntervalSeconds = 999f;
            yield return StandInTheOpen();

            Check(GameObject.Find("Hud_PouchPlate") == null, "the plate of words at the bottom of the screen is gone");
            Check(IsShown("Hud_SnackSlot"), "the slot stands with no snack in it");
            Image icon = SnackIcon();
            Check(icon != null && icon.sprite != null && icon.sprite.name == SnackPictures[0] && icon.color.a < SnackPaleAlpha, "its picture is pale: " + SnackIconName());
            Check(!IsShown("Hud_Pouch") && !IsShown("Hud_SnackKey"), "with nothing to eat it names no healing and no control");
            bool placed = SnackShownRect("Hud_SnackSlot", out Rect slot);
            bool onScreen = placed && slot.xMin >= 0f && slot.xMax <= Screen.width && slot.yMin >= 0f && slot.yMax <= Screen.height;
            if (Ui.TouchActive)
            {
                Check(onScreen && slot.yMax < Screen.height * SnackCornerFromBottom, "on a touch screen it stands at the bottom of the screen: " + slot);
                Check(IsShown("Touch_Action") && SnackUnderSlot(SnackTouchParts).Length == 0, "clear of the on-screen controller: under it \"" + SnackUnderSlot(SnackTouchParts) + "\"");
            }
            else
            {
                Check(onScreen && slot.xMin > Screen.width * SnackCornerFromLeft && slot.yMax < Screen.height * SnackCornerFromBottom, "it stands in the bottom right corner: " + slot);
            }

            yield return Screenshot("01-empty-slot");

            for (int size = 0; size < SnackPictures.Length; size++)
            {
                SimMe.Pouch = size;
                yield return WaitSeconds(0.4f);
                int heal = Mathf.RoundToInt(game.SnackHeals[size]);
                icon = SnackIcon();
                Check(icon != null && icon.sprite != null && icon.sprite.name == SnackPictures[size] && icon.color.a > SnackFullAlpha, "with the snack that heals " + heal + " the slot shows it: " + SnackIconName());
                Check(IsShown("Hud_Pouch") && UiText("Hud_Pouch") == "+" + heal, "and what it heals: " + UiText("Hud_Pouch"));
                string control = "[" + Flow.LocalInput.UseItemLabel + "]";
                Check(IsShown("Hud_SnackKey") && UiText("Hud_SnackKey") == control, "and the control that eats it, " + control + ": " + UiText("Hud_SnackKey"));
                Check(SnackInsideSlot("Hud_SnackIcon") && SnackInsideSlot("Hud_Pouch") && SnackInsideSlot("Hud_SnackKey"), "all three stand inside the slot");
                if (Ui.TouchActive)
                {
                    Check(IsShown("Touch_Snack") && SnackUnderSlot(SnackTouchParts).Length == 0, "the controller's snack button is beside it, not under it: under it \"" + SnackUnderSlot(SnackTouchParts) + "\"");
                }

                yield return Screenshot("0" + (size + 2) + "-" + SnackPictures[size]);
            }

            // With a toy in hand and a ticket, the row along the bottom is at its fullest: the slot is clear of it.
            SimMe.Weapon = (int)GroundItemKind.Hammer;
            SimMe.WeaponUses = game.HammerUses;
            SimMe.HasWheelTicket = true;
            yield return WaitSeconds(0.5f);
            string[] row = { "Hud_TankShotsPlate", "Hud_HandTimeDisc", "Hud_TicketPlate", "Hud_DashPlate" };
            Check(IsShown("Hud_TankShotsPlate") && IsShown("Hud_HandTimeDisc") && IsShown("Hud_TicketPlate") && SnackUnderSlot(row).Length == 0, "with a hammer and a ticket shown too, nothing of the row is under the slot: under it \"" + SnackUnderSlot(row) + "\"");
            if (Ui.TouchActive)
            {
                Check(SnackUnder("Hud_TicketPlate", SnackTouchParts).Length == 0, "the ticket is clear of the on-screen controller too: under it \"" + SnackUnder("Hud_TicketPlate", SnackTouchParts) + "\"");
                string[] others = { "Hud_TankShotsPlate", "Hud_HandTimeDisc", "Hud_SnackSlot" };
                Check(SnackUnder("Hud_TicketPlate", others).Length == 0, "and of the rest of the row: under it \"" + SnackUnder("Hud_TicketPlate", others) + "\"");
            }
            yield return Screenshot("05-with-hammer-and-ticket");
            SimMe.Weapon = MonsterState.NoItem;
            SimMe.WeaponUses = 0;
            SimMe.HasWheelTicket = false;

            // Eaten, the slot is empty again and stays.
            SimMe.Health = 40f;
            yield return PulseKey(Key.E);
            yield return WaitUntil(() => SimMe.Pouch == MonsterState.NoItem, game.SnackEatSeconds + 2f, "the snack is eaten");
            yield return WaitSeconds(0.4f);
            icon = SnackIcon();
            Check(IsShown("Hud_SnackSlot") && icon != null && icon.color.a < SnackPaleAlpha && !IsShown("Hud_Pouch") && !IsShown("Hud_SnackKey"), "eaten, the slot stays with its picture pale: " + SnackIconName());
            yield return Screenshot("06-eaten");
            yield return WaitSeconds(0.3f);
        }

        /// <summary>The three snacks on the ground side by side: each size its own model, and into the slot from the ground.</summary>
        IEnumerator SnackModelsScenario()
        {
            yield return StartPassiveSingle();
            GameConfig game = Flow.Config;
            GameSimulation sim = Flow.Session.Simulation;
            game.GroundItemFirstSeconds = 999f;
            game.GroundItemIntervalSeconds = 999f;

            // The plaza has open ground between its corner and its fountain: nothing stands between the monster at
            // the corner's crossing and a row of snacks across its view.
            float road = CityLayout.NearestRoad(0f);
            var corner = new Vector2(-Mathf.Abs(road), -Mathf.Abs(road));
            Vector2 ahead = -corner.normalized;
            var across = new Vector2(ahead.y, -ahead.x);
            Vector2 row = corner + (ahead * SnackRowFromCorner);
            SimFoe.Position = -corner * 3f;
            SimMe.Position = corner;
            var kinds = new[] { GroundItemKind.SnackSmall, GroundItemKind.SnackMedium, GroundItemKind.SnackLarge };
            var items = new GroundItem[kinds.Length];
            for (int i = 0; i < kinds.Length; i++)
            {
                items[i] = sim.SpawnGroundItem(kinds[i], row + (across * ((i - 1) * SnackApartMetres)));
            }

            AimAt(row);
            yield return WaitSeconds(1.6f);

            var meshes = new Mesh[kinds.Length];
            var sizes = new float[kinds.Length];
            for (int i = 0; i < kinds.Length; i++)
            {
                Transform body = View.GroundItems.BodyOf(items[i].Id);
                MeshFilter filter = body != null ? body.GetComponent<MeshFilter>() : null;
                meshes[i] = filter != null ? filter.sharedMesh : null;
                sizes[i] = body != null ? body.lossyScale.x : 0f;
                Check(meshes[i] != null && meshes[i].name == SnackModelNames[i], "the snack that heals " + game.SnackHeals[i] + " is drawn as " + SnackModelNames[i] + ": " + (meshes[i] != null ? meshes[i].name : "(nothing)"));
            }

            Check(meshes[0] != meshes[1] && meshes[1] != meshes[2] && meshes[0] != meshes[2], "three different models");
            Check(sizes[0] > 0f && sizes[0] < sizes[1] && sizes[1] < sizes[2], "the more a snack heals the larger it is drawn: " + sizes[0].ToString("F2") + ", " + sizes[1].ToString("F2") + ", " + sizes[2].ToString("F2"));
            yield return Screenshot("01-three-snacks");

            // Up close to each, for a look.
            for (int i = 0; i < kinds.Length; i++)
            {
                SimMe.Position = items[i].Position - (ahead * SnackCloseMetres);
                AimAt(items[i].Position);
                yield return WaitSeconds(1f);
                yield return Screenshot("0" + (i + 2) + "-" + SnackModelNames[i]);
            }

            // Walked over, the cake is in the pouch and in the slot.
            _lookTarget = null;
            SimMe.Position = items[2].Position;
            yield return WaitUntil(() => SimMe.Pouch != MonsterState.NoItem, 1.5f, "picked the cake up");
            yield return WaitSeconds(0.4f);
            Image icon = SnackIcon();
            Check(SimMe.Pouch == (int)GroundItemKind.SnackLarge && icon != null && icon.sprite != null && icon.sprite.name == SnackPictures[2], "picked up, the cake is in the slot: " + SnackIconName());
            yield return Screenshot("05-cake-in-the-slot");
            yield return WaitSeconds(0.3f);
        }
    }
}
#endif
