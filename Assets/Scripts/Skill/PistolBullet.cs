using UnityEngine;

/// <summary>
/// PistolSkill'in mermisi. Raycast ile ilerler, bu yüzden hızlıyken duvarın içinden geçmez.
/// Prefab'a sadece bir sprite ve bu script yeterli (collider/rigidbody gerekmez).
/// </summary>
public class PistolBullet : MonoBehaviour
{
    Vector2 direction;
    float speed;
    float damage;
    LayerMask hitMask;

    public void Init(Vector2 dir, float speed, float damage, float lifetime, LayerMask hitMask)
    {
        direction = dir.normalized;
        this.speed = speed;
        this.damage = damage;
        this.hitMask = hitMask;

        transform.right = direction;   // sprite sağa bakıyorsa yöne döner
        Destroy(gameObject, lifetime);
    }

    void Update()
    {
        float step = speed * Time.deltaTime;
        RaycastHit2D hit = Physics2D.Raycast(transform.position, direction, step, hitMask);

        if (hit.collider != null)
        {
            IDamageable target = hit.collider.GetComponentInParent<IDamageable>();
            if (target != null) target.TakeDamage(damage);
            Destroy(gameObject);
            return;
        }

        transform.position += (Vector3)(direction * step);
    }
}
