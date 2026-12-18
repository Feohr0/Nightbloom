using UnityEngine;

/// <summary>Baktığı yöne mermi atar.</summary>
[CreateAssetMenu(fileName = "Pistol", menuName = "SkillTree/Pistol")]
public class PistolSkill : Skills
{
    [Header("Pistol")]
    public PistolBullet bulletPrefab;
    public LayerMask hitMask;                                   // düşman + zemin (player olmasın)
    public Vector2 spawnOffset = new Vector2(0.6f, 0.2f);       // oyuncunun pivotuna göre namlu ucu
    public float damage = 10f;
    public float bulletSpeed = 22f;
    public float bulletLifetime = 2f;
    [Range(0f, 15f)] public float spreadAngle = 0f;

    public override bool Execute(PlayerController player)
    {
        if (bulletPrefab == null) return false;

        Vector2 dir = player.FacingDirection;
        if (spreadAngle > 0f)
            dir = Quaternion.Euler(0f, 0f, Random.Range(-spreadAngle, spreadAngle)) * dir;

        Vector3 pos = GetSpawnPosition(player, spawnOffset);
        PistolBullet bullet = Instantiate(bulletPrefab, pos, Quaternion.identity);
        bullet.Init(dir, bulletSpeed, damage, bulletLifetime, hitMask);

        PlayFeedback(pos);
        return true;
    }
}
