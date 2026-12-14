using SkylineSquabble.App;
using SkylineSquabble.Gameplay;
using SkylineSquabble.Networking;
using UnityEngine;
using UnityEngine.UI;

namespace SkylineSquabble.UI
{
    /// <summary>
    /// What the screens say for a game of up to four players (2026-11-28 improvements, phase 4): who
    /// is shown on the result, the score line and the rematch line. The HUD's rows for every player
    /// are in GameUI.HudDraft.cs since story 050.
    /// </summary>
    public sealed partial class GameUI
    {
        readonly GameObject[] _statGroups = new GameObject[NetProtocol.MaxPlayers];

        /// <summary>Shows a plate of numbers for every monster in the game, and none for the seats it does not have.</summary>
        void ShowStatPlates(int count)
        {
            for (int slot = 0; slot < NetProtocol.MaxPlayers; slot++)
            {
                if (_statGroups[slot] != null)
                {
                    SetActive(_statGroups[slot], slot < count);
                }
            }
        }

        /// <summary>The round's score for every player: two as "A 1 : 0 B", more as "A 1 · B 0 · C 2".</summary>
        string ScoreLine(int count)
        {
            NetSession session = Flow.Session;
            if (count <= 2)
            {
                return string.Format(Strings.SessionScoreFormat, Flow.DisplayName(0), session.Wins(0), session.Wins(1), Flow.DisplayName(1));
            }

            var line = new System.Text.StringBuilder();
            for (int slot = 0; slot < count; slot++)
            {
                if (slot > 0)
                {
                    line.Append(Strings.ScoreSeparator);
                }

                line.Append(Flow.DisplayName(slot)).Append(' ').Append(session.Wins(slot));
            }

            return line.ToString();
        }

        /// <summary>
        /// What the rematch line says: nothing until someone has asked; then, for the player who asked,
        /// that the others are awaited; for one who has not, that the others want another.
        /// </summary>
        string RematchLine(in Snapshot snapshot)
        {
            int local = 1 << View.LocalSlot;
            int needed = Flow.Session != null ? Flow.Session.RematchVotesNeeded : 0;
            int others = snapshot.RematchVotes & needed & ~local;
            if ((snapshot.RematchVotes & local) != 0)
            {
                return Strings.RematchWaiting;
            }

            return others != 0 ? Strings.RematchOpponentReady : string.Empty;
        }
    }
}
