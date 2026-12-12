using System;
using System.Collections.Generic;

namespace ProjectHB.PvP
{
    public enum Team { Blue, Red }
    public enum TeamDeathmatchPhase { RoundSetup, Combat, RoundComplete, MatchComplete }

    public sealed class TeamDeathmatch
    {
        private readonly Dictionary<int, Team> players = new Dictionary<int, Team>();
        private readonly HashSet<long> eliminations = new HashSet<long>();
        private readonly HashSet<int> eliminatedPlayers = new HashSet<int>();
        private readonly int[] teamSizes = new int[2];
        private readonly int[] roundKills = new int[2];
        private readonly int[] roundsWon = new int[2];

        public TeamDeathmatch(int killsToWinRound, int totalRounds, IReadOnlyDictionary<int, Team> roster)
        {
            if (killsToWinRound < 1)
                throw new ArgumentOutOfRangeException(nameof(killsToWinRound));
            if (totalRounds < 1)
                throw new ArgumentOutOfRangeException(nameof(totalRounds));
            if (roster == null)
                throw new ArgumentNullException(nameof(roster));

            foreach (KeyValuePair<int, Team> player in roster)
            {
                if (player.Value != Team.Blue && player.Value != Team.Red)
                    throw new ArgumentException("Every player must belong to the blue or red team.", nameof(roster));

                players.Add(player.Key, player.Value);
                teamSizes[(int)player.Value]++;
            }
            if (teamSizes[(int)Team.Blue] == 0 || teamSizes[(int)Team.Red] == 0)
                throw new ArgumentException("Both teams need at least one player.", nameof(roster));

            KillsToWinRound = killsToWinRound;
            TotalRounds = totalRounds;
        }

        public int KillsToWinRound { get; }
        public int TotalRounds { get; }
        public int Round { get; private set; } = 1;
        public TeamDeathmatchPhase Phase { get; private set; } = TeamDeathmatchPhase.RoundSetup;
        public Team? RoundWinner { get; private set; }
        public Team? MatchWinner { get; private set; }

        public int GetRoundKills(Team team) => roundKills[(int)team];
        public int GetRoundsWon(Team team) => roundsWon[(int)team];

        public bool TryStartRound()
        {
            if (Phase != TeamDeathmatchPhase.RoundSetup)
                return false;

            Phase = TeamDeathmatchPhase.Combat;
            return true;
        }

        public bool TryRecordElimination(int round, long eliminationId, int attackerId, int victimId)
        {
            if (Phase != TeamDeathmatchPhase.Combat || round != Round || eliminationId < 1 ||
                !players.TryGetValue(attackerId, out Team attacker) ||
                !players.TryGetValue(victimId, out Team victim) || attacker == victim ||
                eliminatedPlayers.Contains(attackerId) || eliminatedPlayers.Contains(victimId) ||
                !eliminations.Add(eliminationId))
                return false;

            eliminatedPlayers.Add(victimId);
            int team = (int)attacker;
            roundKills[team]++;
            if (roundKills[team] == KillsToWinRound || roundKills[team] == teamSizes[(int)victim])
            {
                RoundWinner = attacker;
                roundsWon[team]++;
                if (Round == TotalRounds)
                {
                    int blueWins = GetRoundsWon(Team.Blue);
                    int redWins = GetRoundsWon(Team.Red);
                    if (blueWins != redWins)
                        MatchWinner = blueWins > redWins ? Team.Blue : Team.Red;
                    Phase = TeamDeathmatchPhase.MatchComplete;
                }
                else
                {
                    Phase = TeamDeathmatchPhase.RoundComplete;
                }
            }

            return true;
        }

        public bool TryPrepareNextRound()
        {
            if (Phase != TeamDeathmatchPhase.RoundComplete)
                return false;

            Round++;
            RoundWinner = null;
            Array.Clear(roundKills, 0, roundKills.Length);
            eliminations.Clear();
            eliminatedPlayers.Clear();
            Phase = TeamDeathmatchPhase.RoundSetup;
            return true;
        }
    }
}
