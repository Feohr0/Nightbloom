using System.Collections.Generic;
using System.Text;
using UnityEngine;

public class EnemyController : MonoBehaviour
{
    public float enemyHp;
    Rigidbody2D rb;
    bool isDead = false;

    [Header("Weapon Settings")]
    [SerializeField] private Weapon currentWeapon; // Düşmanın kullanacağı silah datası
    [SerializeField] private Transform handTransform; // Silahın spawn olacağı el pozisyonu
    private GameObject spawnedWeapon;
    private float weaponDamage; // Silahtan okunacak hasar

    [Header("State Stats")]
    [SerializeField] float range;
    [SerializeField] float attackRange;
    [SerializeField] float aCd; // Artık silahtan okunarak ezilecek
    Transform player;

    [Header("Movement Stats")]
    [SerializeField] private float patrolSpeed;
    [SerializeField] private float chaseSpeed;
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
    private bool hasVelocityParam;
    private bool hasAttackParam;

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
        rb = GetComponent<Rigidbody2D>();
        allEnemies.Add(gameObject);

        if (animator == null) animator = GetComponentInChildren<Animator>();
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
    }
    private void MakeHeldModelInert(GameObject model)
    {
        foreach (var c in model.GetComponentsInChildren<Collectible>(true)) c.enabled = false;
        foreach (var body in model.GetComponentsInChildren<Rigidbody2D>(true)) body.simulated = false;
    }

    private void ValidateAnimator()
    {
        if (animator == null) return;
        if (animator.runtimeAnimatorController == null) return;

        var found = new StringBuilder();
        foreach (var p in animator.parameters)
        {
            found.Append($"'{p.name}' ({p.type})  ");
            if (p.name == velocityParam && p.type == AnimatorControllerParameterType.Float) hasVelocityParam = true;
            if (p.name == attackTrigger && p.type == AnimatorControllerParameterType.Trigger) hasAttackParam = true;
        }
    }

    private void SetVelocityAnim(float value)
    {
        if (animator != null && hasVelocityParam) animator.SetFloat(velocityParam, value);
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
    }

    public void TakeDamage(float attackDamage)
    {
        if (isDead) return;

        enemyHp -= attackDamage;

        if (enemyHp <= 0)
        {
            Die();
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

        DropLoot();
        Destroy(gameObject, 2f);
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
        SetVelocityAnim(Mathf.Abs(rb.linearVelocity.x));
    }

    void Chase()
    {
        FacePlayer();

        float direction = facingRight ? 1f : -1f;
        rb.linearVelocity = new Vector2(direction * chaseSpeed, rb.linearVelocity.y);
        SetVelocityAnim(Mathf.Abs(rb.linearVelocity.x));
    }

    void Attack()
    {
        rb.linearVelocity = new Vector2(0, rb.linearVelocity.y);
        SetVelocityAnim(0f);
        FacePlayer();

        if (Time.time >= nextAt)
        {
            nextAt = Time.time + aCd;
            if (animator != null && hasAttackParam)
            {
                animator.SetTrigger(attackTrigger);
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
                if (player.TryGetComponent(out PlayerCombat pCombat))
                {

                    Debug.Log("Damage dealt " + weaponDamage);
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
        GameObject[] loot = Resources.LoadAll<GameObject>("Loot");
        if (loot.Length == 0) return;

        Dictionary<GameObject, float> lootPool = new Dictionary<GameObject, float>();
        float totalweight = 0f;

        foreach (GameObject lootprefab in loot)
        {
            Collectible collect = lootprefab.GetComponent<Collectible>();
            if (collect != null && collect.weaponData != null)
            {
                float weight = collect.weaponData.dropWeight;
                lootPool.Add(lootprefab, weight);
                totalweight += weight;
            }
            else
            {
                Debug.LogWarning(lootprefab.name + " Weapon Data is Null");
            }
        }
        if (totalweight <= 0) return;

        float randomValue = UnityEngine.Random.Range(0, totalweight);
        foreach (KeyValuePair<GameObject, float> item in lootPool)
        {
            if (randomValue < item.Value)
            {
                Instantiate(item.Key, transform.position, Quaternion.identity);
                return;
            }
            randomValue -= item.Value;
        }
    }
}