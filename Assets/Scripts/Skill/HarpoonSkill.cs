using System.Collections;
using UnityEngine;

/// <summary>
/// Baktığı yöne harpon fırlatır. Düşmana değerse hasar verir ve düşmanı oyuncuya doğru çeker.
/// ScriptableObject coroutine çalıştıramadığı için coroutine'ler oyuncu üzerinde başlatılır.
/// </summary>
[CreateAssetMenu(fileName = "Harpoon", menuName = "SkillTree/Harpoon")]
public class HarpoonSkill : Skills
{
    [Header("Harpoon")]
    public LayerMask hitMask;                                   // düşman + zemin
    public Vector2 spawnOffset = new Vector2(0.6f, 0.2f);
    public float range = 8f;
    public float damage = 15f;

    [Header("Çekme")]
    public float pullSpeed = 25f;
    public float stopDistance = 1.2f;       // düşman oyuncunun bu kadar önünde durur
    public float maxPullTime = 1f;

    [Header("Görsel (opsiyonel)")]
    public LineRenderer ropePrefab;         // prefab, World Space açık
    public float missRopeTime = 0.15f;

    public override bool Execute(PlayerController player)
    {
        Vector2 dir = player.FacingDirection;
        Vector2 start = GetSpawnPosition(player, spawnOffset);

        RaycastHit2D hit = Physics2D.Raycast(start, dir, range, hitMask);
        Vector2 end = hit.collider != null ? hit.point : start + dir * range;
        IDamageable target = hit.collider != null ? hit.collider.GetComponentInParent<IDamageable>() : null;

        PlayFeedback(start);

        // Iskaladı ya da duvara saplandı: sadece ip görseli
        if (target == null)
        {
            player.StartCoroutine(RopeFlash(start, end));
            return true;
        }

        target.TakeDamage(damage);

        Rigidbody2D rb = hit.collider.attachedRigidbody;
        Transform tf = rb != null ? rb.transform : hit.collider.transform;
        player.StartCoroutine(PullTarget(player, rb, tf));
        return true;
    }

    IEnumerator PullTarget(PlayerController player, Rigidbody2D targetRb, Transform targetTf)
    {
        LineRenderer rope = ropePrefab != null ? Instantiate(ropePrefab) : null;
        float t = 0f;

        while (t < maxPullTime && targetTf != null)
        {
            float goalX = player.transform.position.x + player.FacingDirection.x * stopDistance;
            float curX = targetRb != null ? targetRb.position.x : targetTf.position.x;
            float newX = Mathf.MoveTowards(curX, goalX, pullSpeed * Time.fixedDeltaTime);

            if (targetRb != null)
                targetRb.MovePosition(new Vector2(newX, targetRb.position.y));
            else
                targetTf.position = new Vector3(newX, targetTf.position.y, targetTf.position.z);

            SetRope(rope, GetSpawnPosition(player, spawnOffset), targetTf.position);

            if (Mathf.Approximately(newX, goalX)) break;

            t += Time.fixedDeltaTime;
            yield return new WaitForFixedUpdate();
        }

        if (rope != null) Destroy(rope.gameObject);
    }

    IEnumerator RopeFlash(Vector2 a, Vector2 b)
    {
        if (ropePrefab == null) yield break;

        LineRenderer rope = Instantiate(ropePrefab);
        SetRope(rope, a, b);
        yield return new WaitForSeconds(missRopeTime);
        if (rope != null) Destroy(rope.gameObject);
    }

    static void SetRope(LineRenderer rope, Vector2 a, Vector2 b)
    {
        if (rope == null) return;
        rope.positionCount = 2;
        rope.SetPosition(0, a);
        rope.SetPosition(1, b);
    }
}
