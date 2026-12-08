using System.Collections;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Daha zeki ve zor düşman. EnemyController'a benzer yapıda ama:
///  - Görüş (duvar arkasını görmez), arkasındakini sadece yakınsa duyar, kaybedince son görülen yere gider (Search)
///  - Mesafe yönetimi: saldırı hazırsa yaklaşır, değilse açılır, atılma (lunge) için mesafe açar
///  - 2 saldırı: Slash (yakın, hızlı) ve Lunge (orta mesafe atılma, oyuncunun hareketini tahmin eder)
///  - Telegraph: saldırı öncesi renk uyarısı, ilk kısımda oyuncuyu takip eder sonra yönü kilitler
///  - Canı %20'nin altına düşünce enrage: hızlanır, saldırı aralıkları kısalır, güdümlü ağ fırlatır
///  - Ağa yakalanan oyuncuya daha hızlı saldırır
/// </summary>
public class EliteEnemyController : MonoBehaviour, IDamageable
{
    [Header("Health")]
    [SerializeField] float maxHp = 200f;
    [SerializeField, Range(0.05f, 0.5f)] float enrageHpPercent = 0.2f;
    [SerializeField] GameObject enrageVfx;
    float hp;
    bool isDead;
    bool isEnraged;

    [Header("VFX (VFXManager ile oynatılır)")]
    [SerializeField] GameObject slashVfx;          // slash vurduğu anda
    [SerializeField] GameObject lungeVfx;          // atılma sırasında düşmanı takip eder
    [SerializeField] GameObject netCastVfx;        // ağ fırlatılırken
    [SerializeField] Vector2 vfxOffset = new Vector2(0.8f, 0.6f);   // düşmana göre (x yönle çarpılır)

    [Header("Perception")]
    [SerializeField] float sightRange = 12f;
    [SerializeField] float hearingRange = 4f;          // arkasındaki oyuncuyu bu mesafeden fark eder
    [SerializeField] float memoryTime = 4f;            // oyuncuyu kaybettikten sonra aramaya devam süresi
    [SerializeField] Transform eyes;
    [SerializeField] LayerMask sightBlockLayer;        // görüşü kesen duvarlar

    [Header("Movement")]
    [SerializeField] float patrolSpeed = 2f;
    [SerializeField] float chaseSpeed = 5f;
    [SerializeField] float retreatSpeed = 3.5f;
    [SerializeField] float preferredDistance = 3.5f;   // iki saldırı da beklerken tutmaya çalıştığı mesafe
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
    [SerializeField] float maxDropHeight = 1.2f;       // bundan derin uçuruma yürümez
    [SerializeField] float jumpForce = 10f;
    [SerializeField] float jumpCooldown = 0.5f;

    [Header("Attack 1 - Slash (yakın)")]
    [SerializeField] float slashRange = 1.8f;
    [SerializeField] float slashDamage = 12f;
    [SerializeField] float slashWindup = 0.35f;
    [SerializeField] float slashRecovery = 0.45f;
    [SerializeField] float slashCooldown = 1.1f;

    [Header("Attack 2 - Lunge (orta mesafe atılma)")]
    [SerializeField] float lungeMinRange = 3f;
    [SerializeField] float lungeMaxRange = 8f;
    [SerializeField] float lungeDamage = 22f;
    [SerializeField] float lungeTelegraph = 0.6f;
    [SerializeField] float lungeSpeed = 18f;
    [SerializeField] float lungeMaxDistance = 9f;
    [SerializeField] float lungeOvershoot = 1.5f;
    [SerializeField] float lungeHitReach = 1.1f;
    [SerializeField] float lungeRecovery = 0.9f;
    [SerializeField] float lungeCooldown = 4f;

    [Header("Saldırı Ortak")]
    [SerializeField] float attackHeight = 1.5f;        // dikey tolerans, farklı kattaki oyuncuya saldırmaz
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
    [SerializeField] Color lungeTelegraphColor = new Color(1f, 0.3f, 0.3f);
    [SerializeField] Color netTelegraphColor = new Color(0.5f, 0.6f, 1f);

    [Header("Animator")]
    [SerializeField] Animator animator;
    [SerializeField] string velocityParam = "Velocity";
    [SerializeField] string slashTrigger = "Slash";
    [SerializeField] string lungeTrigger = "Lunge";
    [SerializeField] string netTrigger = "Throw";
    [SerializeField] string dieTrigger = "Die";

    public enum State { Patrol, Chase, Search, Combat, Busy }
    public State currentState;

    Rigidbody2D rb;
    Transform player;
    Rigidbody2D playerRb;
    HashSet<string> animParams = new HashSet<string>();
    Color baseColor = Color.white;

    bool facingRight = false;
    bool busy;
    bool seesPlayer;
    float lastSeenTime = -999f;
    Vector2 lastKnownPos;

    float patrolTimer;
    float lookTimer;
    float nextJumpTime;
    float nextSlashTime;
    float nextLungeTime;
    float nextNetTime;

    float FacingSign => facingRight ? 1f : -1f;
    float SpeedMult => isEnraged ? enrageSpeedMultiplier : 1f;
    float CooldownMult => isEnraged ? enrageCooldownMultiplier : 1f;
    bool PlayerNetted => PlayerController.Instance != null && PlayerController.Instance.IsNetted;

    // ---------------- Unity ----------------

    void Awake()
    {
        hp = maxHp;
        rb = GetComponent<Rigidbody2D>();
        if (animator == null) animator = GetComponentInChildren<Animator>();
        if (sprite == null) sprite = GetComponentInChildren<SpriteRenderer>();
        if (sprite != null) baseColor = sprite.color;

        EnemyController.allEnemies.Add(gameObject); // PlayerController.Compass bu listeyi kullanıyor
    }

    void Start()
    {
        CachePlayer();
        ValidateAnimator();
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

    // ---------------- Algı ve durum ----------------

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

        // Arkasındaki oyuncuyu sadece yakınsa duyar (enrage'de her yönü görür)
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
        else currentState = HorizontalDistance() <= lungeMaxRange ? State.Combat : State.Chase;
    }

    float HorizontalDistance()
    {
        return Mathf.Abs(player.position.x - transform.position.x);
    }

    // ---------------- Davranışlar ----------------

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

        // Oyuncu aşağıdaysa uçurumdan inmeyi göze alır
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
                Flip();           // etrafına bakınır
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
        bool lungeReady = Time.time >= nextLungeTime;
        bool sameLevel = dy <= attackHeight;

        // Saldırı seçimi
        if (sameLevel)
        {
            if (slashReady && dx <= slashRange)
            {
                StartCoroutine(SlashRoutine());
                return;
            }

            if (lungeReady && dx >= lungeMinRange && dx <= lungeMaxRange)
            {
                StartCoroutine(LungeRoutine());
                return;
            }
        }

        // Saldırı yoksa mesafe ayarla
        float desired;
        if (!sameLevel) desired = 1f;                       // farklı kattaysa yaklaşıp altına/üstüne girer
        else if (slashReady) desired = slashRange * 0.85f;  // slash hazırsa yaklaş
        else if (lungeReady) desired = lungeMinRange + 0.5f; // lunge için mesafe aç
        else desired = preferredDistance;                   // ikisi de beklemede, güvenli mesafe

        float toPlayer = DirToPlayer();
        if (dx > desired + spacingTolerance) MoveHorizontal(toPlayer, chaseSpeed * SpeedMult, true);
        else if (dx < desired - spacingTolerance) MoveHorizontal(-toPlayer, retreatSpeed * SpeedMult, true);
        else Stop();
    }

    // ---------------- Saldırı 1: Slash ----------------

    IEnumerator SlashRoutine()
    {
        busy = true;
        Stop();
        FacePlayer();
        Trigger(slashTrigger);
        SetTint(slashTelegraphColor);

        float windup = Windup(slashWindup);
        yield return Wait(windup * 0.6f, true);    // ilk kısımda oyuncuyu takip eder
        yield return Wait(windup * 0.4f, false);   // sonra yönü kilitlenir, arkasına geçerek kaçılabilir
        ResetTint();

        VFXManager.Play(slashVfx, VfxPoint(), FacingSign);

        if (PlayerInFront(slashRange, attackHeight))
            DamagePlayer(slashDamage);

        nextSlashTime = Time.time + slashCooldown * CooldownMult;
        yield return Wait(slashRecovery, false);
        busy = false;
    }

    // ---------------- Saldırı 2: Lunge ----------------

    IEnumerator LungeRoutine()
    {
        busy = true;
        Stop();
        FacePlayer();
        Trigger(lungeTrigger);
        SetTint(lungeTelegraphColor);

        float telegraph = Windup(lungeTelegraph);
        yield return Wait(telegraph * 0.7f, true);

        // Hedefi kilitle: oyuncunun hızına göre varış noktasını tahmin eder
        float velX = playerRb != null ? playerRb.linearVelocity.x : 0f;
        float travelTime = HorizontalDistance() / lungeSpeed;
        float targetX = player.position.x + velX * travelTime;

        float dir = Mathf.Sign(targetX - transform.position.x);
        if (dir == 0f) dir = FacingSign;
        FaceDirection(dir > 0f);

        yield return Wait(telegraph * 0.3f, false);
        ResetTint();

        // Atılma sırasında düşmanı takip eden efekt (parent verildiği için yön ölçekten gelir)
        VFXManager.Play(lungeVfx, VfxPoint(), 0f, transform, lungeMaxDistance / lungeSpeed + 0.3f);

        // Atılma
        float maxDist = Mathf.Min(lungeMaxDistance, Mathf.Abs(targetX - transform.position.x) + lungeOvershoot);
        float travelled = 0f;
        bool hit = false;

        while (travelled < maxDist)
        {
            if (IsLedgeAhead(dir) || IsWallAhead(dir)) break;

            rb.linearVelocity = new Vector2(dir * lungeSpeed, rb.linearVelocity.y);
            travelled += lungeSpeed * Time.deltaTime;

            if (!hit && PlayerInFront(lungeHitReach, attackHeight))
            {
                DamagePlayer(lungeDamage);
                hit = true;
            }
            yield return null;
        }

        Stop();
        nextLungeTime = Time.time + lungeCooldown * CooldownMult;
        yield return Wait(lungeRecovery, false);   // atılma sonrası savunmasız kalır
        busy = false;
    }

    // ---------------- Enrage: Güdümlü ağ ----------------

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
        nextNetTime = Time.time + 0.4f;   // faza girer girmez ilk ağı atar

        VFXManager.Play(enrageVfx, transform.position, 0f, transform);
    }

    // ---------------- Hasar ----------------

    public void TakeDamage(float attackDamage)
    {
        if (isDead) return;

        hp -= attackDamage;

        // Vurulunca oyuncunun yerini bilir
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
        Trigger(dieTrigger);

        DropLoot();
        Destroy(gameObject, 2f);
    }

    void DamagePlayer(float amount)
    {
        if (PlayerController.Instance != null)
            PlayerController.Instance.TakeDamage(amount);
    }

    // Efektin çıkacağı nokta: düşmanın önü (offset.x baktığı yönle çarpılır)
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

    // Ağdaki oyuncuya ve enrage'de daha hızlı saldırır
    float Windup(float baseTime)
    {
        float t = baseTime;
        if (isEnraged) t *= 0.85f;
        if (PlayerNetted) t *= nettedWindupMultiplier;
        return t;
    }

    // ---------------- Hareket yardımcıları ----------------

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

        // Alçak engelse zıplar, yüksek duvarsa zıplamaz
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

    // ---------------- Animator / görsel ----------------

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

    // ---------------- Loot ----------------

    void DropLoot()
    {
        GameObject[] loot = Resources.LoadAll<GameObject>("Loot");
        if (loot.Length == 0) return;

        Dictionary<GameObject, float> lootPool = new Dictionary<GameObject, float>();
        float totalWeight = 0f;

        foreach (GameObject lootPrefab in loot)
        {
            Collectible collect = lootPrefab.GetComponent<Collectible>();
            if (collect != null && collect.weaponData != null)
            {
                float weight = collect.weaponData.dropWeight;
                lootPool.Add(lootPrefab, weight);
                totalWeight += weight;
            }
        }
        if (totalWeight <= 0f) return;

        float randomValue = Random.Range(0f, totalWeight);
        foreach (var item in lootPool)
        {
            if (randomValue < item.Value)
            {
                Instantiate(item.Key, transform.position, Quaternion.identity);
                return;
            }
            randomValue -= item.Value;
        }
    }

    // ---------------- Gizmos ----------------

    void OnDrawGizmosSelected()
    {
        Gizmos.color = Color.yellow;
        Gizmos.DrawWireSphere(transform.position, sightRange);

        Gizmos.color = Color.gray;
        Gizmos.DrawWireSphere(transform.position, hearingRange);

        Gizmos.color = Color.red;
        Gizmos.DrawWireSphere(transform.position, slashRange);

        Gizmos.color = new Color(1f, 0.5f, 0f);
        Gizmos.DrawWireSphere(transform.position, lungeMinRange);
        Gizmos.DrawWireSphere(transform.position, lungeMaxRange);

        Gizmos.color = Color.magenta;
        Gizmos.DrawWireSphere(transform.position, netRange);
    }
}