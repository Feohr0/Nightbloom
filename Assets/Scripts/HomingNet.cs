using UnityEngine;

/// <summary>
/// Düşmanın fırlattığı güdümlü ağ. Oyuncuyu bir süre takip eder, değerse oyuncuyu sabitler.
/// Takip süresi dolunca düz gider, bu yüzden oyuncu zamanlamayla kaçabilir.
/// Prefab: sprite + Collider2D (script Is Trigger'ı kendisi açar) + bu script.
/// </summary>
[RequireComponent(typeof(Collider2D))]
[RequireComponent(typeof(Rigidbody2D))]
public class HomingNet : MonoBehaviour
{
    [Header("Hareket")]
    [SerializeField] float speed = 7f;
    [SerializeField] float turnRate = 120f;          // derece/sn, düşükse dönemeçte kaçılabilir
    [SerializeField] float homingDuration = 2.5f;    // bu süreden sonra düz gider
    [SerializeField] float lifetime = 5f;

    [Header("Etki")]
    [SerializeField] float rootDuration = 2.5f;
    [SerializeField] float damage = 0f;
    [SerializeField] LayerMask blockLayer;           // zemin/duvar layer'ları (düşman layer'ı olmasın)
    [SerializeField] GameObject hitVfx;

    Transform target;
    Collider2D targetCollider;
    Vector2 direction = Vector2.right;
    float age;

    void Awake()
    {
        GetComponent<Collider2D>().isTrigger = true;

        Rigidbody2D rb = GetComponent<Rigidbody2D>();
        rb.bodyType = RigidbodyType2D.Kinematic;
    }

    public void Init(Transform target)
    {
        this.target = target;
        if (target != null) targetCollider = target.GetComponent<Collider2D>();

        direction = (AimPoint - (Vector2)transform.position).normalized;
        Destroy(gameObject, lifetime);
    }

    // Ayaklara değil, oyuncunun gövdesine nişan alır
    Vector2 AimPoint => targetCollider != null ? (Vector2)targetCollider.bounds.center : (Vector2)target.position;

    void Update()
    {
        age += Time.deltaTime;

        if (target != null && age < homingDuration)
        {
            Vector2 toTarget = (AimPoint - (Vector2)transform.position).normalized;
            direction = Vector3.RotateTowards(direction, toTarget, turnRate * Mathf.Deg2Rad * Time.deltaTime, 0f);
        }

        transform.position += (Vector3)(direction * speed * Time.deltaTime);
        transform.right = direction;
    }

    void OnTriggerEnter2D(Collider2D other)
    {
        PlayerController p = other.GetComponentInParent<PlayerController>();
        if (p != null)
        {
            p.ApplyNet(rootDuration);
            if (damage > 0f) p.TakeDamage(damage);
            Hit();
            return;
        }

        if (((1 << other.gameObject.layer) & blockLayer) != 0)
            Hit();
    }

    void Hit()
    {
        VFXManager.Play(hitVfx, transform.position);
        Destroy(gameObject);
    }
}