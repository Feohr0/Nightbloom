using System.Collections;
using System.Collections.Generic;
using UnityEngine;

public class GunnerEnemyController : MonoBehaviour, IDamageable
{
    public enum State { Patrol, Chase, Attack }
    public State currentState;

    [Header("Health")]
    [SerializeField] float maxHp = 60f;

    [Header("Weapon (sadece model)")]
    [Tooltip("Tabanca modeli (prefab). Weapon class'ı kullanılmaz; hasar ve şarjör süresi aşağıdaki Bullet Damage / Reload Time alanlarından gelir.")]
    [SerializeField] GameObject weaponModel;
    [SerializeField] Transform handTransform;
    [Tooltip("Model prefab'ının içinde namlu ucunu işaret eden boş child'ın adı. Bulunursa mermi oradan çıkar.")]
    [SerializeField] string muzzleChildName = "Muzzle";
    GameObject spawnedWeapon;
    Transform modelMuzzle;

    [Header("Loot & Gold")]
    [SerializeField, Range(0f, 1f)] float lootDropChance = 0.30f;
    [SerializeField] int minGold = 100;
    [SerializeField] int maxGold = 170;

    [Header("Perception")]
    [SerializeField] float sightRange = 10f;
    [SerializeField] float hearingRange = 3f;
    [SerializeField] float memoryTime = 3f;
    [SerializeField] Transform eyes;
    [SerializeField] LayerMask sightBlockLayer;

    [Header("Movement")]
    [SerializeField] float patrolSpeed = 1.5f;
    [SerializeField] float chaseSpeed = 3.5f;
    [SerializeField] float retreatSpeed = 3f;
    [SerializeField] float timeToTurn = 3f;

    [Header("Ground & Obstacle")]
    [SerializeField] Transform groundCheck;
    [SerializeField] float groundCheckRadius = 0.2f;
    [SerializeField] LayerMask groundLayer;
    [SerializeField] LayerMask obstacleLayer;
    [SerializeField] float obstacleRayDistance = 0.8f;
    [SerializeField] float maxObstacleHeight = 1.5f;
    [SerializeField] float edgeCheckOffset = 0.7f;
    [SerializeField] float maxDropHeight = 1.2f;
    [SerializeField] float jumpForce = 10f;
    [SerializeField] float jumpCooldown = 0.5f;

    [Header("Mesafe")]
    [SerializeField] float shootRange = 8f;
    [SerializeField] float preferredDistance = 5f;
    [SerializeField] float spacingTolerance = 0.7f;
    [SerializeField] float meleeRange = 1.6f;
    [SerializeField] float attackHeight = 1.5f;

    [Header("Saldırı 1 - Tabanca")]
    [SerializeField] PistolBullet bulletPrefab;
    [SerializeField] Transform muzzle;
    [SerializeField] Vector2 muzzleOffset = new Vector2(0.7f, 0.5f);
    [SerializeField] LayerMask bulletMask;
    [SerializeField] float bulletDamage = 8f;
    [SerializeField] float bulletSpeed = 14f;
    [SerializeField] float bulletLifetime = 2.5f;
    [SerializeField] float shotWindup = 0.5f;
    [SerializeField] int burstCount = 3;
    [SerializeField] float burstInterval = 0.18f;
    [SerializeField] float reloadTime = 2.5f;
    [SerializeField, Range(0f, 1f)] float aimLead = 0.8f;
    [SerializeField, Range(0f, 10f)] float spreadAngle = 3f;

    [Header("Roll - ateşten önce geri takla")]
    [SerializeField] bool rollBeforeShoot = true;
    [SerializeField] float rollDistance = 3f;
    [SerializeField] float rollDuration = 0.6f;
    [Tooltip("Kapalıysa kod karakteri hareket ettirmez (animasyon taşıyorsa). Sadece zamanlama ve yön yönetilir.")]
    [SerializeField] bool moveWithCode = true;

    [Header("Saldırı 2 - Kabza")]
    [SerializeField] float meleeDamage = 12f;
    [SerializeField] float meleeWindup = 0.35f;
    [SerializeField] float meleeRecovery = 0.5f;
    [SerializeField] float meleeCooldown = 1.2f;
    [SerializeField] Vector2 meleeKnockback = new Vector2(6f, 3f);

    [Header("VFX (VFXManager)")]
    [SerializeField] GameObject shootVfx;
    [SerializeField] GameObject whipVfx;

    [Header("Telegraph Renkleri (opsiyonel)")]
    [SerializeField] SpriteRenderer sprite;
    [SerializeField] Color shootTelegraphColor = new Color(1f, 0.85f, 0.3f);
    [SerializeField] Color whipTelegraphColor = new Color(1f, 0.3f, 0.3f);

    [Header("Animator")]
    [SerializeField] Animator animator;
    [SerializeField] string velocityParam = "Velocity";
    [SerializeField] string shootTrigger = "Shoot";
    [SerializeField] string whipTrigger = "Whip";
    [SerializeField] string rollTrigger = "Roll";
    [SerializeField] string damageTrigger = "Damage";
    [SerializeField] float destroyDelay = 0.5f;

    Rigidbody2D rb;
    PlayerController player;
    Rigidbody2D playerRb;
    Collider2D playerCol;
    HashSet<string> animParams = new HashSet<string>();
    Color baseColor = Color.white;

    float hp;
    bool isDead;
    bool busy;
    bool isRolling;
    bool facingRight = false;
    bool seesPlayer;
    float lastSeenTime = -999f;
    Vector2 lastKnownPos;

    float patrolTimer;
    float lookTimer;
    float nextJumpTime;
    float nextShootTime;
    float nextMeleeTime;

    float FacingSign => facingRight ? 1f : -1f;

    void Awake()
    {
        hp = maxHp;
        rb = GetComponent<Rigidbody2D>();
        if (animator == null) animator = GetComponentInChildren<Animator>();
        if (sprite == null) sprite = GetComponentInChildren<SpriteRenderer>();
        if (sprite != null) baseColor = sprite.color;

        EnemyController.allEnemies.Add(gameObject);
    }

    void Start()
    {
        CachePlayer();
        EquipWeapon();

        if (animator != null && animator.runtimeAnimatorController != null)
            foreach (var p in animator.parameters) animParams.Add(p.name);
    }

    void OnDestroy()
    {
        EnemyController.allEnemies.Remove(gameObject);
    }

    void CachePlayer()
    {
        if (PlayerController.Instance == null) return;
        player = PlayerController.Instance;
        playerRb = player.GetComponent<Rigidbody2D>();
        playerCol = player.normalcollider;
    }

    void Update()
    {
        if (isDead) return;

        if (player == null)
        {
            CachePlayer();
            if (player == null) return;
        }

        UpdatePerception();

        if (busy) return;

        UpdateState();

        switch (currentState)
        {
            case State.Patrol: Patrol(); break;
            case State.Chase: Chase(); break;
            case State.Attack: Attack(); break;
        }
    }

    void EquipWeapon()
    {
        if (weaponModel == null || handTransform == null) return;

        if (spawnedWeapon != null) Destroy(spawnedWeapon);
        Quaternion spawnRotation = weaponModel.transform.rotation * Quaternion.Euler(0f, 180f, 0f);
        spawnedWeapon = Instantiate(weaponModel, handTransform.position, spawnRotation);
        spawnedWeapon.transform.SetParent(handTransform);

        MakeHeldModelInert(spawnedWeapon);

        // Namlu, modelin içindeki "Muzzle" child'ıdır; model değişince namlu da onunla değişir
        modelMuzzle = null;
        if (!string.IsNullOrEmpty(muzzleChildName))
        {
            foreach (Transform t in spawnedWeapon.GetComponentsInChildren<Transform>(true))
            {
                if (t.name == muzzleChildName)
                {
                    modelMuzzle = t;
                    break;
                }
            }
        }
    }

    void MakeHeldModelInert(GameObject model)
    {
        foreach (var c in model.GetComponentsInChildren<Collectible>(true)) c.enabled = false;
        foreach (var c in model.GetComponentsInChildren<Collider2D>(true)) c.enabled = false;
        foreach (var body in model.GetComponentsInChildren<Rigidbody2D>(true)) body.simulated = false;
    }

    void UpdatePerception()
    {
        seesPlayer = CanSeePlayer();
        if (seesPlayer)
        {
            lastSeenTime = Time.time;
            lastKnownPos = player.transform.position;
        }
    }

    bool CanSeePlayer()
    {
        Vector2 eyePos = eyes != null ? (Vector2)eyes.position : (Vector2)transform.position + Vector2.up * 0.8f;
        Vector2 target = PlayerCenter();
        float dist = Vector2.Distance(eyePos, target);

        if (dist > sightRange) return false;

        bool inFront = (target.x - transform.position.x) * FacingSign >= 0f;
        if (!inFront && dist > hearingRange) return false;

        return Physics2D.Linecast(eyePos, target, sightBlockLayer).collider == null;
    }

    bool HasLineOfSight()
    {
        return Physics2D.Linecast(MuzzlePos(), PlayerCenter(), sightBlockLayer).collider == null;
    }

    void UpdateState()
    {
        bool aware = seesPlayer || Time.time - lastSeenTime < memoryTime;

        if (!aware)
        {
            currentState = State.Patrol;
            return;
        }

        float range = currentState == State.Attack ? shootRange + 1.5f : shootRange;

        if (seesPlayer && HorizontalDistance() <= range) currentState = State.Attack;
        else currentState = State.Chase;
    }

    void Patrol()
    {
        patrolTimer += Time.deltaTime;

        float dir = FacingSign;
        if (patrolTimer >= timeToTurn || IsLedgeAhead(dir) || IsWallAhead(dir))
        {
            Flip();
            patrolTimer = 0f;
            dir = FacingSign;
        }

        MoveHorizontal(dir, patrolSpeed, false);
    }

    void Chase()
    {
        float targetX = seesPlayer ? player.transform.position.x : lastKnownPos.x;
        float dx = targetX - transform.position.x;

        if (!seesPlayer && Mathf.Abs(dx) < 0.6f)
        {
            Stop();
            lookTimer += Time.deltaTime;
            if (lookTimer >= 1f)
            {
                Flip();
                lookTimer = 0f;
            }
            return;
        }

        float dir = dx >= 0f ? 1f : -1f;
        FaceDirection(dir > 0f);

        bool playerBelow = player.transform.position.y < transform.position.y - 1.5f;
        MoveHorizontal(dir, chaseSpeed, !playerBelow);
    }

    void Attack()
    {
        FacePlayer();

        float dx = HorizontalDistance();
        bool sameLevel = VerticalDistance() <= attackHeight;
        float toPlayer = DirToPlayer();

        bool whipReady = Time.time >= nextMeleeTime;
        bool shootReady = Time.time >= nextShootTime;

        if (sameLevel && dx <= meleeRange)
        {
            if (whipReady)
            {
                StartCoroutine(WhipRoutine());
                return;
            }

            if (CanMove(-toPlayer))
            {
                MoveHorizontal(-toPlayer, retreatSpeed, true);
                return;
            }

            if (shootReady && HasLineOfSight())
            {
                StartCoroutine(ShootRoutine());
                return;
            }

            Stop();
            return;
        }

        if (shootReady && dx <= shootRange && HasLineOfSight())
        {
            StartCoroutine(ShootRoutine());
            return;
        }

        if (dx < preferredDistance - spacingTolerance && CanMove(-toPlayer))
            MoveHorizontal(-toPlayer, retreatSpeed, true);
        else if (dx > preferredDistance + spacingTolerance)
            MoveHorizontal(toPlayer, chaseSpeed * 0.7f, true);
        else
            Stop();
    }

    IEnumerator ShootRoutine()
    {
        busy = true;
        Stop();

        // Ateşten önce oyuncudan uzağa geri takla atar, sonra tekrar oyuncuya dönüp ateş eder
        float rollDir = -DirToPlayer();
        if (CanRollBack(rollDir))
            yield return RollBackRoutine(rollDir);

        FacePlayer();
        Trigger(shootTrigger);
        SetTint(shootTelegraphColor);

        yield return Wait(shotWindup, true);
        ResetTint();

        for (int i = 0; i < burstCount; i++)
        {
            if (!HasLineOfSight()) break;

            FacePlayer();
            FireBullet();

            if (i < burstCount - 1)
                yield return Wait(burstInterval, true);
        }

        nextShootTime = Time.time + reloadTime;
        yield return Wait(0.3f, false);
        busy = false;
    }

    void FireBullet()
    {
        if (bulletPrefab == null) return;

        Vector2 origin = MuzzlePos();
        Vector2 target = PlayerCenter();

        float travelTime = Vector2.Distance(origin, target) / bulletSpeed;
        float velX = playerRb != null ? playerRb.linearVelocity.x : 0f;
        Vector2 predicted = target + new Vector2(velX * travelTime * aimLead, 0f);

        Vector2 dir = (predicted - origin).normalized;
        dir = Quaternion.Euler(0f, 0f, Random.Range(-spreadAngle, spreadAngle)) * dir;

        if (dir.x * FacingSign < 0f)
            dir = new Vector2(FacingSign, dir.y).normalized;

        PistolBullet bullet = Instantiate(bulletPrefab, origin, Quaternion.identity);
        bullet.Init(dir, bulletSpeed, bulletDamage, bulletLifetime, bulletMask);

        VFXManager.Play(shootVfx, origin, FacingSign);
    }

    bool CanRollBack(float dir)
    {
        if (!rollBeforeShoot || !IsGrounded()) return false;

        // Taklayla uzaklaşınca oyuncu atış menzilinin dışında kalmasın
        if (HorizontalDistance() + rollDistance > shootRange) return false;

        // Arkada duvar var mı
        Vector2 chest = (Vector2)transform.position + Vector2.up * 0.5f;
        if (Physics2D.Raycast(chest, Vector2.right * dir, rollDistance + 0.3f, obstacleLayer).collider != null)
            return false;

        // Yol boyunca (yarı ve son nokta) zemin var mı: uçurumdan yuvarlanmasın
        for (int i = 1; i <= 2; i++)
        {
            Vector2 point = (Vector2)transform.position + new Vector2(dir * rollDistance * (i / 2f), 0.5f);
            if (Physics2D.Raycast(point, Vector2.down, 0.5f + maxDropHeight, groundLayer).collider == null)
                return false;
        }

        return true;
    }

    IEnumerator RollBackRoutine(float dir)
    {
        isRolling = true;

        FaceDirection(dir > 0f);   // takla yönüne döner (oyuncuya sırtı dönük)
        Trigger(rollTrigger);

        float speed = rollDistance / Mathf.Max(0.01f, rollDuration);
        float t = 0f;

        while (t < rollDuration)
        {
            if (moveWithCode)
            {
                float vx = IsWallAhead(dir) ? 0f : dir * speed;   // duvara çarparsa durur
                rb.linearVelocity = new Vector2(vx, rb.linearVelocity.y);
                SetVelocityAnim(0f);
            }
            else
            {
                Stop();   // hareketi animasyon yapıyor
            }

            t += Time.fixedDeltaTime;
            yield return new WaitForFixedUpdate();
        }

        Stop();
        isRolling = false;
        FacePlayer();   // tekrar oyuncuya döner
    }

    IEnumerator WhipRoutine()
    {
        busy = true;
        Stop();
        FacePlayer();
        Trigger(whipTrigger);
        SetTint(whipTelegraphColor);

        yield return Wait(meleeWindup * 0.6f, true);
        yield return Wait(meleeWindup * 0.4f, false);
        ResetTint();

        VFXManager.Play(whipVfx, FrontPoint(), FacingSign);

        if (PlayerInFront(meleeRange, attackHeight))
        {
            player.TakeDamage(meleeDamage);
            player.Launch(new Vector2(FacingSign * meleeKnockback.x, meleeKnockback.y), 0.2f);
        }

        nextMeleeTime = Time.time + meleeCooldown;
        yield return Wait(meleeRecovery, false);
        busy = false;
    }

    public void TakeDamage(float amount)
    {
        if (isDead) return;

        hp -= amount;
        if (!isRolling) Trigger(damageTrigger);   // takla sırasında hasar animasyonu klibi bölmesin

        if (player != null)
        {
            lastSeenTime = Time.time;
            lastKnownPos = player.transform.position;
            if (!busy) FacePlayer();
        }

        if (hp <= 0f) Die();
    }

    void Die()
    {
        isDead = true;
        busy = false;
        StopAllCoroutines();
        ResetTint();

        foreach (Collider2D c in GetComponents<Collider2D>()) c.enabled = false;

        if (rb != null)
        {
            rb.linearVelocity = Vector2.zero;
            rb.bodyType = RigidbodyType2D.Kinematic;
        }

        SetVelocityAnim(0f);

        DropLoot();
        Destroy(gameObject, destroyDelay);
    }

    void MoveHorizontal(float dir, float speed, bool avoidLedges)
    {
        if (avoidLedges && IsLedgeAhead(dir))
        {
            Stop();
            return;
        }

        rb.linearVelocity = new Vector2(dir * speed, rb.linearVelocity.y);
        SetVelocityAnim(Mathf.Abs(rb.linearVelocity.x));
        TryJumpObstacle(dir);
    }

    void Stop()
    {
        rb.linearVelocity = new Vector2(0f, rb.linearVelocity.y);
        SetVelocityAnim(0f);
    }

    bool CanMove(float dir)
    {
        return !IsLedgeAhead(dir) && !IsWallAhead(dir);
    }

    bool IsGrounded()
    {
        Vector2 pos = groundCheck != null ? (Vector2)groundCheck.position : (Vector2)transform.position;
        return Physics2D.OverlapCircle(pos, groundCheckRadius, groundLayer) != null;
    }

    bool IsLedgeAhead(float dir)
    {
        Vector2 origin = (Vector2)transform.position + new Vector2(dir * edgeCheckOffset, 0.5f);
        return Physics2D.Raycast(origin, Vector2.down, 0.5f + maxDropHeight, groundLayer).collider == null;
    }

    bool IsWallAhead(float dir)
    {
        Vector2 origin = (Vector2)transform.position + Vector2.up * 0.5f;
        return Physics2D.Raycast(origin, Vector2.right * dir, obstacleRayDistance, obstacleLayer).collider != null;
    }

    void TryJumpObstacle(float dir)
    {
        if (Time.time < nextJumpTime || !IsGrounded()) return;

        Vector2 forward = Vector2.right * dir;
        Vector2 low = (Vector2)transform.position + Vector2.up * 0.2f;
        Vector2 high = (Vector2)transform.position + Vector2.up * maxObstacleHeight;

        bool lowBlocked = Physics2D.Raycast(low, forward, obstacleRayDistance, obstacleLayer).collider != null;
        bool highBlocked = Physics2D.Raycast(high, forward, obstacleRayDistance, obstacleLayer).collider != null;

        if (lowBlocked && !highBlocked)
        {
            rb.linearVelocity = new Vector2(rb.linearVelocity.x, jumpForce);
            nextJumpTime = Time.time + jumpCooldown;
        }
    }

    IEnumerator Wait(float time, bool trackPlayer)
    {
        float t = 0f;
        while (t < time)
        {
            if (trackPlayer && player != null) FacePlayer();
            t += Time.deltaTime;
            yield return null;
        }
    }

    float HorizontalDistance() { return Mathf.Abs(player.transform.position.x - transform.position.x); }
    float VerticalDistance() { return Mathf.Abs(player.transform.position.y - transform.position.y); }

    float DirToPlayer()
    {
        return player.transform.position.x >= transform.position.x ? 1f : -1f;
    }

    void FacePlayer()
    {
        if (player == null) return;

        float d = player.transform.position.x - transform.position.x;
        if (Mathf.Abs(d) < 0.05f) return;
        FaceDirection(d > 0f);
    }

    void FaceDirection(bool right)
    {
        if (right != facingRight) Flip();
    }

    void Flip()
    {
        facingRight = !facingRight;
        Vector3 s = transform.localScale;
        s.x *= -1f;
        transform.localScale = s;
    }

    bool PlayerInFront(float reach, float height)
    {
        float dx = (player.transform.position.x - transform.position.x) * FacingSign;
        float dy = Mathf.Abs(player.transform.position.y - transform.position.y);
        return dx >= -0.3f && dx <= reach && dy <= height;
    }

    Vector2 PlayerCenter()
    {
        return playerCol != null ? (Vector2)playerCol.bounds.center : (Vector2)player.transform.position;
    }

    Vector2 MuzzlePos()
    {
        if (modelMuzzle != null) return modelMuzzle.position;   // önce modelin namlusu
        if (muzzle != null) return muzzle.position;
        return (Vector2)transform.position + new Vector2(muzzleOffset.x * FacingSign, muzzleOffset.y);
    }

    Vector3 FrontPoint()
    {
        return transform.position + new Vector3(FacingSign * meleeRange * 0.5f, 0.6f, 0f);
    }

    void SetVelocityAnim(float value)
    {
        if (animator != null && animParams.Contains(velocityParam))
            animator.SetFloat(velocityParam, value);
    }

    void Trigger(string triggerName)
    {
        if (animator != null && !string.IsNullOrEmpty(triggerName) && animParams.Contains(triggerName))
            animator.SetTrigger(triggerName);
    }

    void SetTint(Color c)
    {
        if (sprite != null) sprite.color = c;
    }

    void ResetTint()
    {
        if (sprite != null) sprite.color = baseColor;
    }

    void DropLoot()
    {
        LootDropSystem.AwardGold(minGold, maxGold, 1f);
        LootDropSystem.TryDropLoot(transform.position, lootDropChance, false);
    }

    void OnDrawGizmosSelected()
    {
        Gizmos.color = Color.yellow;
        Gizmos.DrawWireSphere(transform.position, sightRange);

        Gizmos.color = Color.gray;
        Gizmos.DrawWireSphere(transform.position, hearingRange);

        Gizmos.color = new Color(1f, 0.5f, 0f);
        Gizmos.DrawWireSphere(transform.position, shootRange);
        Gizmos.DrawWireSphere(transform.position, preferredDistance);

        Gizmos.color = Color.red;
        Gizmos.DrawWireSphere(transform.position, meleeRange);
    }
}