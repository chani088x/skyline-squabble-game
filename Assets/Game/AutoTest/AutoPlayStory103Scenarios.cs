#if AUTOTEST
using System.Collections;
using SkylineSquabble.App;
using SkylineSquabble.Gameplay;
using UnityEngine;
using UnityEngine.UI;

namespace SkylineSquabble.AutoTest
{
    /// <summary>
    /// Story 103, no map, no tag over the opponent and no "dodge" sign; the sea plate says the sea is coming.
    /// <c>no-map</c>: a single match's HUD, with the opponent in front and behind, and the sea plate's words before
    /// a rise and none while the water rises. <c>no-map-training</c>: the training ground's HUD and its task sign.
    /// <c>no-map-net-host</c> and <c>no-map-net-client</c>: both players' HUDs in a room. Each also runs with
    /// <c>touch=1</c>, the phone's controller, and then names its pictures "phone-".
    /// </summary>
    public sealed partial class AutoPlayDriver
    {
        // The HUD pieces story 103 took away: none of them may be found again.
        static readonly string[] RemovedHudNames =
        {
            "Hud_Minimap", "Hud_MinimapRim", "Hud_MinimapRing", "Map", "MapPivot", "SelfArrow", "FoeDot", "ItemDot",
            "Hud_FoePlate", "Hud_FoeMarker", "Hud_FoeArrow", "Hud_FoeColour", "Hud_ThreatSign", "Hud_ThreatLabel", "Hud_ThreatArrow",
            "MinimapCamera"
        };

        // The room the sea plate leaves round its words, at the least, in screen pixels at 1280x720.
        const float SeaPlateMargin = 8f;

        string NoMapShot(string name) => (Ui.TouchActive ? "phone-" : string.Empty) + name;

        /// <summary>Checks that nothing of the map, the opponent's tag or the warning sign exists, shown or hidden.</summary>
        void CheckNoMapPieces(string where)
        {
            int found = 0;
            foreach (Transform piece in FindObjectsByType<Transform>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                // A round's own map is a scene whose root is called "Map" as well (story 118): it is no piece of the HUD.
                bool roundsMap = piece.GetComponent<SkylineSquabble.Presentation.MapScene>() != null;
                if (System.Array.IndexOf(RemovedHudNames, piece.name) >= 0 && !roundsMap)
                {
                    found++;
                    Log("still there: " + piece.name + " under " + (piece.parent != null ? piece.parent.name : "the scene"));
                }
            }

            Check(found == 0, where + ": no map, no tag or arrow over the opponent and no warning sign (" + found + " found)");
        }

        IEnumerator NoMapScenario()
        {
            Flow.AiCreated += brain => brain.Passive = true;
            yield return StartSingleAndFight();
            GameConfig game = Flow.Config;
            GameSimulation sim = Flow.Session.Simulation;
            game.GroundItemMax = 0;
            yield return WaitSeconds(0.6f);
            CheckNoMapPieces("single match");
            Check(IsShown("Hud_Crosshair"), "the crosshair stays");
            CheckUiFitsScreen("single match HUD without the map");
            yield return Screenshot(NoMapShot("01-single-match-hud"));

            // The opponent behind: nothing points at it.
            Vector2 toFoe = SimFoe.Position - SimMe.Position;
            Flow.LocalInput.ResetLook((Mathf.Atan2(toFoe.x, toFoe.y) * Mathf.Rad2Deg) + 180f);
            yield return WaitSeconds(0.4f);
            CheckNoMapPieces("opponent behind");
            yield return Screenshot(NoMapShot("02-opponent-behind"));

            // Before the first rise: the plate says the sea is coming, with the seconds, and is as wide as that.
            SeaStage first = game.SeaStages[0];
            sim.SetSecondsLeft(first.StartsAt + (game.SeaWarnSeconds * 0.5f) + 0.5f);
            yield return WaitSeconds(0.4f);
            int seconds = Mathf.CeilToInt(sim.PhaseTimer - first.StartsAt);
            string expected = string.Format(Strings.SeaRisingFormat, seconds);
            Check(IsShown("Hud_SeaPlate") && Ui.SeaRiseText == expected, "before the rise the sea plate says '" + expected + "': '" + Ui.SeaRiseText + "'");
            Text label = MenuFind("Hud_SeaRise").GetComponent<Text>();
            float scale = label.resizeTextForBestFit && label.fontSize > 0 ? (float)label.resizeTextMaxSize / label.fontSize : 1f;
            float words = label.preferredWidth * scale * label.canvas.scaleFactor;
            Rect plate = ScreenRect("Hud_SeaPlate");
            Check(plate.width >= words + SeaPlateMargin, "the plate is wider than its words: " + plate.width.ToString("F0") + " px round " + words.ToString("F0") + " px");
            Check(!plate.Overlaps(ScreenRect("Hud_TimerPlate")) && !plate.Overlaps(ScreenRect("Hud_NamePlate0")) && !plate.Overlaps(ScreenRect("Hud_NamePlate1")),
                "and clear of the clock and the name plates: " + plate);
            if (Ui.TouchActive)
            {
                CheckTouchPartsApart("sea warning", "Hud_SeaPlate", "Hud_TimerPlate", "Hud_NamePlate0", "Hud_NamePlate1");
            }

            CheckUiFitsScreen("sea warning");
            yield return Screenshot(NoMapShot("03-sea-warning"));

            // While the water rises: nothing is counted.
            sim.SetSecondsLeft(first.StartsAt - (first.Seconds * 0.5f));
            yield return WaitSeconds(0.4f);
            Check(sim.Sea.Stage == 1 && !IsShown("Hud_SeaPlate") && Ui.SeaRiseText.Length == 0, "while the water rises the plate is gone: '" + Ui.SeaRiseText + "'");
            yield return Screenshot(NoMapShot("04-sea-rising-no-plate"));
        }

        IEnumerator NoMapTrainingScenario()
        {
            yield return EnterTraining("Btn_Training");
            yield return WaitSeconds(0.4f);
            CheckNoMapPieces("training ground");
            Rect taskSign = ScreenRect("Quest_Panel");
            Check(taskSign.xMin < Screen.width * 0.25f && taskSign.yMin > Screen.height * 0.2f, "the task sign stays on the left: " + taskSign);
            if (Ui.TouchActive)
            {
                Check(taskSign.yMin > ScreenRect("Touch_StickBase").yMax, "above the stick: " + taskSign + " and " + ScreenRect("Touch_StickBase"));
            }

            CheckUiFitsScreen("training HUD without the map");
            yield return Screenshot(NoMapShot("05-training-hud"));
        }

        IEnumerator NoMapNetScenario(bool isHost)
        {
            yield return WaitSeconds(1.5f);
            yield return isHost ? ClickButton("Btn_Host") : JoinByAddress();
            yield return WaitUntil(() => IsFighting, 40f, CheckerPhaseFighting);
            yield return WaitSeconds(1f);
            CheckNoMapPieces(isHost ? "room host" : "room guest");
            Check(IsShown("Hud_Crosshair"), "the crosshair stays");
            CheckUiFitsScreen("room HUD without the map");
            yield return Screenshot(NoMapShot(isHost ? "06-room-host-hud" : "07-room-guest-hud"));

            // Both stay until the other has looked.
            yield return WaitSeconds(3f);
        }
    }
}
#endif
