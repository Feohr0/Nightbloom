using UnityEngine;

/// <summary>Baktığı yöne yay çizerek bomba atar. Bomba belirli süre sonra patlar.</summary>
[CreateAssetMenu(fileName = "Bomb", menuName = "SkillTree/Bomb")]
public class BombSkill : Skills
{
    [Header("Bomb")]
    public BombProjectile bombPrefab;
    public Vector2 spawnOffset = new Vector2(0.4f, 0.5f);
    public Vector2 throwForce = new Vector2(7f, 6f);    // x değeri baktığı yönle çarpılır
    public float damage = 30f;
    public float radius = 2.5f;
    public float fuseTime = 1.5f;
    public float knockback = 8f;
    public LayerMask damageMask;                        // sadece hasar alacak layer'lar (düşman)
    public GameObject explosionVfx;                     // opsiyonel

    public override bool Execute(PlayerController player)
    {
        if (bombPrefab == null) return false;

        Vector2 dir = player.FacingDirection;
        Vector3 pos = GetSpawnPosition(player, spawnOffset);

        BombProjectile bomb = Instantiate(bombPrefab, pos, Quaternion.identity);
        Vector2 velocity = new Vector2(dir.x * throwForce.x, throwForce.y);
        bomb.Launch(velocity, fuseTime, damage, radius, knockback, damageMask, explosionVfx);

        PlayFeedback(pos);
        return true;
    }
}
