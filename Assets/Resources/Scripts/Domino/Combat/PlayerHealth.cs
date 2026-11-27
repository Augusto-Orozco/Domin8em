using System;
using UnityEngine;

[DisallowMultipleComponent]
public class PlayerHealth : MonoBehaviour, IDamageable
{
    [SerializeField, Range(0, DominoMatch.MaxPlayers - 1)] private int playerIndex;
    [SerializeField, Min(1f)] private float maxHealth = 100f;
    [SerializeField] private DominoGameMode gameMode;

    public int PlayerIndex => playerIndex;
    public float CurrentHealth { get; private set; }
    public float MaxHealth => maxHealth;
    public bool IsEliminated { get; private set; }

    public event Action<PlayerHealth> HealthChanged;

    public event Action<PlayerHealth> Eliminated;

    private void Awake()
    {
        CurrentHealth = maxHealth;
        if (GetComponent<DamageFlash>() == null)
        {
            gameObject.AddComponent<DamageFlash>();
        }

        if (gameMode == null)
        {
            gameMode = FindAnyObjectByType<DominoGameMode>();
        }
    }

    public void SetPlayerIndex(int index)
    {
        playerIndex = Mathf.Clamp(index, 0, DominoMatch.MaxPlayers - 1);
    }

    public void SetHealth(float health)
    {
        CurrentHealth = Mathf.Clamp(health, 0f, maxHealth);
        HealthChanged?.Invoke(this);
    }

    public void TakeDamage(float amount, int attackerPlayerIndex)
    {
        if (IsEliminated || CurrentHealth <= 0f || amount <= 0f || attackerPlayerIndex == playerIndex ||
            !DominoNetwork.HasAuthority || (gameMode != null && gameMode.IsOver))
        {
            return;
        }

        SetHealth(CurrentHealth - amount);
        if (CurrentHealth <= 0f)
        {
            DominoNetwork.Bridge.ReportKill(attackerPlayerIndex, playerIndex);
        }
    }

    public void Eliminate()
    {
        if (IsEliminated)
        {
            return;
        }

        IsEliminated = true;
        CurrentHealth = 0f;
        foreach (Renderer bodyRenderer in GetComponentsInChildren<Renderer>(true))
        {
            bodyRenderer.enabled = false;
        }

        foreach (Collider bodyCollider in GetComponentsInChildren<Collider>(true))
        {
            bodyCollider.enabled = false;
        }

        HealthChanged?.Invoke(this);
        Eliminated?.Invoke(this);
    }
}
