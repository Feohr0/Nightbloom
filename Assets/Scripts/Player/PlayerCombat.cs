using System.Collections.Generic;
using UnityEngine;
using UnityEngine.VFX;

public class PlayerCombat : MonoBehaviour
{
    PlayerController controller;
    Inventory inv;
    [SerializeField] Animator animator;
    public float attackRange = 1.5f; // Varsayılan menzil (Inspector'dan da görülebilir)
    [SerializeField] LayerMask enemyLayer;
    MeshFilter meshFilter;

    [Header("VFX (VFXManager ile oynatılır)")]
    [SerializeField] GameObject swingVfx;   // her saldırıda silahın olduğu noktada
    [SerializeField] GameObject hitVfx;     // vurulan her düşmanın üzerinde

    private void Awake()
    {
        controller = GetComponent<PlayerController>();
        inv = GetComponent<Inventory>();
    }

    public void CalculateRange(GameObject equippedWeapon)
    {
        // Alt objelerde olma ihtimaline karşı GetComponentInChildren kullanıldı
        meshFilter = equippedWeapon.GetComponent<MeshFilter>();
        if (meshFilter != null && meshFilter.sharedMesh != null)
        {
            Vector3 boundsSize = meshFilter.sharedMesh.bounds.size;
            float rawLength = Mathf.Max(boundsSize.x, boundsSize.y, boundsSize.z);
            float maxScale = Mathf.Max(meshFilter.transform.lossyScale.x, meshFilter.transform.lossyScale.y, meshFilter.transform.lossyScale.z);
            attackRange = rawLength * maxScale;
            Debug.Log("Yeni Otomatik Menzil Hesaplandı: " + attackRange);
        }
        else
        {
            Debug.LogWarning("Silah üzerinde MeshFilter bulunamadı! Varsayılan attackRange kullanılıyor: " + attackRange);
        }
    }

    public void PerformAttack()
    {
        Debug.Log("PerformAttack çağrıldı");
        if (inv.equippedWeapon == null || inv.equippedWeapon.Weapon == null || inv.usedWeapon == null) return;
        switch (inv.equippedWeapon.Weapon.type)
        {
            case Weapon.WeaponTypes.Sword:
                animator.SetInteger("AttackIndex", 0);
                break;
            case Weapon.WeaponTypes.Spear:
                //  animator.SetInteger("AttackIndex", 1);
                break;
            case Weapon.WeaponTypes.THSword:
                animator.SetInteger("AttackIndex", 1);
                break;
            case Weapon.WeaponTypes.Axe:
                animator.SetInteger("AttackIndex", 1);
                break;
        }
        animator.SetTrigger("isAttacking");

        Vector3 origin = inv.usedWeapon.transform.position;
        float dirX = controller != null ? controller.FacingDirection.x : 1f;
        float damage = inv.equippedWeapon.Weapon.attackDamage;

        VFXManager.Play(swingVfx, origin, dirX);

        Collider2D[] hitEnemies = Physics2D.OverlapCircleAll(origin, attackRange, enemyLayer);

        // Bir düşmanın birden fazla collider'ı varsa tek seferde tek hasar alsın
        var damaged = new HashSet<object>();

        foreach (Collider2D enemy in hitEnemies)
        {
            // Yeni düşmanlar IDamageable üzerinden, eski EnemyController geçiş için ayrıca desteklenir
            IDamageable target = enemy.GetComponentInParent<IDamageable>();

            if (target != null)
            {
                if (!damaged.Add(target)) continue;
                target.TakeDamage(damage);
            }
            else if (enemy.TryGetComponent<EnemyController>(out EnemyController enemCont))
            {
                if (!damaged.Add(enemCont)) continue;
                enemCont.TakeDamage(damage);
            }
            else
            {
                continue;
            }

            VFXManager.Play(hitVfx, enemy.ClosestPoint(origin), dirX);
            Debug.Log("Enemy hit! " + damage);
        }
    }

    private void OnDrawGizmos()
    {
        if (inv != null && inv.equippedWeapon != null && inv.usedWeapon != null && attackRange > 0)
        {
            Gizmos.color = Color.red;
            Gizmos.DrawWireSphere(inv.usedWeapon.transform.position, attackRange);
        }
    }
}