using UnityEngine;

[DisallowMultipleComponent]
public class DominoTileHealth : MonoBehaviour, IDamageable
{
    [SerializeField, Min(1f)] private float maxHealth = 100f;
    [SerializeField] private bool indestructible;

    public float CurrentHealth { get; private set; }
    public float MaxHealth => maxHealth;

    private void Awake()
    {
        CurrentHealth = maxHealth;
    }

    public void Configure(float health, bool isIndestructible)
    {
        maxHealth = Mathf.Max(1f, health);
        CurrentHealth = maxHealth;
        indestructible = isIndestructible;
    }

    public void TakeDamage(float amount, int attackerPlayerIndex)
    {
        if (indestructible || CurrentHealth <= 0f || amount <= 0f)
        {
            return;
        }

        CurrentHealth -= amount;
        DominoTile tile = GetComponent<DominoTile>();
        if (CurrentHealth <= 0f && tile != null)
        {
            DominoNetwork.Bridge.ReportTileDestroyed(tile.TileId);
        }
    }
}
