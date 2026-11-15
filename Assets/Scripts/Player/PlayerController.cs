using JetBrains.Annotations;
using NUnit.Framework;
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

    [Header("Movement Options")]
    public float jumpPower = 50f;
    public float speed = 5f;
    [SerializeField] private float distance = 20f;
    [SerializeField] Compas compass;
    Rigidbody2D rb;
    public CapsuleCollider2D normalcollider;

    [Header("EnemyCollider")]
    [SerializeField] BoxCollider2D col;
    [SerializeField] float smallsize = 0.5f;
    [SerializeField] Compass com;
    bool isGrounded = true;
    bool isRolling = false;
    private bool facingRight = true;
    Vector2 colliderSize;
    Vector2 colliderCenter;
    private PlayerControls controls;
    PlayerCombat combat;
    [SerializeField] GameObject inventory;
    private Vector2 moveInput;
    [SerializeField] private LayerMask ground;
    float movement;
    [HideInInspector] public bool collecting;
    [HideInInspector] public bool isAttacking = false;
    [SerializeField] public Inventory inv;

    public static PlayerController Instance { get; private set; }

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
        normalcollider = GetComponent<CapsuleCollider2D>();
        combat = GetComponent<PlayerCombat>();
        colliderSize = normalcollider.size;
        colliderCenter = normalcollider.offset;

        controls = new PlayerControls();
        inv = GetComponent<Inventory>();
    }

    private void Start()
    {
        inventory.SetActive(false);
        Cursor.visible = false;
        Cursor.lockState = CursorLockMode.Locked;
    }

    private void OnEnable()
    {
        controls.Enable();

        controls.Player.Jump.performed += Jump;
        controls.Player.Roll.performed += StartRoll;
        controls.Player.Collect.performed += Collect;
        controls.Player.Collect.canceled += Collect;
        controls.Player.Inventory.performed += ToggleInventory;
        controls.Player.Attack.performed += Attack;
        controls.Player.Compass.performed += ctx => Compass();
    }

    private void OnDisable()
    {
        controls.Disable();

        controls.Player.Jump.performed -= Jump;
        controls.Player.Roll.performed -= StartRoll;
        controls.Player.Collect.performed -= Collect;
        controls.Player.Collect.canceled -= Collect;
        controls.Player.Inventory.performed -= ToggleInventory;
        controls.Player.Attack.performed -= Attack;
        controls.Player.Compass.canceled -= ctx => Compass();

    }

    private void Update()
    {
        moveInput = controls.Player.Movement.ReadValue<Vector2>();
    }

    private void FixedUpdate()
    {
        if (isRolling)
            return;

        GroundChecker();
        Move();
    }

    void Move()
    {
        movement = moveInput.x;
        rb.linearVelocity = new Vector2(movement * speed, rb.linearVelocity.y);
        anim.SetFloat("Velocity", Mathf.Abs(rb.linearVelocity.x));
        if (movement > 0 && !facingRight)
        {
            Flip();
        }
        else if (movement < 0 && facingRight)
        {
            Flip();
        }
    }

    void Jump(InputAction.CallbackContext ctx)
    {
        if (isGrounded)
        {
            rb.AddForce(Vector2.up * jumpPower, ForceMode2D.Impulse);
            // Zıplama Animasyonu (Yazım yanlışı olan 'Jumpnig' parametresi Animator'dekiyle eşleşmeli)
            anim.SetTrigger("Jumping");
        }
    }

    public void Attack(InputAction.CallbackContext context)
    {
        if (context.performed)
        {
            if (isGrounded && !isRolling && inv?.equippedWeapon?.Weapon != null)
            {
                isAttacking = true;
                combat.PerformAttack();
            }
        }

    }
    public void Collect(InputAction.CallbackContext context)
    {
        if (context.performed)
        {
            collecting = true;
        }
        else if (context.canceled)
        {
            collecting = false;
        }
    }

    private void StartRoll(InputAction.CallbackContext ctx)
    {
        if (!isRolling)
        {
            StartCoroutine(PerformRoll());
        }
    }

    IEnumerator PerformRoll()
    {
        isRolling = true;

        // Animator'daki Rolling bool parametresini true (AÇIK) yapıyoruz
        anim.SetBool("Rolling", true);

        if (col != null) col.enabled = false;

        Vector2 newsize = normalcollider.size;
        newsize.y -= smallsize;
        normalcollider.size = newsize;

        Vector2 newCenter = normalcollider.offset;
        newCenter.y -= (smallsize / 2);
        normalcollider.offset = newCenter;

        rb.linearVelocity = new Vector2(0, rb.linearVelocity.y);
        float facingDirection = Mathf.Sign(transform.localScale.x);

        rb.linearVelocity = new Vector2(facingDirection * distance, rb.linearVelocity.y);

        yield return new WaitForSeconds(0.6f);

        normalcollider.size = colliderSize;
        normalcollider.offset = colliderCenter;

        if (col != null) col.enabled = true;

        // Takla atma süresi bittiğinde Animator'daki Rolling bool parametresini false (KAPALI) yapıyoruz
        anim.SetBool("Rolling", false);
        isRolling = false;
    }

    void Flip()
    {
        facingRight = !facingRight;
        Vector3 currentScale = transform.localScale;
        currentScale.x *= -1;
        transform.localScale = currentScale;
    }

    void GroundChecker()
    {
        if (col != null)
        {
            RaycastHit2D hittt = Physics2D.BoxCast(col.bounds.center, col.bounds.size, 0f, Vector2.down, 0.1f, ground);
            isGrounded = hittt.collider != null;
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
                Cursor.lockState = CursorLockMode.None;
                Cursor.visible = true;
            }
            else
            {
                Time.timeScale = 1f;
                Cursor.lockState = CursorLockMode.Locked;
                Cursor.visible = false;

                if (inv != null)
                {
                    inv.ClearSelection();
                    inv.activeSlot = null;
                }
            }
        }
    }

    void Compass()
    {
        if (EnemyController.allEnemies == null)
        {
            compass.SpawnIsland();
        }
    }
}