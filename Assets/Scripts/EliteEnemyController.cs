using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Serialization;

public class EliteEnemyController : MonoBehaviour, IDamageable
{
    [Header("Health")]
    [SerializeField] float maxHp = 200f;
    [SerializeField, Range(0.05f, 0.5f)] float enrageHpPercent = 0.2f;
    [SerializeField] GameObject enrageVfx;
    float hp;
    bool isDead;
    bool isEnraged;

    [Header("Weapon Settings")]
    [SerializeField] Weapon currentWeapon;
    [SerializeField] Transform handTransform;
    GameObject spawnedWeapon;

    [Header("Loot & Gold")]
    [SerializeField, Range(0f, 1f)] float lootDropChance = 0.45f;
    [SerializeField] int minGold = 100;
    [SerializeField] int maxGold = 170;

    [Header("VFX (VFXManager ile oynatılır)")]
    [SerializeField] GameObject slashVfx;
    [SerializeField, FormerlySerializedAs("lungeVfx")] GameObject spinVfx;
    [SerializeField] GameObject netCastVfx;
    [SerializeField] Vector2 vfxOffset = new Vector2(0.8f, 0.6f);

    [Header("Perception")]
    [SerializeField] float sightRange = 12f;
    [SerializeField] float hearingRange = 4f;
    [SerializeField] float memoryTime = 4f;
    [SerializeField] Transform eyes;
    [SerializeField] LayerMask sightBlockLayer;

    [Header("Movement")]
    [SerializeField] float patrolSpeed = 2f;
    [SerializeField] float chaseSpeed = 5f;
    [SerializeField] float retreatSpeed = 3.5f;
    [SerializeField] float preferredDistance = 3.5f;
    [SerializeField] float spacingTolerance = 0.5f;
    [SerializeField] float enrageSpeedMultiplier = 1.3f;
    [SerializeField] float enrageCooldownMultiplier = 0.7f;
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

    [Header("Attack 1 - Slash (yakın)")]
    [SerializeField] float slashRange = 1.8f;
    [SerializeField] float slashDamage = 12f;
    [SerializeField] float slashWindup = 0.35f;
    [SerializeField] float slashRecovery = 0.45f;
    [SerializeField] float slashCooldown = 1.1f;

    [Header("Attack 2 - Spin (dönerek saldırı)")]
    [SerializeField, FormerlySerializedAs("lungeMinRange")] float spinMinRange = 3f;
    [SerializeField, FormerlySerializedAs("lungeMaxRange")] float spinMaxRange = 8f;
    [SerializeField, FormerlySerializedAs("lungeDamage")] float spinDamage = 22f;
    [SerializeField, FormerlySerializedAs("lungeTelegraph")] float spinTelegraph = 0.6f;
    [SerializeField] float spinDuration = 0.9f;
    [SerializeField] float spinSpeed = 9f;
    [SerializeField] float spinHitRadius = 1.5f;
    [SerializeField, FormerlySerializedAs("lungeRecovery")] float spinRecovery = 0.9f;
    [SerializeField, FormerlySerializedAs("lungeCooldown")] float spinCooldown = 4f;

    [Header("Saldırı Ortak")]
    [SerializeField] float attackHeight = 1.5f;
    [SerializeField, Range(0.3f, 1f)] float nettedWindupMultiplier = 0.6f;

    [Header("Enrage - Güdümlü Ağ")]
    [SerializeField] HomingNet netPrefab;
    [SerializeField] Transform netSpawn;
    [SerializeField] float netCooldown = 7f;
    [SerializeField] float netRange = 14f;
    [SerializeField] float netMinRange = 2.5f;
    [SerializeField] float netWindup = 0.5f;
    [SerializeField] float netRecovery = 0.6f;

    [Header("Telegraph Renkleri (opsiyonel)")]
    [SerializeField] SpriteRenderer sprite;
    [SerializeField] Color slashTelegraphColor = new Color(1f, 0.85f, 0.3f);
    [SerializeField, FormerlySerializedAs("lungeTelegraphColor")] Color spinTelegraphColor = new Color(1f, 0.3f, 0.3f);
    [SerializeField] Color netTelegraphColor = new Color(0.5f, 0.6f, 1f);

    [Header("Animator")]
    [SerializeField] Animator animator;
    [SerializeField] string velocityParam = "Velocity";
    [SerializeField] string slashTrigger = "Slash";
    [SerializeField] string spinTrigger = "Spin";
    [SerializeField] string netTrigger = "Throw";
    [SerializeField] string damageTrigger = "Damage";
    [SerializeField] float destroyDelay = 0.5f;

    public enum State { Patrol, Chase, Search, Combat, Busy }
    public State currentState;

    Rigidbody2D rb;
    Transform player;
    Rigidbody2D playerRb;
    HashSet<string> animParams = new HashSet<string>();
    Color baseColor = Color.white;

    bool facingRight = false;
    bool busy;
    bool isSpinning;
    bool seesPlayer;
    float lastSeenTime = -999f;
    Vector2 lastKnownPos;

    float patrolTimer;
    float lookTimer;
    float nextJumpTime;
    float nextSlashTime;
    float nextSpinTime;
    float nextNetTime;

    float FacingSign => facingRight ? 1f : -1f;
    float SpeedMult => isEnraged ? enrageSpeedMultiplier : 1f;
    float CooldownMult => isEnraged ? enrageCooldownMultiplier : 1f;
    bool PlayerNetted => PlayerController.Instance != null && PlayerController.Instance.IsNetted;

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
        ValidateAnimator();
        EquipWeapon();
    }

    void OnDestroy()
    {
        EnemyController.allEnemies.Remove(gameObject);
    }

    void CachePlayer()
    {
        if (PlayerController.Instance == null) return;
        player = PlayerController.Instance.transform;
        playerRb = PlayerController.Instance.GetComponent<Rigidbody2D>();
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

        if (busy)
        {
            currentState = State.Busy;
            return;
        }

        if (TryStartNet()) return;

        UpdateState();

        switch (currentState)
        {
            case State.Patrol: Patrol(); break;
            case State.Chase: Chase(); break;
            case State.Search: Search(); break;
            case State.Combat: Combat(); break;
        }
    }

    void EquipWeapon()
    {
        if (currentWeapon == null) return;

        float spinRatio = slashDamage > 0f ? spinDamage / slashDamage : 1f;
        slashDamage = currentWeapon.attackDamage;
        spinDamage = currentWeapon.attackDamage * spinRatio;
        slashCooldown = currentWeapon.attackSpeed;

        if (handTransform == null || currentWeapon.weaponModel == null) return;

        if (spawnedWeapon != null) Destroy(spawnedWeapon);
        Quaternion spawnRotation = currentWeapon.weaponModel.transform.rotation * Quaternion.Euler(0f, 180f, 0f);
        spawnedWeapon = Instantiate(currentWeapon.weaponModel, handTransform.position, spawnRotation);
        spawnedWeapon.transform.SetParent(handTransform);

        MakeHeldModelInert(spawnedWeapon);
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
            lastKnownPos = player.position;
        }
    }

    bool CanSeePlayer()
    {
        Vector2 eyePos = eyes != null ? (Vector2)eyes.position : (Vector2)transform.position + Vector2.up * 0.5f;
        Vector2 targetPos = (Vector2)player.position + Vector2.up * 0.5f;

        if (Vector2.Distance(eyePos, targetPos) > sightRange) return false;

        bool inFront = (targetPos.x - transform.position.x) * FacingSign >= 0f;
        float dist = Vector2.Distance(eyePos, targetPos);
        if (!inFront && dist > hearingRange && !isEnraged) return false;

        return Physics2D.Linecast(eyePos, targetPos, sightBlockLayer).collider == null;
    }

    void UpdateState()
    {
        bool aware = seesPlayer || Time.time - lastSeenTime < memoryTime;

        if (!aware) currentState = State.Patrol;
        else if (!seesPlayer) currentState = State.Search;
        else currentState = HorizontalDistance() <= spinMaxRange ? State.Combat : State.Chase;
    }

    float HorizontalDistance()
    {
        return Mathf.Abs(player.position.x - transform.position.x);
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
        float dir = DirToPlayer();
        FaceDirection(dir > 0f);

        bool playerBelow = player.position.y < transform.position.y - 1.5f;
        MoveHorizontal(dir, chaseSpeed * SpeedMult, !playerBelow);
    }

    void Search()
    {
        float dx = lastKnownPos.x - transform.position.x;

        if (Mathf.Abs(dx) > 0.6f)
        {
            float dir = Mathf.Sign(dx);
            FaceDirection(dir > 0f);
            MoveHorizontal(dir, chaseSpeed * 0.8f * SpeedMult, true);
        }
        else
        {
            Stop();
            lookTimer += Time.deltaTime;
            if (lookTimer >= 1f)
            {
                Flip();
                lookTimer = 0f;
            }
        }
    }

    void Combat()
    {
        FacePlayer();

        float dx = HorizontalDistance();
        float dy = Mathf.Abs(player.position.y - transform.position.y);

        bool slashReady = Time.time >= nextSlashTime;
        bool spinReady = Time.time >= nextSpinTime;
        bool sameLevel = dy <= attackHeight;

        if (sameLevel)
        {
            if (slashReady && dx <= slashRange)
            {
                StartCoroutine(SlashRoutine());
                return;
            }

            if (spinReady && dx >= spinMinRange && dx <= spinMaxRange)
            {
                StartCoroutine(SpinRoutine());
                return;
            }
        }

        float desired;
        if (!sameLevel) desired = 1f;
        else if (slashReady) desired = slashRange * 0.85f;
        else if (spinReady) desired = spinMinRange + 0.5f;
        else desired = preferredDistance;

        float toPlayer = DirToPlayer();
        if (dx > desired + spacingTolerance) MoveHorizontal(toPlayer, chaseSpeed * SpeedMult, true);
        else if (dx < desired - spacingTolerance) MoveHorizontal(-toPlayer, retreatSpeed * SpeedMult, true);
        else Stop();
    }

    IEnumerator SlashRoutine()
    {
        busy = true;
        Stop();
        FacePlayer();
        Trigger(slashTrigger);
        SetTint(slashTelegraphColor);

        float windup = Windup(slashWindup);
        yield return Wait(windup * 0.6f, true);
        yield return Wait(windup * 0.4f, false);
        ResetTint();

        VFXManager.Play(slashVfx, VfxPoint(), FacingSign);

        if (PlayerInFront(slashRange, attackHeight))
            DamagePlayer(slashDamage);

        nextSlashTime = Time.time + slashCooldown * CooldownMult;
        yield return Wait(slashRecovery, false);
        busy = false;
    }

    IEnumerator SpinRoutine()
    {
        busy = true;
        Stop();
        FacePlayer();
        SetTint(spinTelegraphColor);

        float telegraph = Windup(spinTelegraph);
        yield return Wait(telegraph * 0.7f, true);
        yield return Wait(telegraph * 0.3f, false);
        ResetTint();

        isSpinning = true;
        Trigger(spinTrigger);
        VFXManager.Play(spinVfx, transform.position + Vector3.up * vfxOffset.y, 0f, transform, spinDuration + 0.3f);

        float dir = FacingSign;
        float elapsed = 0f;
        bool hit = false;

        while (elapsed < spinDuration)
        {
            bool blocked = IsLedgeAhead(dir) || IsWallAhead(dir);
            rb.linearVelocity = new Vector2(blocked ? 0f : dir * spinSpeed, rb.linearVelocity.y);

            if (!hit && PlayerAround(spinHitRadius, attackHeight))
            {
                DamagePlayer(spinDamage);
                hit = true;
            }

            elapsed += Time.deltaTime;
            yield return null;
        }

        isSpinning = false;
        Stop();
        nextSpinTime = Time.time + spinCooldown * CooldownMult;
        yield return Wait(spinRecovery, false);
        busy = false;
    }

    bool TryStartNet()
    {
        if (!isEnraged || netPrefab == null || Time.time < nextNetTime) return false;
        if (!seesPlayer || PlayerNetted) return false;

        float dist = Vector2.Distance(transform.position, player.position);
        if (dist > netRange || dist < netMinRange) return false;

        StartCoroutine(NetRoutine());
        return true;
    }

    IEnumerator NetRoutine()
    {
        busy = true;
        Stop();
        FacePlayer();
        Trigger(netTrigger);
        SetTint(netTelegraphColor);

        yield return Wait(netWindup, true);
        ResetTint();

        Vector3 pos = netSpawn != null
            ? netSpawn.position
            : transform.position + new Vector3(FacingSign * 0.5f, 0.8f, 0f);

        VFXManager.Play(netCastVfx, pos, FacingSign);

        HomingNet net = Instantiate(netPrefab, pos, Quaternion.identity);
        net.Init(player);

        nextNetTime = Time.time + netCooldown * CooldownMult;
        yield return Wait(netRecovery, false);
        busy = false;
    }

    void EnterEnrage()
    {
        isEnraged = true;
        nextNetTime = Time.time + 0.4f;

        VFXManager.Play(enrageVfx, transform.position, 0f, transform);
    }

    public void TakeDamage(float attackDamage)
    {
        if (isDead) return;

        hp -= attackDamage;
        if (!isSpinning || hp <= 0f) Trigger(damageTrigger);

        if (player != null)
        {
            lastSeenTime = Time.time;
            lastKnownPos = player.position;
            if (!busy) FacePlayer();
        }

        if (hp <= 0f)
        {
            Die();
            return;
        }

        if (!isEnraged && hp <= maxHp * enrageHpPercent)
            EnterEnrage();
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

    void DamagePlayer(float amount)
    {
        if (PlayerController.Instance != null)
            PlayerController.Instance.TakeDamage(amount);
    }

    Vector3 VfxPoint()
    {
        return transform.position + new Vector3(vfxOffset.x * FacingSign, vfxOffset.y, 0f);
    }

    bool PlayerInFront(float reach, float height)
    {
        float dx = (player.position.x - transform.position.x) * FacingSign;
        float dy = Mathf.Abs(player.position.y - transform.position.y);
        return dx >= -0.3f && dx <= reach && dy <= height;
    }

    bool PlayerAround(float radius, float height)
    {
        float dx = Mathf.Abs(player.position.x - transform.position.x);
        float dy = Mathf.Abs(player.position.y - transform.position.y);
        return dx <= radius && dy <= height;
    }

    float Windup(float baseTime)
    {
        float t = baseTime;
        if (isEnraged) t *= 0.85f;
        if (PlayerNetted) t *= nettedWindupMultiplier;
        return t;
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

    float DirToPlayer()
    {
        float d = player.position.x - transform.position.x;
        return d >= 0f ? 1f : -1f;
    }

    void FacePlayer()
    {
        float d = player.position.x - transform.position.x;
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

    void ValidateAnimator()
    {
        if (animator == null || animator.runtimeAnimatorController == null) return;
        foreach (var p in animator.parameters) animParams.Add(p.name);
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

        Gizmos.color = Color.red;
        Gizmos.DrawWireSphere(transform.position, slashRange);

        Gizmos.color = new Color(1f, 0.5f, 0f);
        Gizmos.DrawWireSphere(transform.position, spinMinRange);
        Gizmos.DrawWireSphere(transform.position, spinMaxRange);

        Gizmos.color = Color.magenta;
        Gizmos.DrawWireSphere(transform.position, netRange);
    }
}