using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

[RequireComponent(typeof(Rigidbody2D))]
[RequireComponent(typeof(CapsuleCollider2D))]
public class PlayerController : MonoBehaviour, IDamageable
{
    public Animator anim;
    public float playerHp = 100;
    public int gold = 0;

    [Header("Koşu")]
    public float speed = 5f;
    [SerializeField] float groundAccel = 60f;
    [SerializeField] float groundDecel = 50f;
    [SerializeField] float airAccel = 40f;
    [SerializeField] float airDecel = 25f;
    [SerializeField] float turnMultiplier = 1.5f;
    [SerializeField] float inputDeadzone = 0.15f;

    [Header("Eğim")]
    [SerializeField] float maxSlopeAngle = 55f;        // bundan dik yüzeyler eğim sayılmaz
    [SerializeField] float slopeCheckDistance = 0.5f;  // zemin normalini ölçen ışının uzunluğu

    [Header("Zıplama")]
    public float jumpVelocity = 14f;          // eski jumpPower (impulse) yerine doğrudan hız
    [SerializeField] float riseGravity = 3f;
    [SerializeField] float fallGravity = 5.5f;
    [SerializeField] float jumpCutGravity = 9f;   // tuş erken bırakılınca
    [SerializeField] float maxFallSpeed = 22f;
    [SerializeField] float coyoteTime = 0.1f;
    [SerializeField] float jumpBufferTime = 0.1f;
    [SerializeField] float jumpDelay = 0.3f;      // tuşa basıldıktan sonra gerçek zıplamaya kadar bekleme

    [Header("Apex")]
    [SerializeField] float apexThreshold = 1.5f;
    [SerializeField] float apexGravityMult = 0.55f;
    [SerializeField] float apexSpeedBonus = 1.1f;

    [Header("Tırmanma")]
    [SerializeField] float climbSpeed = 4f;
    [SerializeField] float climbAccel = 40f;
    [SerializeField] float climbEnterThreshold = 0.5f;  // tırmanmaya başlamak için yukarı basma eşiği
    [SerializeField] float climbRegrabDelay = 0.25f;    // zıplayıp bırakınca hemen tekrar yakalamayı engeller
    [SerializeField] float topExitBoost = 6f;           // tepeden çıkarken küçük sıçrama

    [Tooltip("Yukarı/aşağı için ayrı bir action kullanıyorsan adını yaz (Axis veya Button tipinde). Boşsa Movement.y kullanılır.")]
    [SerializeField] string climbActionName = "";
    [SerializeField] bool debugClimb = false;   // açıkken tırmanma teşhis logları Console'a yazılır

    [Header("Ağ")]
    [SerializeField] float netStruggleReduction = 0.25f;  // ağdayken her zıplama tuşu basışı ağ süresini bu kadar kısaltır

    [Header("Roll")]
    [SerializeField] private float distance = 20f;   // roll başlangıç hızı
    [SerializeField] float rollDuration = 0.6f;
    [SerializeField] AnimationCurve rollSpeedCurve = new AnimationCurve(new Keyframe(0f, 1f), new Keyframe(1f, 0.3f));
    [Tooltip("Açıksa roll atarken hiçbir kaynaktan (düşman, boss, mermi) hasar alınmaz.")]
    [SerializeField] bool invulnerableWhileRolling = true;

    [Header("Diğer")]
    [SerializeField] Compas compass;
    public CapsuleCollider2D normalcollider;

    [Header("EnemyCollider")]
    [SerializeField] BoxCollider2D col;
    [Tooltip("Roll sırasında capsule yüksekliği normalin bu oranına iner (0.5 = yarısı). Üstten alta doğru kısalır, ayaklar sabit kalır.")]
    [SerializeField, Range(0.2f, 1f)] float rollHeightRatio = 0.5f;
    [SerializeField, HideInInspector] float smallsize = 0.5f;   // eski alan, artık kullanılmıyor
    [SerializeField] Compass com;

    [SerializeField] GameObject inventory;
    [SerializeField] private LayerMask ground;
    [SerializeField] public Inventory inv;

    [HideInInspector] public bool collecting;
    [HideInInspector] public bool isAttacking = false;

    Rigidbody2D rb;
    PlayerCombat combat;
    PlayerControls controls;

    bool isGrounded;
    bool isRolling;
    bool facingRight = true;
    bool jumpHeld;
    float coyoteCounter;
    float bufferCounter;
    bool jumpPending;
    float jumpDelayTimer;
    bool isClimbing;
    Climable currentClimable;
    int climbableContacts;
    float climbLockTimer;
    float netTimer;
    float stunTimer;
    float launchTimer;
    bool externalControl;
    float verticalInput;
    Vector2 groundNormal = Vector2.up;
    bool onSlope;
    readonly List<Collider2D> ignoredColliders = new List<Collider2D>();
    Rope currentRope;
    float groundIgnoreTimer;   // zıpladıktan hemen sonra zemin/eğim mantığını kısa süre devre dışı bırakır
    InputAction climbAction;
    Vector2 moveInput;
    Vector2 colliderSize;
    Vector2 colliderCenter;

    public static PlayerController Instance { get; private set; }

    public int Gold => gold;

    public void AddGold(int amount)
    {
        if (amount <= 0) return;
        gold += amount;
    }

    // Skill sistemi için
    public bool FacingRight => facingRight;
    public Vector2 FacingDirection => facingRight ? Vector2.right : Vector2.left;
    public bool CanAct => !isRolling && !isClimbing && !InputBlocked && Time.timeScale > 0f;

    // Düşmanlar için
    public bool IsNetted => netTimer > 0f;

    public void ApplyNet(float duration)
    {
        if (!IsNetted) anim.SetTrigger("Web");
        netTimer = Mathf.Max(netTimer, duration);
        jumpPending = false;
        bufferCounter = 0f;

        if (isClimbing) StopClimb();
    }

    public void ClearNet()
    {
        netTimer = 0f;
        anim.ResetTrigger("Web");
    }

    public void TeleportTo(Vector3 position)
    {
        transform.position = position;
        rb.position = position;
        rb.linearVelocity = Vector2.zero;
        CancelActions();
    }

    bool InputBlocked => stunTimer > 0f || launchTimer > 0f || externalControl || currentRope != null;
    public bool IsStunned => stunTimer > 0f;
    public bool IsExternallyControlled => externalControl;

    public void ApplyStun(float duration)
    {
        stunTimer = Mathf.Max(stunTimer, duration);
        CancelActions();
    }

    public void SetExternalControl(bool on)
    {
        externalControl = on;
        if (on)
        {
            CancelActions();
            rb.linearVelocity = Vector2.zero;
            rb.gravityScale = 0f;
        }
    }

    public void Launch(Vector2 velocity, float lockDuration)
    {
        CancelActions();
        launchTimer = lockDuration;
        groundIgnoreTimer = Mathf.Min(lockDuration, 0.2f);
        rb.linearVelocity = velocity;
    }

    public bool IsOnRope => currentRope != null;
    public bool IsGrounded => isGrounded;
    public Vector2 InputAxis => new Vector2(moveInput.x, verticalInput);

    [Header("Halat Animasyonu")]
    [Tooltip("Ipe tutununca tetiklenen Animator Trigger'ı.")]
    [SerializeField] string ropeSwingTrigger = "Swing";
    [Tooltip("Opsiyonel Bool: ipteyken true, ipten inince false (Swing'den çıkış geçişi için kullan). Animator'da yoksa yok sayılır.")]
    [SerializeField] string ropeBoolParam = "OnRope";

    readonly HashSet<string> animParamNames = new HashSet<string>();
    Animator cachedParamAnim;

    bool HasAnimParam(string paramName)
    {
        if (anim == null || string.IsNullOrEmpty(paramName) || anim.runtimeAnimatorController == null) return false;

        if (cachedParamAnim != anim)
        {
            cachedParamAnim = anim;
            animParamNames.Clear();
            foreach (AnimatorControllerParameter p in anim.parameters) animParamNames.Add(p.name);
        }
        return animParamNames.Contains(paramName);
    }

    /// <summary>Animator'da Swing trigger'ı varsa halat animasyonunu PlayerController yönetir.</summary>
    public bool HasSwingAnim => HasAnimParam(ropeSwingTrigger);

    public void AttachRope(Rope rope)
    {
        CancelActions();
        currentRope = rope;
        rb.linearVelocity = Vector2.zero;
        rb.gravityScale = 0f;

        if (HasAnimParam(ropeBoolParam)) anim.SetBool(ropeBoolParam, true);
        if (HasAnimParam(ropeSwingTrigger))
        {
            anim.ResetTrigger(ropeSwingTrigger);
            anim.SetTrigger(ropeSwingTrigger);
        }
    }

    public void DetachRope()
    {
        currentRope = null;

        // Tutunurken bekleyen tetik kalmasın, ipten inince Swing'den çıkılsın
        if (HasAnimParam(ropeSwingTrigger)) anim.ResetTrigger(ropeSwingTrigger);
        if (HasAnimParam(ropeBoolParam)) anim.SetBool(ropeBoolParam, false);
    }

    public void SetFacing(bool right)
    {
        if (right != facingRight) Flip();
    }

    void CancelActions()
    {
        jumpPending = false;
        bufferCounter = 0f;
        if (currentRope != null) currentRope.ForceRelease();
        if (isClimbing) StopClimb();
    }

    public bool IsRolling => isRolling;

    public void TakeDamage(float amount)
    {
        if (invulnerableWhileRolling && isRolling) return;   // roll sırasında hasar alınmaz

        playerHp = Mathf.Max(0f, playerHp - amount);
    }

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }
        Instance = this;
        DontDestroyOnLoad(gameObject);

        rb = GetComponent<Rigidbody2D>();
        rb.interpolation = RigidbodyInterpolation2D.Interpolate;
        rb.collisionDetectionMode = CollisionDetectionMode2D.Continuous;
        rb.freezeRotation = true;

        normalcollider = GetComponent<CapsuleCollider2D>();
        combat = GetComponent<PlayerCombat>();
        colliderSize = normalcollider.size;
        colliderCenter = normalcollider.offset;

        controls = new PlayerControls();

        if (!string.IsNullOrEmpty(climbActionName))
        {
            climbAction = controls.asset.FindAction("Player/" + climbActionName, false);
            if (climbAction == null)
                Debug.LogWarning("Climb action bulunamadı: Player/" + climbActionName);
        }
        inv = GetComponent<Inventory>();
    }

    private void Start()
    {
        inventory.SetActive(false);
        UnityEngine.Cursor.visible = false;
        UnityEngine.Cursor.lockState = CursorLockMode.Locked;
    }

    private void OnEnable()
    {
        if (controls == null) return;

        controls.Enable();
        controls.Player.Jump.performed += Jump;
        controls.Player.Roll.performed += StartRoll;
        controls.Player.Collect.performed += Collect;
        controls.Player.Collect.canceled += Collect;
        controls.Player.Inventory.performed += ToggleInventory;
        controls.Player.Attack.performed += Attack;
        controls.Player.Compass.performed += OnCompass;
    }

    private void OnDisable()
    {
        if (controls == null) return;

        controls.Disable();
        controls.Player.Jump.performed -= Jump;
        controls.Player.Roll.performed -= StartRoll;
        controls.Player.Collect.performed -= Collect;
        controls.Player.Collect.canceled -= Collect;
        controls.Player.Inventory.performed -= ToggleInventory;
        controls.Player.Attack.performed -= Attack;
        controls.Player.Compass.performed -= OnCompass;
    }

    private void Update()
    {
        moveInput = controls.Player.Movement.ReadValue<Vector2>();
        verticalInput = climbAction != null ? climbAction.ReadValue<float>() : moveInput.y;
        jumpHeld = controls.Player.Jump.IsPressed();
    }

    private void FixedUpdate()
    {
        // Animator collider değerlerini eziyorsa (Roll klibinde Size/Offset keyframe'i varsa) fizikten önce tekrar uygula
        if (isRolling) SetRollCollider(true);

        GroundChecker();

        bufferCounter -= Time.fixedDeltaTime;
        if (groundIgnoreTimer > 0f) groundIgnoreTimer -= Time.fixedDeltaTime;
        if (isGrounded && groundIgnoreTimer <= 0f) coyoteCounter = coyoteTime;
        else coyoteCounter -= Time.fixedDeltaTime;

        if (climbLockTimer > 0f) climbLockTimer -= Time.fixedDeltaTime;
        if (netTimer > 0f) netTimer -= Time.fixedDeltaTime;
        if (stunTimer > 0f) stunTimer -= Time.fixedDeltaTime;
        if (launchTimer > 0f) launchTimer -= Time.fixedDeltaTime;

        if (externalControl)
        {
            rb.gravityScale = 0f;
            return;
        }

        if (currentRope != null)
        {
            rb.gravityScale = 0f;
            UpdateAnimator();
            return;
        }

        if (isClimbing)
        {
            HandleClimb();
            return;
        }

        RestoreIgnoredCollisions();

        ApplyGravity();

        if (isRolling)
            return;

        if (launchTimer > 0f)
        {
            UpdateAnimator();
            return;
        }

        TryClimbStart();
        if (isClimbing)
            return;

        TryJump();
        Move();
        UpdateAnimator();
    }

    void Move()
    {
        bool netted = netTimer > 0f || stunTimer > 0f;
        float input = (netted || Mathf.Abs(moveInput.x) < inputDeadzone) ? 0f : Mathf.Sign(moveInput.x);

        Vector2 v = rb.linearVelocity;

        bool slopeMove = onSlope && isGrounded && groundIgnoreTimer <= 0f;
        Vector2 tangent = slopeMove ? new Vector2(groundNormal.y, -groundNormal.x) : Vector2.right;
        float currentSpeed = slopeMove ? Vector2.Dot(v, tangent) : v.x;

        float maxSpeed = speed;
        if (!isGrounded && Mathf.Abs(v.y) < apexThreshold)
            maxSpeed *= apexSpeedBonus;

        float target = input * maxSpeed;
        bool hasInput = input != 0f;

        float rate;
        if (isGrounded) rate = hasInput ? groundAccel : groundDecel;
        else rate = hasInput ? airAccel : airDecel;

        if (hasInput && Mathf.Abs(currentSpeed) > 0.1f && Mathf.Sign(currentSpeed) != input)
            rate *= turnMultiplier;

        float newSpeed = Mathf.MoveTowards(currentSpeed, target, rate * Time.fixedDeltaTime);

        if (slopeMove)
        {
            rb.linearVelocity = tangent * newSpeed;

            if (!hasInput && Mathf.Abs(newSpeed) < 0.05f)
                rb.gravityScale = 0f;
        }
        else
        {
            v.x = newSpeed;
            rb.linearVelocity = v;
        }

        if (input > 0 && !facingRight) Flip();
        else if (input < 0 && facingRight) Flip();
    }

    void Jump(InputAction.CallbackContext ctx)
    {
        if (Time.timeScale == 0f) return;
        if (currentRope != null)
        {
            currentRope.JumpOff();
            return;
        }

        if (InputBlocked) return;

        if (netTimer > 0f)
        {
            netTimer -= netStruggleReduction;
            return;
        }

        bufferCounter = jumpBufferTime;
    }

    void TryJump()
    {
        if (jumpPending)
        {
            jumpDelayTimer -= Time.fixedDeltaTime;
            if (jumpDelayTimer <= 0f)
            {
                jumpPending = false;
                bufferCounter = 0f;

                Vector2 v = rb.linearVelocity;
                v.y = jumpVelocity;
                groundIgnoreTimer = 0.15f;
                rb.linearVelocity = v;
            }
            return;
        }

        if (bufferCounter > 0f && coyoteCounter > 0f)
        {
            jumpPending = true;
            jumpDelayTimer = jumpDelay;
            bufferCounter = 0f;
            coyoteCounter = 0f;
            anim.SetTrigger("Jumping");
        }
    }

    void ApplyGravity()
    {
        Vector2 v = rb.linearVelocity;
        float g;

        if (v.y < 0f) g = fallGravity;
        else if (v.y > 0f && !jumpHeld && !isRolling && !isGrounded) g = jumpCutGravity;
        else g = riseGravity;

        if (!isGrounded && Mathf.Abs(v.y) < apexThreshold)
            g *= apexGravityMult;

        rb.gravityScale = g;

        if (v.y < -maxFallSpeed)
        {
            v.y = -maxFallSpeed;
            rb.linearVelocity = v;
        }
    }

    void UpdateAnimator()
    {
        anim.SetFloat("Velocity", Mathf.Abs(rb.linearVelocity.x));
    }

    public void Attack(InputAction.CallbackContext context)
    {
        if (context.performed)
        {
            if (isGrounded && !isRolling && !isClimbing && !InputBlocked && inv?.equippedWeapon?.Weapon != null)
            {
                isAttacking = true;
                combat.PerformAttack();
            }
        }
    }

    public void Collect(InputAction.CallbackContext context)
    {
        if (context.performed) collecting = true;
        else if (context.canceled) collecting = false;
    }

    private void StartRoll(InputAction.CallbackContext ctx)
    {
        if (!isRolling && !isClimbing && netTimer <= 0f && !InputBlocked)
            StartCoroutine(PerformRoll());
    }

    IEnumerator PerformRoll()
    {
        isRolling = true;
        jumpPending = false;
        anim.SetBool("Rolling", true);

        if (col != null) col.enabled = false;

        SetRollCollider(true);

        float dir = facingRight ? 1f : -1f;
        float t = 0f;

        while (t < rollDuration && !InputBlocked && !IsNetted)
        {
            float s = distance * rollSpeedCurve.Evaluate(t / rollDuration);
            if (onSlope)
            {
                Vector2 slopeTangent = new Vector2(groundNormal.y, -groundNormal.x);
                rb.linearVelocity = slopeTangent * (dir * s);
            }
            else
            {
                rb.linearVelocity = new Vector2(dir * s, rb.linearVelocity.y);
            }
            t += Time.fixedDeltaTime;
            yield return new WaitForFixedUpdate();
        }

        SetRollCollider(false);

        if (col != null) col.enabled = true;

        anim.SetBool("Rolling", false);
        isRolling = false;
    }

    // Roll sırasında capsule'ü küçültür (ayaklar sabit kalır), bitince eski haline döndürür.
    // Dikey capsule'de yükseklik genişlikten küçük olamaz; küçültme bu sınırda durur.
    void SetRollCollider(bool rolling)
    {
        if (normalcollider == null) return;

        if (!rolling)
        {
            normalcollider.size = colliderSize;
            normalcollider.offset = colliderCenter;
            return;
        }

        // Yükseklik rollHeightRatio oranına iner (0.5 = yarısı). Ayaklar sabit kalır, collider üstten alta doğru kısalır.
        // Capsule geçerli kalsın diye gerekirse genişlik de daralır.
        float height = Mathf.Max(colliderSize.y * rollHeightRatio, 0.2f);
        float width = Mathf.Min(colliderSize.x, height);
        float shrink = colliderSize.y - height;

        normalcollider.size = new Vector2(width, height);
        normalcollider.offset = new Vector2(colliderCenter.x, colliderCenter.y - shrink * 0.5f);

        if (!rollColliderLogged)
        {
            rollColliderLogged = true;
            Debug.Log($"[Roll] Capsule: normal size {colliderSize}, offset {colliderCenter} -> roll size {normalcollider.size}, offset {normalcollider.offset} (oran = {rollHeightRatio}, direction = {normalcollider.direction})", this);
        }
    }

    bool rollColliderLogged;   // teşhis logu sadece ilk roll'da yazılır

    void OnTriggerEnter2D(Collider2D other)
    {
        if (debugClimb)
            Debug.Log("[Climb] Trigger girdi: " + other.name + " | Climable var: " + other.TryGetComponent<Climable>(out _));

        if (other.TryGetComponent(out Climable c))
        {
            currentClimable = c;
            climbableContacts++;
        }
    }

    void OnTriggerExit2D(Collider2D other)
    {
        if (!other.TryGetComponent(out Climable c)) return;

        climbableContacts = Mathf.Max(0, climbableContacts - 1);
        if (climbableContacts > 0) return;

        currentClimable = null;

        if (isClimbing)
        {
            bool exitedTop = verticalInput > inputDeadzone;
            StopClimb();
            if (exitedTop)
            {
                if (c.topExitPoint != null)
                {
                    transform.position = c.topExitPoint.position;
                    rb.position = c.topExitPoint.position;
                    rb.linearVelocity = Vector2.zero;
                }
                else
                {
                    rb.linearVelocity = new Vector2(0f, topExitBoost);
                }
            }
        }
    }

    void TryClimbStart()
    {
        if (debugClimb && verticalInput > 0.1f)
            Debug.Log($"[Climb] Yukarı basıldı | climbable: {currentClimable != null}, kilit: {climbLockTimer > 0f}, ağ: {netTimer > 0f}, input: {verticalInput}");

        if (currentClimable == null || climbLockTimer > 0f || netTimer > 0f || InputBlocked) return;

        if (verticalInput > climbEnterThreshold)
            StartClimb();
    }

    void StartClimb()
    {
        isClimbing = true;
        jumpPending = false;
        bufferCounter = 0f;
        coyoteCounter = 0f;

        rb.gravityScale = 0f;
        rb.linearVelocity = Vector2.zero;

        if (currentClimable.ignoreWhileClimbing != null)
        {
            foreach (Collider2D c in currentClimable.ignoreWhileClimbing)
            {
                if (c == null) continue;

                Physics2D.IgnoreCollision(normalcollider, c, true);
                if (col != null) Physics2D.IgnoreCollision(col, c, true);
                if (!ignoredColliders.Contains(c)) ignoredColliders.Add(c);
            }
        }

        FaceDirection(currentClimable.FacesRight);

        if (currentClimable.snapToCenter)
            rb.position = new Vector2(currentClimable.CenterX, rb.position.y);

        anim.SetFloat("Velocity", 0f);
        anim.SetBool("Climbing", true);
    }

    void HandleClimb()
    {
        rb.gravityScale = 0f;

        if (bufferCounter > 0f)
        {
            bufferCounter = 0f;
            float away = facingRight ? -1f : 1f;
            StopClimb();
            rb.linearVelocity = new Vector2(away * speed, jumpVelocity);
            climbLockTimer = climbRegrabDelay;
            return;
        }

        if (isGrounded && verticalInput < -inputDeadzone)
        {
            StopClimb();
            climbLockTimer = climbRegrabDelay;
            return;
        }

        float targetY = Mathf.Abs(verticalInput) < inputDeadzone ? 0f : verticalInput * climbSpeed;
        float newY = Mathf.MoveTowards(rb.linearVelocity.y, targetY, climbAccel * Time.fixedDeltaTime);
        rb.linearVelocity = new Vector2(0f, newY);

        anim.SetFloat("ClimbSpeed", Mathf.Abs(newY));
    }

    void StopClimb()
    {
        isClimbing = false;
        anim.SetBool("Climbing", false);
        anim.SetFloat("ClimbSpeed", 0f);
    }

    void RestoreIgnoredCollisions()
    {
        for (int i = ignoredColliders.Count - 1; i >= 0; i--)
        {
            Collider2D c = ignoredColliders[i];
            if (c == null)
            {
                ignoredColliders.RemoveAt(i);
                continue;
            }

            if (normalcollider.Distance(c).isOverlapped) continue;

            Physics2D.IgnoreCollision(normalcollider, c, false);
            if (col != null) Physics2D.IgnoreCollision(col, c, false);
            ignoredColliders.RemoveAt(i);
        }
    }

    void FaceDirection(bool right)
    {
        if (right != facingRight) Flip();
    }

    void Flip()
    {
        facingRight = !facingRight;
        Vector3 s = transform.localScale;
        s.x *= -1;
        transform.localScale = s;
    }

    void GroundChecker()
    {
        Bounds b = normalcollider.bounds;
        Vector2 size = new Vector2(b.size.x * 0.9f, b.size.y);
        RaycastHit2D hit = Physics2D.BoxCast(b.center, size, 0f, Vector2.down, 0.1f, ground);
        isGrounded = hit.collider != null;

        groundNormal = Vector2.up;
        onSlope = false;

        if (isGrounded)
        {
            Vector2 origin = new Vector2(b.center.x, b.min.y + 0.1f);
            RaycastHit2D ray = Physics2D.Raycast(origin, Vector2.down, slopeCheckDistance, ground);

            if (ray.collider != null)
            {
                groundNormal = ray.normal;
                float angle = Vector2.Angle(groundNormal, Vector2.up);
                onSlope = angle > 1f && angle <= maxSlopeAngle;
            }
        }
    }

    public void ToggleInventory(InputAction.CallbackContext contextt)
    {
        if (contextt.performed)
        {
            bool isOpen = inventory.activeSelf;
            inventory.SetActive(!isOpen);

            if (inventory.activeSelf)
            {
                Time.timeScale = 0f;
                UnityEngine.Cursor.lockState = CursorLockMode.None;
                UnityEngine.Cursor.visible = true;
            }
            else
            {
                Time.timeScale = 1f;
                UnityEngine.Cursor.lockState = CursorLockMode.Locked;
                UnityEngine.Cursor.visible = false;

                if (inv != null)
                {
                    inv.ClearSelection();
                    inv.activeSlot = null;
                }
            }
        }
    }

    void OnCompass(InputAction.CallbackContext ctx) => Compass();

    void Compass()
    {
        if (IslandManager.Instance != null)
        {
            IslandManager.Instance.TravelToNext();
        }
        else if (EnemyController.allEnemies == null)
        {
            compass.SpawnIsland();
        }
    }
}