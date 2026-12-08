using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

[RequireComponent(typeof(Rigidbody2D))]
[RequireComponent(typeof(CapsuleCollider2D))]
public class PlayerController : MonoBehaviour
{
    public Animator anim;
    public float playerHp = 100;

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

    [Header("Diğer")]
    [SerializeField] Compas compass;
    public CapsuleCollider2D normalcollider;

    [Header("EnemyCollider")]
    [SerializeField] BoxCollider2D col;
    [SerializeField] float smallsize = 0.5f;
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
    float groundIgnoreTimer;   // zıpladıktan hemen sonra zemin/eğim mantığını kısa süre devre dışı bırakır
    InputAction climbAction;
    Vector2 moveInput;
    Vector2 colliderSize;
    Vector2 colliderCenter;

    public static PlayerController Instance { get; private set; }

    // Skill sistemi için
    public bool FacingRight => facingRight;
    public Vector2 FacingDirection => facingRight ? Vector2.right : Vector2.left;
    public bool CanAct => !isRolling && !isClimbing && !InputBlocked && Time.timeScale > 0f;

    // Düşmanlar için
    public bool IsNetted => netTimer > 0f;

    /// <summary>Oyuncuyu duration saniye boyunca sabitler (ağ). Zıplama tuşuna basarak kısaltılabilir.</summary>
    public void ApplyNet(float duration)
    {
        netTimer = Mathf.Max(netTimer, duration);
        jumpPending = false;
        bufferCounter = 0f;

        if (isClimbing) StopClimb();
    }

    /// <summary>Oyuncuyu anında verilen noktaya ışınlar (hız ve aktif eylemler sıfırlanır).</summary>
    public void TeleportTo(Vector3 position)
    {
        transform.position = position;
        rb.position = position;
        rb.linearVelocity = Vector2.zero;
        CancelActions();
    }

    // ---- Boss / düşman kontrolü ----
    bool InputBlocked => stunTimer > 0f || launchTimer > 0f || externalControl;
    public bool IsStunned => stunTimer > 0f;
    public bool IsExternallyControlled => externalControl;

    /// <summary>Oyuncuyu duration saniye boyunca hareketsiz bırakır (hareket, zıplama, roll, saldırı, skill kapalı).</summary>
    public void ApplyStun(float duration)
    {
        stunTimer = Mathf.Max(stunTimer, duration);
        CancelActions();
    }

    /// <summary>true iken oyuncunun hareketi tamamen dışarıdan (boss) yönetilir. Bitince false yap.</summary>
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

    /// <summary>Oyuncuyu verilen hızla fırlatır, lockDuration boyunca kontrol edemez.</summary>
    public void Launch(Vector2 velocity, float lockDuration)
    {
        CancelActions();
        launchTimer = lockDuration;
        groundIgnoreTimer = Mathf.Min(lockDuration, 0.2f);
        rb.linearVelocity = velocity;
    }

    void CancelActions()
    {
        jumpPending = false;
        bufferCounter = 0f;
        if (isClimbing) StopClimb();
    }

    public void TakeDamage(float amount)
    {
        playerHp = Mathf.Max(0f, playerHp - amount);
        // Ölüm mantığı (playerHp <= 0) henüz yok, buraya eklenebilir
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
        // Awake'te Destroy edilen kopya için controls null olur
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
        controls.Player.Compass.performed -= OnCompass; // lambda ile abone olunca çıkılamaz, bu yüzden metod
    }

    private void Update()
    {
        moveInput = controls.Player.Movement.ReadValue<Vector2>();
        verticalInput = climbAction != null ? climbAction.ReadValue<float>() : moveInput.y;
        jumpHeld = controls.Player.Jump.IsPressed();
    }

    private void FixedUpdate()
    {
        GroundChecker();

        bufferCounter -= Time.fixedDeltaTime;
        if (groundIgnoreTimer > 0f) groundIgnoreTimer -= Time.fixedDeltaTime;
        if (isGrounded && groundIgnoreTimer <= 0f) coyoteCounter = coyoteTime;
        else coyoteCounter -= Time.fixedDeltaTime;

        if (climbLockTimer > 0f) climbLockTimer -= Time.fixedDeltaTime;
        if (netTimer > 0f) netTimer -= Time.fixedDeltaTime;
        if (stunTimer > 0f) stunTimer -= Time.fixedDeltaTime;
        if (launchTimer > 0f) launchTimer -= Time.fixedDeltaTime;

        // Boss kavraması/çekmesi sırasında hız dışarıdan verilir, hareket kodu çalışmaz
        if (externalControl)
        {
            rb.gravityScale = 0f;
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

        // Fırlatılırken (Launch) süre boyunca yerçekimi dışında kontrol yok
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
        // Ağdayken yatay input yok sayılır, karakter yavaşlayıp durur
        bool netted = netTimer > 0f || stunTimer > 0f;
        float input = (netted || Mathf.Abs(moveInput.x) < inputDeadzone) ? 0f : Mathf.Sign(moveInput.x);
        // Analog stick istersen: input = moveInput.x (deadzone sonrası)

        Vector2 v = rb.linearVelocity;

        // Eğimde hareket zemin yüzeyi boyunca yapılır (yoksa eğimi tırmanamaz ya da kayar)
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

        // Ters yöne basınca daha sert dön
        if (hasInput && Mathf.Abs(currentSpeed) > 0.1f && Mathf.Sign(currentSpeed) != input)
            rate *= turnMultiplier;

        float newSpeed = Mathf.MoveTowards(currentSpeed, target, rate * Time.fixedDeltaTime);

        if (slopeMove)
        {
            rb.linearVelocity = tangent * newSpeed;

            // Durunca eğimde kaymasın: yerçekimini kapat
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
        if (Time.timeScale == 0f) return; // envanter açıkken zıplama kuyruğa girmesin
        if (InputBlocked) return; // stun, fırlatılma ve dış kontrol sırasında zıplanamaz

        // Ağdayken zıplama tuşu zıplatmaz, ağdan kurtulmayı hızlandırır
        if (netTimer > 0f)
        {
            netTimer -= netStruggleReduction;
            return;
        }

        bufferCounter = jumpBufferTime;
    }

    void TryJump()
    {
        // Bekleme süresi dolunca gerçek zıplamayı uygula
        if (jumpPending)
        {
            jumpDelayTimer -= Time.fixedDeltaTime;
            if (jumpDelayTimer <= 0f)
            {
                jumpPending = false;
                bufferCounter = 0f;

                Vector2 v = rb.linearVelocity;
                v.y = jumpVelocity;
                groundIgnoreTimer = 0.15f; // zıplama anında eğim mantığı hızı ezmesin
                rb.linearVelocity = v;
            }
            return;
        }

        // Zıplama başlatılır: animasyon hemen oynar, fiziksel zıplama jumpDelay sonra olur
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
        else if (v.y > 0f && !jumpHeld && !isRolling && !isGrounded) g = jumpCutGravity; // yerdeyken (eğim çıkarken) uygulanmaz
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
        // Animator'a "Grounded" (bool) ve "VelocityY" (float) parametrelerini eklersen
        // havada yükselme/düşme animasyonlarını bunlarla ayırabilirsin:
        // anim.SetBool("Grounded", isGrounded);
        // anim.SetFloat("VelocityY", rb.linearVelocity.y);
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
        jumpPending = false; // bekleyen zıplama varsa iptal et
        anim.SetBool("Rolling", true);

        if (col != null) col.enabled = false;

        Vector2 newsize = normalcollider.size;
        newsize.y -= smallsize;
        normalcollider.size = newsize;

        Vector2 newCenter = normalcollider.offset;
        newCenter.y -= smallsize / 2f;
        normalcollider.offset = newCenter;

        float dir = facingRight ? 1f : -1f;
        float t = 0f;

        // Sabit hız yerine süre boyunca yavaşlayan hız: roll daha doğal hissettirir
        while (t < rollDuration && !InputBlocked)
        {
            float s = distance * rollSpeedCurve.Evaluate(t / rollDuration);
            if (onSlope)
            {
                // Eğimde roll yüzey boyunca ilerler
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

        normalcollider.size = colliderSize;
        normalcollider.offset = colliderCenter;

        if (col != null) col.enabled = true;

        anim.SetBool("Rolling", false);
        isRolling = false; // Move() devralır ve hızı yumuşakça azaltır
    }

    // ---------------- Tırmanma ----------------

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
                    // Tepedeki platformun üstüne yerleştir, orada durabilir
                    transform.position = c.topExitPoint.position;
                    rb.position = c.topExitPoint.position;
                    rb.linearVelocity = Vector2.zero;
                }
                else
                {
                    rb.linearVelocity = new Vector2(0f, topExitBoost);
                }
            } // tepeye küçük bir sıçrayışla çık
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

        // Climable'daki sağ/sol seçeneğine göre dön
        // Direk gibi solid collider'ların içinden geçerek tırmanabilmek için çarpışmayı geçici kapat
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

        // Zıplama tuşuyla duvardan uzağa zıplayarak bırak
        if (bufferCounter > 0f)
        {
            bufferCounter = 0f;
            float away = facingRight ? -1f : 1f;
            StopClimb();
            rb.linearVelocity = new Vector2(away * speed, jumpVelocity);
            climbLockTimer = climbRegrabDelay;
            return;
        }

        // Yerdeyken aşağı basınca bırak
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
        // Yerçekimi bir sonraki FixedUpdate'te ApplyGravity ile geri gelir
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

            // Hâlâ collider'ın içindeysek çarpışmayı açma, yoksa dışarı fırlatır ya da içinden düşer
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
        // col null olsa bile çalışsın ve roll sırasında bile güncel kalsın diye ana collider kullanılıyor.
        Bounds b = normalcollider.bounds;
        Vector2 size = new Vector2(b.size.x * 0.9f, b.size.y); // duvara yaslanınca "zemin" sayılmasın
        RaycastHit2D hit = Physics2D.BoxCast(b.center, size, 0f, Vector2.down, 0.1f, ground);
        isGrounded = hit.collider != null;

        // Zemin normali: ayakların altından aşağı ışın atarak eğimi ölç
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
        // Item kullanılınca bir sonraki temalı adaya ışınlanır
        if (IslandManager.Instance != null)
        {
            IslandManager.Instance.TravelToNext();
        }
        else if (EnemyController.allEnemies == null)
        {
            compass.SpawnIsland();   // eski davranış
        }
    }
}