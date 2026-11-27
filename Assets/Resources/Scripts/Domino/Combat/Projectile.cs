using UnityEngine;

[DisallowMultipleComponent]
public class Projectile : MonoBehaviour
{
    [SerializeField, Min(0f)] private float damage = 10f;
    [Tooltip("Destruir la bala al impactar (si no, rebota y solo daña una vez).")]
    [SerializeField] private bool destroyOnHit = true;

    private int ownerPlayerIndex = -1;
    private Transform ownerRoot;
    private bool consumed;

    public int OwnerPlayerIndex => ownerPlayerIndex;

    public void Initialize(float shotDamage, int ownerIndex, Transform shooterRoot)
    {
        damage = shotDamage;
        ownerPlayerIndex = ownerIndex;
        ownerRoot = shooterRoot;
        consumed = false;
    }

    private void OnCollisionEnter(Collision collision)
    {
        Hit(collision.collider);
    }

    private void OnTriggerEnter(Collider other)
    {
        Hit(other);
    }

    private void Hit(Collider other)
    {
        if (consumed || other == null || (ownerRoot != null && other.transform.IsChildOf(ownerRoot)))
        {
            return;
        }

        consumed = true;
        IDamageable target = other.GetComponentInParent<IDamageable>();
        if (target != null && DominoNetwork.HasAuthority)
        {
            target.TakeDamage(damage, ownerPlayerIndex);
        }

        if (destroyOnHit)
        {
            Destroy(gameObject);
        }
    }
}
