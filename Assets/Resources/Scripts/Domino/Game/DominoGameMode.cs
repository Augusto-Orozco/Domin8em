using System;
using System.Text;
using UnityEngine;

public class DominoGameMode : MonoBehaviour
{
    [SerializeField] private DominoManager dominoManager;
    [SerializeField, Min(10f)] private float matchDuration = 240f;
    [SerializeField, Min(1)] private int scoreToWin = 90;
    [SerializeField, Min(1)] private int pointsPerKill = 30;
    [Tooltip("Tamaño de mano al que se completa el asesino tras una kill.")]
    [SerializeField, Range(1, 28)] private int refillHandSize = 7;

    public DominoScoreboard Scoreboard { get; private set; }
    public float TimeRemaining { get; private set; }
    public float MatchDuration => matchDuration;

    private int participants = -1;
    public bool IsRunning => Scoreboard != null && !Scoreboard.IsOver;
    public bool IsOver => Scoreboard != null && Scoreboard.IsOver;

    public event Action<int, int, int> KillRegistered;
    public event Action<DominoScoreboard> GameEnded;
    public event Action ScoresChanged;

    private void Awake()
    {
        if (dominoManager == null)
        {
            Debug.LogError("DominoGameMode: asigna el DominoManager en el Inspector.", this);
            enabled = false;
        }
    }

    private void OnEnable()
    {
        if (dominoManager != null)
        {
            dominoManager.MatchStarted += ResetGame;
            if (dominoManager.IsReady)
            {
                ResetGame();
            }
        }
    }

    private void OnDisable()
    {
        if (dominoManager != null)
        {
            dominoManager.MatchStarted -= ResetGame;
        }
    }

    private void Update()
    {
        if (!IsRunning)
        {
            return;
        }

        TimeRemaining = Mathf.Max(0f, TimeRemaining - Time.deltaTime);
        if (TimeRemaining <= 0f && DominoNetwork.HasAuthority)
        {
            if (DominoNetwork.IsOnline)
            {
                DominoNetwork.Bridge.ReportTimeUp();
            }
            else
            {
                EndByTime();
            }
        }
    }

    public bool ReportKill(int killer, int victim)
    {
        if (!IsRunning || !Scoreboard.RegisterKill(killer, victim))
        {
            return false;
        }

        int received = dominoManager.RefillHand(killer, refillHandSize);
        KillRegistered?.Invoke(killer, victim, received);
        ScoresChanged?.Invoke();
        Debug.Log(string.Format("Dominó: J{0} eliminó a J{1} (+{2} pts, +{3} fichas de la bolsa).",
            killer + 1, victim + 1, pointsPerKill, received), this);

        if (Scoreboard.IsOver)
        {
            EndGame();
        }

        return true;
    }

    public void SetParticipants(int count)
    {
        participants = count;
        if (Scoreboard != null)
        {
            Scoreboard.SetParticipants(count);
            ScoresChanged?.Invoke();
        }
    }

    public void EndByTime()
    {
        if (!IsRunning)
        {
            return;
        }

        TimeRemaining = 0f;
        Scoreboard.EndByTime(dominoManager.Match);
        EndGame();
    }

    public void RestartGame()
    {
        dominoManager.StartMatch();
    }

    public string DescribeResult()
    {
        if (!IsOver)
        {
            return string.Empty;
        }

        StringBuilder builder = new StringBuilder();
        for (int i = 0; i < Scoreboard.Winners.Count; i++)
        {
            builder.Append(i == 0 ? "J" : " y J").Append(Scoreboard.Winners[i] + 1);
        }

        builder.Append(Scoreboard.Winners.Count > 1 ? " empatan" : " gana");
        switch (Scoreboard.EndReason)
        {
            case DominoGameEndReason.ScoreLimit:
                builder.Append(" por puntaje.");
                break;
            case DominoGameEndReason.LastStanding:
                builder.Append(": último en pie.");
                break;
            default:
                builder.Append(" por tiempo (menos fichas / menor valor en la mano).");
                break;
        }
        return builder.ToString();
    }

    private void ResetGame()
    {
        Scoreboard = new DominoScoreboard(dominoManager.PlayerCount, scoreToWin, pointsPerKill);
        if (participants > 0)
        {
            Scoreboard.SetParticipants(participants);
        }

        TimeRemaining = matchDuration;
        ScoresChanged?.Invoke();
    }

    private void EndGame()
    {
        dominoManager.SetBuildingLocked(true);
        Debug.Log("Dominó: fin de la partida. " + DescribeResult(), this);
        GameEnded?.Invoke(Scoreboard);
        ScoresChanged?.Invoke();
    }
}
