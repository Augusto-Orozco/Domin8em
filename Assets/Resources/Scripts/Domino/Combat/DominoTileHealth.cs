using UnityEngine;

[DisallowMultipleComponent]
public class DominoTileHealth : MonoBehaviour, IDamageable
{
    [SerializeField, Min(1f)] private float maxHealth = 100f;
    [SerializeField] private bool indestructible;

    public float CurrentHealth { get; private set; }
    public float MaxHealth => maxHealth;
    public bool Indestructible => indestructible;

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
        if (indestructible || CurrentHealth <= 0f || amount <= 0f || !DominoNetwork.HasAuthority)
        {
            return;
        }

        CurrentHealth -= amount;
        if (CurrentHealth <= 0f)
        {
            DominoTile tile = GetComponent<DominoTile>();
            if (DominoNetwork.IsOnline && tile != null)
            {
                DominoNetwork.Bridge.ReportTileDestroyed(tile.TileId);
            }
            else
            {
                Destroy(gameObject);
            }
        }
    }
}
