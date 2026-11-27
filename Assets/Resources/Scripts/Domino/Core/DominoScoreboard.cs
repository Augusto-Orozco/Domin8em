using System;
using System.Collections.Generic;

public sealed class DominoScoreboard
{
    private readonly int[] scores;
    private readonly int[] kills;
    private readonly bool[] eliminated;
    private int participantCount;
    private readonly List<int> winners = new List<int>();

    public int ScoreToWin { get; }
    public int PointsPerKill { get; }
    public int PlayerCount => scores.Length;
    public bool IsOver { get; private set; }
    public DominoGameEndReason EndReason { get; private set; }
    public IReadOnlyList<int> Winners => winners;

    public event Action<int> ScoreChanged;

    public DominoScoreboard(int playerCount, int scoreToWin, int pointsPerKill)
    {
        if (playerCount < 1)
        {
            throw new ArgumentOutOfRangeException(nameof(playerCount));
        }

        scores = new int[playerCount];
        kills = new int[playerCount];
        eliminated = new bool[playerCount];
        participantCount = playerCount;
        ScoreToWin = Math.Max(1, scoreToWin);
        PointsPerKill = Math.Max(1, pointsPerKill);
    }

    public int ParticipantCount => participantCount;

    public bool IsEliminated(int player) => IsValid(player) && eliminated[player];

    public bool IsParticipant(int player) => player >= 0 && player < participantCount;

    public void SetParticipants(int count)
    {
        participantCount = Math.Max(1, Math.Min(count, scores.Length));
    }

    public int AliveCount
    {
        get
        {
            int alive = 0;
            for (int player = 0; player < participantCount; player++)
            {
                if (!eliminated[player])
                {
                    alive++;
                }
            }

            return alive;
        }
    }

    public int GetScore(int player) => scores[player];
    public int GetKills(int player) => kills[player];

    public bool RegisterKill(int killer, int victim)
    {
        if (IsOver || !IsValid(killer) || !IsValid(victim) || killer == victim || eliminated[victim])
        {
            return false;
        }

        eliminated[victim] = true;
        kills[killer]++;
        scores[killer] += PointsPerKill;
        ScoreChanged?.Invoke(killer);

        if (scores[killer] >= ScoreToWin)
        {
            Finish(DominoGameEndReason.ScoreLimit, new List<int> { killer });
        }
        else
        {
            CheckLastStanding(killer);
        }

        return true;
    }

    public bool RegisterLeave(int player)
    {
        if (IsOver || !IsValid(player) || eliminated[player])
        {
            return false;
        }

        eliminated[player] = true;
        CheckLastStanding(-1);
        return true;
    }

    private void CheckLastStanding(int fallbackWinner)
    {
        if (AliveCount > 1)
        {
            return;
        }

        List<int> survivors = new List<int>();
        for (int player = 0; player < participantCount; player++)
        {
            if (!eliminated[player])
            {
                survivors.Add(player);
            }
        }

        if (survivors.Count == 0 && fallbackWinner >= 0)
        {
            survivors.Add(fallbackWinner);
        }

        Finish(DominoGameEndReason.LastStanding, survivors);
    }

    public void EndByTime(DominoMatch match)
    {
        if (IsOver)
        {
            return;
        }

        List<int> candidates = new List<int>();
        for (int player = 0; player < participantCount; player++)
        {
            if (!eliminated[player])
            {
                candidates.Add(player);
            }
        }

        Finish(DominoGameEndReason.TimeUp, RankByHands(match, candidates));
    }

    public static List<int> RankByHands(DominoMatch match)
    {
        List<int> all = new List<int>();
        for (int player = 0; player < match.PlayerCount; player++)
        {
            all.Add(player);
        }

        return RankByHands(match, all);
    }

    public static List<int> RankByHands(DominoMatch match, IReadOnlyList<int> candidates)
    {
        List<int> best = new List<int>();
        int bestCount = int.MaxValue;
        int bestPips = int.MaxValue;

        foreach (int player in candidates)
        {
            int count = match.GetInventory(player).Count;
            int pips = match.GetHandPipTotal(player);
            if (count < bestCount || (count == bestCount && pips < bestPips))
            {
                best.Clear();
                bestCount = count;
                bestPips = pips;
            }

            if (count == bestCount && pips == bestPips)
            {
                best.Add(player);
            }
        }

        return best;
    }

    private void Finish(DominoGameEndReason reason, List<int> result)
    {
        IsOver = true;
        EndReason = reason;
        winners.Clear();
        winners.AddRange(result);
    }

    private bool IsValid(int player)
    {
        return player >= 0 && player < scores.Length;
    }
}
