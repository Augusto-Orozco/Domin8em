using System;
using UnityEngine;

[DisallowMultipleComponent]
public class PlayerHealth : MonoBehaviour, IDamageable
{
    [Tooltip("Índice del jugador (0-3). Debe coincidir con Local Player Index de su BuildingManager.")]
    [SerializeField, Range(0, DominoMatch.MaxPlayers - 1)] private int playerIndex;
    [SerializeField, Min(1f)] private float maxHealth = 100f;
    [Tooltip("Puntos de reaparición. Si está vacío reaparece donde empezó.")]
    [SerializeField] private Transform[] spawnPoints;
    [SerializeField] private DominoGameMode gameMode;

    private Vector3 initialPosition;
    private Quaternion initialRotation;
    private CharacterController characterController;

    public int PlayerIndex => playerIndex;
    public float CurrentHealth { get; private set; }
    public float MaxHealth => maxHealth;

    public event Action<PlayerHealth, int> Died;

    public event Action<PlayerHealth> HealthChanged;

    public event Action<PlayerHealth> Eliminated;

    public bool IsEliminated { get; private set; }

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
            if (!(bodyCollider is CharacterController))
            {
                bodyCollider.enabled = false;
            }
        }

        if (characterController != null)
        {
            characterController.enabled = false;
        }

        HealthChanged?.Invoke(this);
        Eliminated?.Invoke(this);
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

    private void Awake()
    {
        CurrentHealth = maxHealth;
        initialPosition = transform.position;
        initialRotation = transform.rotation;
        characterController = GetComponent<CharacterController>();
        if (GetComponent<DamageFlash>() == null)
        {
            gameObject.AddComponent<DamageFlash>();
        }

        if (gameMode == null)
        {
            gameMode = FindAnyObjectByType<DominoGameMode>();
        }
    }

    public void TakeDamage(float amount, int attackerPlayerIndex)
    {
        if (IsEliminated || CurrentHealth <= 0f || amount <= 0f || attackerPlayerIndex == playerIndex || !DominoNetwork.HasAuthority)
        {
            return;
        }

        if (gameMode != null && gameMode.IsOver)
        {
            return;
        }

        CurrentHealth = Mathf.Max(0f, CurrentHealth - amount);
        HealthChanged?.Invoke(this);
        if (CurrentHealth <= 0f)
        {
            Die(attackerPlayerIndex);
        }
    }

    private void Die(int killer)
    {
        Died?.Invoke(this, killer);
        if (DominoNetwork.IsOnline)
        {
            DominoNetwork.Bridge.ReportKill(killer, playerIndex);
            return;
        }

        if (gameMode != null && gameMode.ReportKill(killer, playerIndex))
        {
            Eliminate();
            return;
        }

        Respawn();
    }

    public void Respawn()
    {
        Vector3 position = initialPosition;
        Quaternion rotation = initialRotation;
        if (spawnPoints != null && spawnPoints.Length > 0)
        {
            Transform spawn = spawnPoints[UnityEngine.Random.Range(0, spawnPoints.Length)];
            if (spawn != null)
            {
                position = spawn.position;
                rotation = spawn.rotation;
            }
        }

        bool hadController = characterController != null && characterController.enabled;
        if (hadController)
        {
            characterController.enabled = false;
        }

        transform.SetPositionAndRotation(position, rotation);
        if (hadController)
        {
            characterController.enabled = true;
        }

        CurrentHealth = maxHealth;
        HealthChanged?.Invoke(this);
    }
}
