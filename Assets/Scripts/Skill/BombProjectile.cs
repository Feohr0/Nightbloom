using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// BombSkill'in fırlattığı bomba. Prefab'da Rigidbody2D (Dynamic) ve bir collider olmalı.
/// Süre dolunca alandaki IDamageable'lara hasar verir ve dinamik rigidbody'leri iter.
/// </summary>
[RequireComponent(typeof(Rigidbody2D))]
public class BombProjectile : MonoBehaviour
{
    float damage;
    float radius;
    float knockback;
    LayerMask damageMask;
    GameObject explosionVfx;

    public void Launch(Vector2 velocity, float fuseTime, float damage, float radius,
                       float knockback, LayerMask damageMask, GameObject explosionVfx)
    {
        this.damage = damage;
        this.radius = radius;
        this.knockback = knockback;
        this.damageMask = damageMask;
        this.explosionVfx = explosionVfx;

        GetComponent<Rigidbody2D>().linearVelocity = velocity;
        Invoke(nameof(Explode), fuseTime);
    }

    void Explode()
    {
        Collider2D[] hits = Physics2D.OverlapCircleAll(transform.position, radius, damageMask);
        var damaged = new HashSet<IDamageable>(); // aynı düşmana birden fazla collider yüzünden çift hasar vermesin

        foreach (Collider2D h in hits)
        {
            IDamageable target = h.GetComponentInParent<IDamageable>();
            if (target != null && damaged.Add(target))
                target.TakeDamage(damage);

            Rigidbody2D body = h.attachedRigidbody;
            if (knockback > 0f && body != null && body.bodyType == RigidbodyType2D.Dynamic)
            {
                Vector2 away = ((Vector2)body.position - (Vector2)transform.position).normalized;
                body.AddForce(away * knockback, ForceMode2D.Impulse);
            }
        }

        VFXManager.Play(explosionVfx, transform.position);

        Destroy(gameObject);
    }
}