using System.Collections.Generic;
using System.Text;
using UnityEngine;

public class EnemyController : MonoBehaviour, IDamageable, IHealthBarTarget
{
    [Header("Can Barı")]
    [SerializeField] string barName = "Düşman";
    float startHp;

    public bool IsTargetingPlayer => !isDead && currentState != State.idle;
    public float Health01 => startHp > 0f ? enemyHp / startHp : 0f;
    public string BarName => barName;
    public int BarPriority => 0;

    [Header("Jump & Obstacle Settings")]
    [SerializeField] private float jumpForce = 10f;
    [SerializeField] private float jumpCooldown = 0.5f;
    [SerializeField] private Transform groundCheck;
    [SerializeField] private float groundCheckRadius = 0.2f;
    [SerializeField] private Transform obstacleCheck;
    [SerializeField] private float obstacleRayDistance = 0.8f;
    [SerializeField] private float maxObstacleHeight = 1.5f;
    [SerializeField] private LayerMask obstacleLayer;

    private bool isGrounded;
    private float nextJumpTime = 0f;
    public float enemyHp;
    Rigidbody2D rb;
    bool isDead = false;
    MeshFilter filter;

    [Header("Weapon Settings")]
    [SerializeField] private Weapon currentWeapon;
    [SerializeField] private Transform handTransform;
    private GameObject spawnedWeapon;
    private float weaponDamage;
    [Tooltip("Silah atanmamışsa ya da silahın Attack Damage değeri 0 ise bu hasar verilir.")]
    [SerializeField] private float fallbackDamage = 10f;

    [Header("Loot & Gold")]
    [SerializeField, Range(0f, 1f)] private float lootDropChance = 0.25f;
    [SerializeField] private int minGold = 100;
    [SerializeField] private int maxGold = 170;

    [Header("State Stats")]
    [SerializeField] float range;
    float attackRange;
    [SerializeField] float aCd;
    Transform player;

    [Header("Movement Stats")]
    [SerializeField] private float patrolSpeed;
    [SerializeField] private float chaseSpeed;

    [Header("Tempo (hız ayarı)")]
    [Tooltip("1 = eski hız. Saldırı cooldown'ı bu değere bölünür, saldırı sırasında animasyon bu kadar hızlı oynar.")]
    [SerializeField, Range(0.5f, 3f)] private float attackTempo = 1.5f;
    [Tooltip("Kovalama hız çarpanı (animasyon da aynı oranda hızlanır). Devriye etkilenmez.")]
    [SerializeField, Range(0.5f, 2f)] private float moveTempo = 1.25f;
    private bool facingRight = false;

    [Header("Patrol Settings")]
    [SerializeField] Transform edgeDetector;
    [SerializeField] float rayDistance = 1f;
    [SerializeField] LayerMask groundLayer;
    private float nextAt = 0f;

    [Header("Animator")]
    [SerializeField] Animator animator;
    [Tooltip("Animator'daki Float parametresinin adı, birebir aynı olmalı")]
    [SerializeField] private string velocityParam = "Velocity";
    [Tooltip("Animator'daki Trigger parametresinin adı, birebir aynı olmalı")]
    [SerializeField] private string attackTrigger = "Attack";
    [SerializeField] private string damageTrigger = "Damage";
    [SerializeField] private string dieTrigger = "Die";
    [SerializeField] private float destroyDelay = 0.5f;
    private bool hasVelocityParam;
    private string velocityName;
    private AnimatorControllerParameterType velocityType;
    private bool hasDamageParam;
    private bool hasAttackParam;
    private bool hasDieParam;

    [Header("Ses")]
    [SerializeField] private AudioSource audioSource;
    [SerializeField, Range(0f, 1f)] private float sfxVolume = 1f;
    [SerializeField] private AudioClip alertClip;
    [SerializeField] private AudioClip footstepClip;
    [SerializeField] private float stepDistance = 0.9f;
    [SerializeField] private AudioClip jumpClip;
    [SerializeField] private AudioClip hurtClip;
    [SerializeField] private AudioClip deathClip;
    [SerializeField] private AudioClip attackClip;
    [SerializeField] private AudioClip hitClip;
    private float nextStepTime;

    [Header("Patrol")]
    [SerializeField] private float timeToTurn = 3f;
    public static List<GameObject> allEnemies = new List<GameObject>();
    private float currentPatrolTime = 0f;

    public enum State
    {
        idle,
        chase,
        attack
    }

    public State currentState;

    private void Awake()
    {
        currentState = State.idle;
        startHp = enemyHp;
        rb = GetComponent<Rigidbody2D>();
        allEnemies.Add(gameObject);
        EnemyHealthBar.Register(this);

        if (animator == null) animator = GetComponentInChildren<Animator>();

        if (audioSource == null) audioSource = GetComponent<AudioSource>();
        if (audioSource == null) audioSource = gameObject.AddComponent<AudioSource>();
        audioSource.playOnAwake = false;
    }

    private void Start()
    {
        if (PlayerController.Instance != null)
        {
            player = PlayerController.Instance.transform;
        }
        ValidateAnimator();
        EquipWeapon();
    }

    void CheckForObstacles(out bool lowObstacle, out bool highObstacle)
    {
        Vector2 forward = facingRight ? Vector2.right : Vector2.left;
        Vector2 origin = obstacleCheck != null ? (Vector2)obstacleCheck.transform.position : (Vector2)transform.position;
        lowObstacle = Physics2D.Raycast(origin, forward, obstacleRayDistance, obstacleLayer).collider != null;
        highObstacle = Physics2D.Raycast(origin + Vector2.up * maxObstacleHeight, forward, obstacleRayDistance, obstacleLayer).collider != null;
    }

    private void EquipWeapon()
    {
        if (currentWeapon != null)
        {
            aCd = currentWeapon.attackSpeed;
            weaponDamage = currentWeapon.attackDamage;

            if (handTransform != null && currentWeapon.weaponModel != null)
            {
                if (spawnedWeapon != null) Destroy(spawnedWeapon);
                Quaternion spawnRotation = currentWeapon.weaponModel.transform.rotation * Quaternion.Euler(0f, 180f, 0f);

                spawnedWeapon = Instantiate(currentWeapon.weaponModel, handTransform.position, spawnRotation);
                spawnedWeapon.transform.SetParent(handTransform);

                MakeHeldModelInert(spawnedWeapon);
            }
        }
        CalculateRange(spawnedWeapon);
    }

    private void Jump()
    {
        if (!isGrounded || Time.time < nextJumpTime) return;

        rb.linearVelocity = new Vector2(rb.linearVelocity.x, jumpForce);
        nextJumpTime = Time.time + jumpCooldown;
        PlaySound(jumpClip);
    }

    private void MakeHeldModelInert(GameObject model)
    {
        foreach (var c in model.GetComponentsInChildren<Collectible>(true)) c.enabled = false;
        foreach (var c in model.GetComponentsInChildren<Collider2D>(true)) c.enabled = false;
        foreach (var body in model.GetComponentsInChildren<Rigidbody2D>(true)) body.simulated = false;
    }

    private static bool IsMoveType(AnimatorControllerParameterType t)
    {
        return t == AnimatorControllerParameterType.Float || t == AnimatorControllerParameterType.Bool;
    }

    private void ValidateAnimator()
    {
        if (animator == null || animator.runtimeAnimatorController == null)
        {
            Debug.LogWarning($"{name}: Animator ya da Animator Controller atanmamış, animasyonlar çalışmaz.", this);
            return;
        }

        var found = new StringBuilder();
        foreach (var p in animator.parameters)
        {
            found.Append($"'{p.name}' ({p.type})  ");
            if (p.name == velocityParam && IsMoveType(p.type))
            {
                velocityName = p.name;
                velocityType = p.type;
                hasVelocityParam = true;
            }
            if (p.name == attackTrigger && p.type == AnimatorControllerParameterType.Trigger) hasAttackParam = true;
            if (p.name == damageTrigger && p.type == AnimatorControllerParameterType.Trigger) hasDamageParam = true;
            if (p.name == dieTrigger && p.type == AnimatorControllerParameterType.Trigger) hasDieParam = true;
        }

        // Yazılan isim Animator'daki ile tutmuyorsa yürüme/koşma ile ilgili bir parametre aranır
        if (!hasVelocityParam)
        {
            foreach (var p in animator.parameters)
            {
                if (!IsMoveType(p.type)) continue;

                string n = p.name.ToLowerInvariant();
                if (n.Contains("vel") || n.Contains("speed") || n.Contains("walk") || n.Contains("run") || n.Contains("move"))
                {
                    velocityName = p.name;
                    velocityType = p.type;
                    hasVelocityParam = true;
                    Debug.LogWarning($"{name}: '{velocityParam}' parametresi yok, '{p.name}' kullanılıyor. Inspector'daki Velocity Param adını düzeltirsen bu uyarı kalkar.", this);
                    break;
                }
            }
        }

        if (!hasVelocityParam)
            Debug.LogWarning($"{name}: Yürüme için Float/Bool parametre bulunamadı ('{velocityParam}' aranıyor). Animator'daki parametreler: {found}", this);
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

    private void SetAnimSpeed(float speed)
    {
        if (animator != null && !Mathf.Approximately(animator.speed, speed)) animator.speed = speed;
    }

    private void SetVelocityAnim(float value)
    {
        if (animator == null || !hasVelocityParam) return;

        if (velocityType == AnimatorControllerParameterType.Float) animator.SetFloat(velocityName, value);
        else animator.SetBool(velocityName, value > 0.1f);
    }

    private void Update()
    {
        if (isDead) return;

        if (player == null)
        {
            if (PlayerController.Instance == null) return;
            player = PlayerController.Instance.transform;
        }

        StateChanger();
        switch (currentState)
        {
            case State.idle:
                Patrol();
                break;
            case State.chase:
                Chase();
                break;
            case State.attack:
                Attack();
                break;
        }
    }

    private void OnDestroy()
    {
        allEnemies.Remove(gameObject);
        EnemyHealthBar.Unregister(this);
    }

    public void TakeDamage(float attackDamage)
    {
        if (isDead) return;

        enemyHp -= attackDamage;
        if (animator != null && hasDamageParam) animator.SetTrigger(damageTrigger);
        if (enemyHp <= 0)
        {
            Die();
        }
        else
        {
            PlaySound(hurtClip);
        }
    }

    void Die()
    {
        isDead = true;

        if (TryGetComponent(out CapsuleCollider2D coll)) coll.enabled = false;

        if (rb != null)
        {
            rb.linearVelocity = Vector2.zero;
            rb.bodyType = RigidbodyType2D.Kinematic;
        }
        SetVelocityAnim(0f);
        SetAnimSpeed(1f);

        // Bekleyen diğer trigger'lar ölüm animasyonunu bölmesin
        if (animator != null)
        {
            if (hasDamageParam) animator.ResetTrigger(damageTrigger);
            if (hasAttackParam) animator.ResetTrigger(attackTrigger);
            if (hasDieParam) animator.SetTrigger(dieTrigger);
        }

        PlayDeathSound();
        DropLoot();
        Destroy(gameObject, destroyDelay);
    }

    private void Patrol()
    {
        currentPatrolTime += Time.deltaTime;

        Vector2 forward = facingRight ? Vector2.right : Vector2.left;
        RaycastHit2D groundInfo = Physics2D.Raycast(edgeDetector.position, Vector2.down, rayDistance, groundLayer);
        RaycastHit2D wallInfo = Physics2D.Raycast(edgeDetector.position, forward, 0.5f, groundLayer);

        if (currentPatrolTime >= timeToTurn || groundInfo.collider == null || wallInfo.collider != null)
        {
            Flip();
            currentPatrolTime = 0f;
        }

        float direction = facingRight ? 1f : -1f;
        rb.linearVelocity = new Vector2(direction * patrolSpeed, rb.linearVelocity.y);
        SetAnimSpeed(1f);
        SetVelocityAnim(Mathf.Abs(rb.linearVelocity.x));
        if (Mathf.Abs(rb.linearVelocity.y) < 0.1f) PlayFootstep(patrolSpeed);
    }

    void Chase()
    {
        FacePlayer();

        float direction = facingRight ? 1f : -1f;
        rb.linearVelocity = new Vector2(direction * chaseSpeed * moveTempo, rb.linearVelocity.y);
        SetAnimSpeed(moveTempo);
        SetVelocityAnim(Mathf.Abs(rb.linearVelocity.x));
        if (Mathf.Abs(rb.linearVelocity.y) < 0.1f) PlayFootstep(chaseSpeed * moveTempo);
    }

    public void CalculateRange(GameObject equippedWeapon)
    {
        filter = equippedWeapon != null ? equippedWeapon.GetComponentInChildren<MeshFilter>() : null;
        if (filter != null && filter.sharedMesh != null)
        {
            Vector3 boundsSize = filter.sharedMesh.bounds.size;
            float rawLength = Mathf.Max(boundsSize.x, boundsSize.y, boundsSize.z);
            float maxScale = Mathf.Max(filter.transform.lossyScale.x, filter.transform.lossyScale.y, filter.transform.lossyScale.z);
            attackRange = rawLength * maxScale;
        }

        if (attackRange <= 0f)
            Debug.LogWarning($"{name}: Attack Range 0 kaldı (silah modelinde MeshFilter bulunamadı), düşman hiç saldırmayacak. Silah atanmış ve modelinde MeshFilter olmalı.", this);
    }

    void Attack()
    {
        float dir = Mathf.Abs(player.transform.position.x - gameObject.transform.position.x);
        rb.linearVelocity = new Vector2(0, rb.linearVelocity.y);
        SetVelocityAnim(0f);
        SetAnimSpeed(attackTempo);
        FacePlayer();

        if (Time.time >= nextAt && dir < attackRange)
        {
            nextAt = Time.time + aCd / attackTempo;
            if (animator != null && hasAttackParam)
            {
                animator.SetTrigger(attackTrigger);
                PlaySound(attackClip);
            }
        }
    }

    public void DealDamageToPlayer()
    {
        if (player != null && !isDead)
        {
            float playerDistance = Vector2.Distance(transform.position, player.position);
            if (playerDistance <= attackRange)
            {
                float damage = weaponDamage > 0f ? weaponDamage : fallbackDamage;
                if (PlayerController.Instance != null)
                {
                    PlayerController.Instance.TakeDamage(damage);
                    PlaySound(hitClip);
                }
            }
        }
    }

    void FacePlayer()
    {
        if (player.position.x > transform.position.x && !facingRight) Flip();
        else if (player.position.x < transform.position.x && facingRight) Flip();
    }

    void Flip()
    {
        facingRight = !facingRight;
        Vector3 currentScale = transform.localScale;
        currentScale.x *= -1;
        transform.localScale = currentScale;
    }

    private void StateChanger()
    {
        State previousState = currentState;
        float playerDistance = Vector2.Distance(transform.position, player.position);
        if (playerDistance <= attackRange)
        {
            currentState = State.attack;
        }
        else if (playerDistance <= range)
        {
            currentState = State.chase;
        }
        else
        {
            currentState = State.idle;
        }

        // Boştayken oyuncuyu ilk fark ettiği an
        if (previousState == State.idle && currentState != State.idle) PlaySound(alertClip);
    }

    private void OnDrawGizmos()
    {
        Gizmos.color = Color.yellow;
        Gizmos.DrawWireSphere(transform.position, range);

        Gizmos.color = Color.red;
        Gizmos.DrawWireSphere(transform.position, attackRange);

        if (edgeDetector != null)
        {
            Gizmos.color = Color.blue;
            Gizmos.DrawLine(edgeDetector.position, edgeDetector.position + Vector3.down * rayDistance);
        }
    }

    void DropLoot()
    {
        LootDropSystem.AwardGold(minGold, maxGold, 1f);
        LootDropSystem.TryDropLoot(transform.position, lootDropChance, false);
    }
}