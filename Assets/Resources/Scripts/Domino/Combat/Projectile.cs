using System;
using UnityEngine;

[DisallowMultipleComponent]
public class Projectile : MonoBehaviour
{
    [SerializeField, Min(0f)] private float damage = 10f;
    [Tooltip("Desactivar la bala al impactar (si no, rebota y solo daña una vez).")]
    [SerializeField] private bool destroyOnHit = true;

    private int ownerPlayerIndex = -1;
    private Transform ownerRoot;
    private bool consumed;
    private float expireTime;
    private Collider ownCollider;
    private Collider[] ignored = Array.Empty<Collider>();
    private Action<Projectile> release;

    public void Initialize(float shotDamage, int ownerIndex, Transform shooterRoot, float lifetime, Action<Projectile> onRelease)
    {
        damage = shotDamage;
        ownerPlayerIndex = ownerIndex;
        ownerRoot = shooterRoot;
        consumed = false;
        expireTime = Time.time + lifetime;
        release = onRelease;

        if (ownCollider == null)
        {
            ownCollider = GetComponent<Collider>();
        }

        SetIgnored(false);
        ignored = shooterRoot.GetComponentsInChildren<Collider>();
        SetIgnored(true);
    }

    private void SetIgnored(bool ignore)
    {
        foreach (Collider other in ignored)
        {
            if (other != null && ownCollider != null)
            {
                Physics.IgnoreCollision(ownCollider, other, ignore);
            }
        }
    }

    private void Update()
    {
        if (Time.time >= expireTime)
        {
            Release();
        }
    }

    private void OnCollisionEnter(Collision collision) => Hit(collision.collider);

    private void OnTriggerEnter(Collider other) => Hit(other);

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
            Release();
        }
    }

    private void Release()
    {
        if (!gameObject.activeSelf)
        {
            return;
        }

        if (release != null)
        {
            release(this);
        }
        else
        {
            Destroy(gameObject);
        }
    }
}
