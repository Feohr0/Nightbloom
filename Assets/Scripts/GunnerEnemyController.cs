using System.Collections;
using System.Collections.Generic;
using UnityEngine;

public class GunnerEnemyController : MonoBehaviour, IDamageable, IHealthBarTarget
{
    [Header("Can Barı")]
    [SerializeField] string barName = "Silahşor";

    public bool IsTargetingPlayer => !isDead && currentState != State.Patrol;
    public float Health01 => maxHp > 0f ? hp / maxHp : 0f;
    public string BarName => barName;
    public int BarPriority => 0;

    public enum State { Patrol, Chase, Attack }
    public State currentState;

    [Header("Health")]
    [SerializeField] float maxHp = 60f;

    [Header("Weapon (sadece model)")]
    [Tooltip("Tabanca modeli (prefab). Weapon class'ı kullanılmaz; hasar ve şarjör süresi aşağıdaki Bullet Damage / Reload Time alanlarından gelir.")]
    [SerializeField] GameObject weaponModel;
    [SerializeField] Transform handTransform;
    [Tooltip("Model prefab'ının içinde namlu ucunu işaret eden boş child'ın adı (büyük/küçük harf fark etmez). Bulunamazsa Muzzle, Fire, FirePoint, MuzzlePoint adları da denenir. Bulunursa mermi oradan çıkar.")]
    [SerializeField] string muzzleChildName = "Fire";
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

    [Header("Tempo (hız ayarı)")]
    [Tooltip("1 = eski hız. Ateş öncesi bekleme, şarjör (reload), takla, kabza süreleri ve cooldown'lar bu değere bölünür; saldırı animasyonları bu kadar hızlı oynar.")]
    [SerializeField, Range(0.5f, 3f)] float attackTempo = 1.5f;
    [Tooltip("Kovalama / geri çekilme hız çarpanı (devriye etkilenmez).")]
    [SerializeField, Range(0.5f, 2f)] float moveTempo = 1.25f;

    [Header("Saldırı 1 - Tabanca")]
    [SerializeField] PistolBullet bulletPrefab;
    [SerializeField] Transform muzzle;
    [SerializeField] Vector2 muzzleOffset = new Vector2(0.7f, 0.5f);
    [SerializeField] LayerMask bulletMask;
    [SerializeField] float bulletDamage = 8f;
    [SerializeField] float bulletSpeed = 14f;
    [SerializeField] float bulletLifetime = 2.5f;
    [SerializeField] float shotWindup = 0.5f;
    [SerializeField] float reloadTime = 2.5f;
    [SerializeField, Range(0f, 1f)] float aimLead = 0.8f;
    [SerializeField, Range(0f, 10f)] float spreadAngle = 3f;

    [Header("Roll - ateşten önce geri takla")]
    [SerializeField] bool rollBeforeShoot = true;
    [SerializeField] float rollDistance = 3f;
    [SerializeField] float rollDuration = 0.6f;
    [Tooltip("Arkada duvar/uçurum yüzünden takla mesafesi kısalırsa, bundan kısaysa takla atılmaz.")]
    [SerializeField] float minRollDistance = 1f;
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

    [Header("Ses")]
    [SerializeField] AudioSource audioSource;
    [SerializeField, Range(0f, 1f)] float sfxVolume = 1f;
    [SerializeField] AudioClip alertClip;
    [SerializeField] AudioClip footstepClip;
    [SerializeField] float stepDistance = 0.9f;
    [SerializeField] AudioClip jumpClip;
    [SerializeField] AudioClip hurtClip;
    [SerializeField] AudioClip deathClip;
    [SerializeField] AudioClip aimClip;
    [SerializeField] AudioClip shootClip;
    [SerializeField] AudioClip reloadClip;
    [SerializeField] AudioClip rollClip;
    [SerializeField] AudioClip whipSwingClip;
    [SerializeField] AudioClip whipHitClip;

    [Header("Telegraph Renkleri (opsiyonel)")]
    [SerializeField] SpriteRenderer sprite;
    [SerializeField] Color shootTelegraphColor = new Color(1f, 0.85f, 0.3f);
    [SerializeField] Color whipTelegraphColor = new Color(1f, 0.3f, 0.3f);

    [Header("Hasar Tepkisi")]
    [Tooltip("İki hasar animasyonu arasındaki en az süre (sn). Sürekli vurulunca düşman hasar animasyonunda donup kalmasın. Can yine her vuruşta düşer.")]
    [SerializeField] float hurtReactionCooldown = 0.5f;
    [Tooltip("Açıksa ateş/kabza/takla sırasında hasar animasyonu oynatılmaz, saldırı bölünmez. Can yine düşer.")]
    [SerializeField] bool noHurtReactionWhileAttacking = true;

    [Header("Animator")]
    [SerializeField] Animator animator;
    [SerializeField] string velocityParam = "Velocity";
    [SerializeField] string shootTrigger = "Shoot";
    [SerializeField] string whipTrigger = "Whip";
    [SerializeField] string rollTrigger = "Roll";
    [SerializeField] string damageTrigger = "Damage";
    [SerializeField] string dieTrigger = "Die";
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
    float nextStepTime;
    float nextHurtReactionTime;
    int defaultStateHash;
    bool warnedNoBullet;
    bool warnedNoLineOfSight;

    static readonly string[] muzzleFallbackNames = { "Muzzle", "Fire", "FirePoint", "MuzzlePoint" };

    float FacingSign => facingRight ? 1f : -1f;

    void Awake()
    {
        hp = maxHp;
        rb = GetComponent<Rigidbody2D>();
        if (animator == null) animator = GetComponentInChildren<Animator>();
        if (sprite == null) sprite = GetComponentInChildren<SpriteRenderer>();
        if (sprite != null) baseColor = sprite.color;

        if (audioSource == null) audioSource = GetComponent<AudioSource>();
        if (audioSource == null) audioSource = gameObject.AddComponent<AudioSource>();
        audioSource.playOnAwake = false;

        EnemyController.allEnemies.Add(gameObject);
        EnemyHealthBar.Register(this);
    }

    void Start()
    {
        CachePlayer();
        EquipWeapon();

        if (animator != null && animator.runtimeAnimatorController != null)
        {
            foreach (var p in animator.parameters) animParams.Add(p.name);

            // Başlangıç (genelde Idle/yürüme) state'i; hasar/saldırı animasyonu takılırsa buraya dönülür
            animator.Update(0f);
            defaultStateHash = animator.GetCurrentAnimatorStateInfo(0).fullPathHash;
        }
    }

    void OnDestroy()
    {
        EnemyController.allEnemies.Remove(gameObject);
        EnemyHealthBar.Unregister(this);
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

        RecoverStuckAnimation();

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

        // Namlu, modelin içindeki child'dır (ör. "Fire"); model değişince namlu da onunla değişir
        modelMuzzle = FindMuzzle(spawnedWeapon);

        if (modelMuzzle == null)
        {
            var names = new List<string>();
            foreach (Transform t in spawnedWeapon.GetComponentsInChildren<Transform>(true))
                if (t != spawnedWeapon.transform) names.Add(t.name);

            Debug.LogWarning($"GunnerEnemyController: Silah modelinde namlu child'ı bulunamadı (aranan: '{muzzleChildName}'). Mermi yedek konumdan çıkacak. Modelin child'ları: [{string.Join(", ", names)}]", this);
        }
    }

    // Önce Inspector'daki ad, bulunamazsa yaygın namlu adları aranır; büyük/küçük harf ve baştaki/sondaki boşluk önemsenmez
    Transform FindMuzzle(GameObject model)
    {
        Transform[] all = model.GetComponentsInChildren<Transform>(true);

        if (!string.IsNullOrEmpty(muzzleChildName))
        {
            string wanted = muzzleChildName.Trim();
            foreach (Transform t in all)
                if (t != model.transform && string.Equals(t.name.Trim(), wanted, System.StringComparison.OrdinalIgnoreCase))
                    return t;
        }

        foreach (string candidate in muzzleFallbackNames)
            foreach (Transform t in all)
                if (t != model.transform && string.Equals(t.name.Trim(), candidate, System.StringComparison.OrdinalIgnoreCase))
                    return t;

        return null;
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

        // Devriyedeyken oyuncuyu ilk fark ettiği an
        if (currentState == State.Patrol) PlaySound(alertClip);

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
        MoveHorizontal(dir, chaseSpeed * moveTempo, !playerBelow);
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
                MoveHorizontal(-toPlayer, retreatSpeed * moveTempo, true);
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

        if (shootReady && dx <= shootRange)
        {
            if (HasLineOfSight())
            {
                StartCoroutine(ShootRoutine());
                return;
            }

            WarnNoLineOfSight();
        }

        if (dx < preferredDistance - spacingTolerance && CanMove(-toPlayer))
            MoveHorizontal(-toPlayer, retreatSpeed * moveTempo, true);
        else if (dx > preferredDistance + spacingTolerance)
            MoveHorizontal(toPlayer, chaseSpeed * 0.7f * moveTempo, true);
        else
            Stop();
    }

    IEnumerator ShootRoutine()
    {
        busy = true;
        SetAnimSpeed(attackTempo);
        Stop();

        // Ateşten önce oyuncuya dönük kalarak oyuncudan uzağa geri takla atar, sonra ateş eder
        float rollDir = -DirToPlayer();
        float rollDist = GetRollDistance(rollDir, out string rollBlocker);
        if (rollDist > 0f) yield return RollBackRoutine(rollDir, rollDist);
        else WarnNoRoll(rollBlocker);

        FacePlayer();
        Trigger(shootTrigger);
        SetTint(shootTelegraphColor);
        PlaySound(aimClip);

        yield return Wait(shotWindup / attackTempo, true);
        ResetTint();

        // Her seferinde tek mermi
        if (HasLineOfSight())
        {
            FacePlayer();
            FireBullet();
        }
        else
        {
            WarnNoLineOfSight();
        }

        nextShootTime = Time.time + reloadTime / attackTempo;
        yield return Wait(0.3f / attackTempo, false);
        PlaySound(reloadClip);
        SetAnimSpeed(1f);
        busy = false;
    }

    void FireBullet()
    {
        if (bulletPrefab == null)
        {
            if (!warnedNoBullet)
            {
                warnedNoBullet = true;
                Debug.LogWarning("GunnerEnemyController: Bullet Prefab atanmamış. Sahnedeki/spawn edilen düşman objesinin Inspector'ında boş olabilir.", this);
            }
            return;
        }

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
        PlaySound(shootClip);
    }

    // Mermi hiç çıkmıyorsa en sık sebep: namludan oyuncuya giden çizgi bir şeye çarpıyor
    void WarnNoLineOfSight()
    {
        if (warnedNoLineOfSight) return;
        warnedNoLineOfSight = true;

        Vector2 from = MuzzlePos();
        RaycastHit2D hit = Physics2D.Linecast(from, PlayerCenter(), sightBlockLayer);
        string blocker = hit.collider != null ? hit.collider.name : "?";

        Debug.LogWarning($"GunnerEnemyController: Ateş edilemiyor. Namlu ({from}) ile oyuncu arasındaki çizgi '{blocker}' tarafından engelleniyor. Namlu zemin/duvarın içinde kalıyor ya da Sight Block Layer'da düşmanın/oyuncunun kendi layer'ı seçili olabilir.", this);
    }

    // Takla mesafesi: duvar ya da uçurum varsa taklayı iptal etmek yerine mesafe kısaltılır.
    // Çok kısalırsa (minRollDistance altı) 0 döner ve nedeni blocker'a yazılır.
    float GetRollDistance(float dir, out string blocker)
    {
        blocker = null;

        if (!rollBeforeShoot)
        {
            blocker = "Roll Before Shoot kapalı.";
            return 0f;
        }

        float limit = rollDistance;
        Vector2 chest = (Vector2)transform.position + Vector2.up * 0.5f;

        // Arkadaki duvar (düşmanın kendi collider'ı sayılmaz)
        float wallDist = DistanceToObstacle(chest, dir, rollDistance + 0.3f);
        if (wallDist >= 0f)
        {
            limit = Mathf.Min(limit, wallDist - 0.3f);
            blocker = "Arkada duvar/engel var (Obstacle Layer).";
        }

        // Taklayla oyuncu görüş alanının dışına çıkmasın (mermi menzili uzun olduğu için atış menzili aranmaz)
        float sightLimit = sightRange - HorizontalDistance();
        if (sightLimit < limit)
        {
            limit = sightLimit;
            blocker = "Takla sonrası oyuncu Sight Range dışında kalırdı.";
        }

        // Uçurumdan yuvarlanmasın: yol boyunca 0.25'lik adımlarla zemin aranır, zemin biterse orada durulur
        const float step = 0.25f;
        float safe = 0f;
        for (float d = step; d <= limit + 0.001f; d += step)
        {
            Vector2 point = chest + new Vector2(dir * d, 0f);
            if (Physics2D.Raycast(point, Vector2.down, 0.5f + maxDropHeight, groundLayer).collider == null)
            {
                blocker = "Takla yolunda zemin yok (uçurum) ya da Ground Layer boş.";
                break;
            }
            safe = d;
        }

        if (safe < minRollDistance)
        {
            if (blocker == null) blocker = "Takla mesafesi çok kısa.";
            blocker += $" (hesaplanan güvenli mesafe: {safe:F2}, gereken en az: {minRollDistance:F2})";
            return 0f;
        }

        blocker = null;
        return safe;
    }

    // Verilen yönde ilk engelin uzaklığı (düşmanın kendi collider'ları atlanır); engel yoksa -1
    float DistanceToObstacle(Vector2 origin, float dir, float maxDistance)
    {
        RaycastHit2D[] hits = Physics2D.RaycastAll(origin, Vector2.right * dir, maxDistance, obstacleLayer);
        foreach (RaycastHit2D h in hits)
        {
            if (h.collider == null || h.collider.transform.IsChildOf(transform)) continue;
            return h.distance;
        }
        return -1f;
    }

    bool warnedNoRoll;

    void WarnNoRoll(string reason)
    {
        if (warnedNoRoll) return;
        warnedNoRoll = true;
        Debug.LogWarning($"GunnerEnemyController: Geri takla atılmadı. {reason}", this);
    }

    IEnumerator RollBackRoutine(float dir, float distance)
    {
        isRolling = true;

        FacePlayer();   // dönmez: oyuncuya bakarken geriye doğru takla atar (hareket yönü dir ile belirlenir)
        Trigger(rollTrigger);
        PlaySound(rollClip);

        float dur = Mathf.Max(0.01f, rollDuration / attackTempo);
        float speed = distance / dur;   // mesafe aynı kalır, daha hızlı gider
        float t = 0f;

        while (t < dur)
        {
            if (moveWithCode)
            {
                bool wallAhead = DistanceToObstacle((Vector2)transform.position + Vector2.up * 0.5f, dir, obstacleRayDistance) >= 0f;
                float vx = wallAhead ? 0f : dir * speed;   // duvara çarparsa durur (kendi collider'ı duvar sayılmaz)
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
        FacePlayer();
    }

    IEnumerator WhipRoutine()
    {
        busy = true;
        SetAnimSpeed(attackTempo);
        Stop();
        FacePlayer();
        Trigger(whipTrigger);
        SetTint(whipTelegraphColor);

        float windup = meleeWindup / attackTempo;
        yield return Wait(windup * 0.6f, true);
        yield return Wait(windup * 0.4f, false);
        ResetTint();

        VFXManager.Play(whipVfx, FrontPoint(), FacingSign);
        PlaySound(whipSwingClip);

        if (PlayerInFront(meleeRange, attackHeight))
        {
            player.TakeDamage(meleeDamage);
            PlaySound(whipHitClip);
            player.Launch(new Vector2(FacingSign * meleeKnockback.x, meleeKnockback.y), 0.2f);
        }

        nextMeleeTime = Time.time + meleeCooldown / attackTempo;
        yield return Wait(meleeRecovery / attackTempo, false);
        SetAnimSpeed(1f);
        busy = false;
    }

    public void TakeDamage(float amount)
    {
        if (isDead) return;

        hp -= amount;

        // Hasar animasyonu: takla/saldırı klibini bölmesin, art arda vuruşta da her seferinde baştan başlamasın
        bool canReact = !isRolling
            && !(noHurtReactionWhileAttacking && busy)
            && Time.time >= nextHurtReactionTime;
        if (canReact)
        {
            Trigger(damageTrigger);
            nextHurtReactionTime = Time.time + hurtReactionCooldown;
        }

        if (player != null)
        {
            lastSeenTime = Time.time;
            lastKnownPos = player.transform.position;
            if (!busy) FacePlayer();
        }

        if (hp <= 0f) Die();
        else PlaySound(hurtClip);
    }

    void Die()
    {
        isDead = true;
        busy = false;
        StopAllCoroutines();
        SetAnimSpeed(1f);
        ResetTint();

        foreach (Collider2D c in GetComponents<Collider2D>()) c.enabled = false;

        if (rb != null)
        {
            rb.linearVelocity = Vector2.zero;
            rb.bodyType = RigidbodyType2D.Kinematic;
        }

        SetVelocityAnim(0f);

        // Bekleyen diğer trigger'lar ölüm animasyonunu bölmesin
        if (animator != null)
            foreach (string t in new[] { damageTrigger, shootTrigger, whipTrigger, rollTrigger })
                if (animParams.Contains(t)) animator.ResetTrigger(t);
        Trigger(dieTrigger);

        PlayDeathSound();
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
        if (IsGrounded()) PlayFootstep(speed);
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
            PlaySound(jumpClip);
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

    void PlaySound(AudioClip clip)
    {
        if (clip != null && audioSource != null) audioSource.PlayOneShot(clip, sfxVolume);
    }

    // Adım sesi: hız arttıkça adımlar sıklaşır
    void PlayFootstep(float speed)
    {
        if (speed <= 0f || Time.time < nextStepTime) return;

        PlaySound(footstepClip);
        nextStepTime = Time.time + stepDistance / speed;
    }

    // Düşman yok edilince ses yarıda kesilmesin diye ayrı bir objede çalar
    void PlayDeathSound()
    {
        if (audioSource != null) audioSource.Stop();
        if (deathClip == null) return;

        GameObject temp = new GameObject("DeathSound");
        temp.transform.position = transform.position;

        AudioSource source = temp.AddComponent<AudioSource>();
        if (audioSource != null)
        {
            source.outputAudioMixerGroup = audioSource.outputAudioMixerGroup;
            source.spatialBlend = audioSource.spatialBlend;
        }
        source.PlayOneShot(deathClip, sfxVolume);
        Destroy(temp, deathClip.length);
    }

    // Hasar/saldırı klibi bitip hiçbir geçiş çalışmadıysa son karede donar; başlangıç state'ine döndürür
    void RecoverStuckAnimation()
    {
        if (busy || animator == null || defaultStateHash == 0 || animator.runtimeAnimatorController == null) return;
        if (animator.IsInTransition(0)) return;

        AnimatorStateInfo info = animator.GetCurrentAnimatorStateInfo(0);
        if (info.fullPathHash == defaultStateHash || info.loop || info.normalizedTime < 1f) return;

        animator.CrossFade(defaultStateHash, 0.1f, 0);
    }

    void SetAnimSpeed(float speed)
    {
        if (animator != null) animator.speed = speed;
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