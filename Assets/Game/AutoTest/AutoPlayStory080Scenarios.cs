#if AUTOTEST
using System.Collections;
using SkylineSquabble.App;
using SkylineSquabble.Gameplay;
using SkylineSquabble.UI;
using UnityEngine;

namespace SkylineSquabble.AutoTest
{
    /// <summary>
    /// Story 080: maps. The solo set-up chooses the map ("City", then "Random", and round again) and the game
    /// is played on it; the room list chooses the map of a room opened there. A room's map in the online list is
    /// covered by story 090's "room-host" and "room-join".
    /// </summary>
    public sealed partial class AutoPlayDriver
    {
        IEnumerator MapsScenario()
        {
            yield return WaitSeconds(1.5f);
            GameConfig game = Flow.Config;
            Check(game.MapCount == 1 && game.ActiveMap != null && game.ActiveMap.Id == "city", "one map, the city: " + (game.ActiveMap != null ? game.ActiveMap.Id : "none"));

            // The solo set-up: the map row.
            yield return ClickButton("Btn_SoloSetup");
            yield return WaitSeconds(0.3f);
            Check(UiText("Label_SoloMap") == Strings.MapName(game.ActiveMap), "the solo set-up offers the map, the city first: " + UiText("Label_SoloMap"));
            CheckUiFitsScreen("solo setup with the map");
            yield return Screenshot("01-solo-map");
            yield return ClickButton("Btn_SoloMapNext");
            Check(UiText("Label_SoloMap") == Strings.MapRandom && Flow.Settings.MapChoice == MapChoice.Random, "then any map at random: " + UiText("Label_SoloMap"));
            yield return Screenshot("02-solo-random");
            yield return ClickButton("Btn_SoloStart");
            yield return WaitUntil(() => IsFighting, 15f, CheckerPhaseFighting);
            // The city's buildings and, since story 081, its towers as huge buildings: the same world as before the start.
            Check(game.ActiveMapIndex == 0 && Flow.Session.Simulation.Buildings.Length == game.BuildLayout().Length, "random with one map plays the city, without building the world again: " + Flow.Session.Simulation.Buildings.Length + " of " + game.BuildLayout().Length);
            Flow.ReturnToMenu();
            yield return WaitUntil(() => Flow.State == AppState.Menu, 5f, "back on the menu");
            Flow.Settings.MapChoice = 0;

            // The room list: the map of a room opened here.
            Ui.SelectModeForTesting(MenuMode.Versus2);
            yield return null;
            yield return ClickButton("Btn_Find");
            yield return WaitUntil(() => Flow.State == AppState.FindingRooms, 3f, "room list open");
            yield return WaitSeconds(0.4f);
            Check(UiText("Label_RoomMap") == Strings.MapName(game.ActiveMap), "the room list offers the map of a room opened here: " + UiText("Label_RoomMap"));
            CheckUiFitsScreen("room list with the map");
            yield return Screenshot("03-rooms-map");
        }
    }
}
#endif
