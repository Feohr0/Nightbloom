using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Events;

/// <summary>
/// Bataklık: oyuncu trigger'a girince içine çekilir ve batmaya başlar.
/// Space'e art arda basarak (spam) kurtulunur; her basış oyuncuyu yukarı çıkarır.
///  - Batma değeri (sink) 0..1: oyuncu girdiğinde startSink'ten başlar, zamanla artar (batar), Space ile azalır.
///  - sink 0'a inerse: kurtulur, kenara doğru fırlatılır (reenterDelay boyunca tekrar yakalanmaz).
///  - sink 1'e çıkarsa: boğulur, ölür ve son kayıttan yeniden doğar (IslandManager.RespawnFromSave).
/// Batarken oyuncunun hareket/saldırı girdisi kilitlidir, sadece Space dinlenir.
///
/// Kurulum: Bu objede Collider2D olmalı ve Is Trigger açık olmalı (Reset sırasında otomatik açılır).
/// Oyuncuda Rigidbody2D olmalı. Bataklığın sprite'ı oyuncudan ÖNDE çizilsin (Sorting Order), böylece oyuncu içine batıyormuş gibi görünür.
/// </summary>
[RequireComponent(typeof(Collider2D))]
public class Swamp : MonoBehaviour
{
    [Header("Batış")]
    [Tooltip("Oyuncu girdiğinde batma değeri. 0 = kurtulur, 1 = boğulur.")]
    [SerializeField, Range(0.05f, 0.95f)] float startSink = 0.35f;
    [Tooltip("Saniyede batma miktarı (0-1 ölçeğinde). Büyük = daha hızlı batar.")]
    [SerializeField] float sinkSpeed = 0.2f;
    [Tooltip("Batma değeri 1 olduğunda oyuncunun, giriş noktasından kaç birim aşağıda olduğu.")]
    [SerializeField] float maxSinkDepth = 1.2f;
    [Tooltip("Oyuncuyu bataklığın ortasına doğru çeken yatay hız (birim/sn). 0 = yatayda çekmez.")]
    [SerializeField] float pullToCenterSpeed = 0.6f;

    [Header("Kurtulma (Space spam)")]
    [Tooltip("Her Space basışında batma değerinden düşen miktar. Küçük = daha çok basmak gerekir.")]
    [SerializeField] float escapePerPress = 0.07f;
    [Tooltip("Eski Input Manager için tuş. Yeni Input System kullanıyorsan Space sabittir.")]
    [SerializeField] KeyCode escapeKey = KeyCode.Space;

    [Header("Çıkış")]
    [Tooltip("Kurtulunca/boğulunca oyuncuya verilen hız. x, bataklığın ortasından uzağa doğru uygulanır.")]
    [SerializeField] Vector2 exitSpeed = new Vector2(6f, 8f);
    [SerializeField] float exitControlLock = 0.4f;         // fırlatıldıktan sonra kontrolün kapalı kalacağı süre
    [SerializeField] float reenterDelay = 1f;              // çıktıktan sonra tekrar yakalanmama süresi

    [Header("Animator (opsiyonel, oyuncunun Animator'ı)")]
    [Tooltip("Batarken true, çıkınca false olan Bool. Animator'da yoksa yok sayılır.")]
    [SerializeField] string swampBoolParam = "InSwamp";
    [Tooltip("Her Space basışında atılan Trigger. Animator'da yoksa yok sayılır.")]
    [SerializeField] string struggleTrigger = "Struggle";

    [Header("Olaylar (ses, efekt, 'SPACE!' yazısı vb.)")]
    public UnityEvent onCaptured;
    public UnityEvent onEscaped;
    public UnityEvent onDrowned;

    Collider2D area;
    PlayerController player;
    Transform playerT;
    Rigidbody2D playerRb;
    Animator anim;
    readonly HashSet<string> animParams = new HashSet<string>();

    bool stuck;
    float sink;
    float entryY;
    int pendingPresses;
    float immuneUntil;

    /// <summary>Oyuncu bataklıktayken 0 (kurtulmak üzere) ile 1 (boğulmak üzere) arası değer. UI için.</summary>
    public float Sink01 => stuck ? sink : 0f;
    public bool IsStuck => stuck;

    void Reset()
    {
        Collider2D col = GetComponent<Collider2D>();
        col.isTrigger = true;
    }

    void Awake()
    {
        area = GetComponent<Collider2D>();
    }

    // ---------------- Yakalama ----------------

    void OnTriggerEnter2D(Collider2D other)
    {
        TryCapture(other);
    }

    // Çıkış koruması bittiğinde hâlâ içindeyse tekrar yakalanır
    void OnTriggerStay2D(Collider2D other)
    {
        TryCapture(other);
    }

    void TryCapture(Collider2D other)
    {
        if (stuck || Time.time < immuneUntil) return;

        PlayerController p = other.GetComponentInParent<PlayerController>();
        if (p == null) return;

        Capture(p);
    }

    void Capture(PlayerController p)
    {
        player = p;
        playerT = p.transform;
        playerRb = p.GetComponent<Rigidbody2D>();

        stuck = true;
        sink = startSink;
        entryY = playerT.position.y;
        pendingPresses = 0;

        SetPlayerLocked(true);

        if (playerRb != null)
        {
            playerRb.linearVelocity = Vector2.zero;
            playerRb.simulated = false;   // batarken zemin/duvar çarpışması karışmasın
        }

        CacheAnimator();
        SetAnimBool(true);

        onCaptured?.Invoke();
    }

    // ---------------- Döngü ----------------

    void Update()
    {
        // Tuş her karede okunur, fizik adımında uygulanır (basış kaçmasın)
        if (stuck && EscapePressed()) pendingPresses++;
    }

    bool EscapePressed()
    {
#if ENABLE_INPUT_SYSTEM
        var kb = UnityEngine.InputSystem.Keyboard.current;
        if (kb != null && kb.spaceKey.wasPressedThisFrame) return true;
#endif
#if ENABLE_LEGACY_INPUT_MANAGER
        if (Input.GetKeyDown(escapeKey)) return true;
#endif
        return false;
    }

    void FixedUpdate()
    {
        if (!stuck) return;

        // Oyuncu yok olduysa (ölüm, sahne değişimi vb.) bırak
        if (player == null)
        {
            stuck = false;
            return;
        }

        float dt = Time.fixedDeltaTime;

        sink += sinkSpeed * dt;

        if (pendingPresses > 0)
        {
            sink -= pendingPresses * escapePerPress;
            pendingPresses = 0;
            SetAnimTrigger();
        }

        if (sink <= 0f)
        {
            Escape();
            return;
        }

        if (sink >= 1f)
        {
            Drown();
            return;
        }

        // Oyuncuyu bataklığın merkezine doğru çek ve batma değerine göre aşağı/yukarı taşı
        Vector3 pos = playerT.position;
        pos.x = Mathf.MoveTowards(pos.x, area.bounds.center.x, pullToCenterSpeed * dt);
        pos.y = entryY - (sink - startSink) * maxSinkDepth;
        playerT.position = pos;
    }

    // ---------------- Çıkış ----------------

    void Escape()
    {
        ReleasePlayer(true);
        onEscaped?.Invoke();
    }

    void Drown()
    {
        onDrowned?.Invoke();

        IslandManager islands = IslandManager.Instance;
        if (islands == null)
        {
            Debug.LogWarning("Swamp: Sahnede IslandManager yok, kayıttan doğulamıyor.", this);
            ReleasePlayer(true);
            return;
        }

        // Oyuncu batmış ve kilitli kalır; sahne yeniden yüklenince kayıttan doğar
        stuck = false;
        immuneUntil = float.MaxValue;
        player.TakeDamage(player.playerHp);
        islands.RespawnFromSave();
    }

    void ReleasePlayer(bool launch)
    {
        stuck = false;
        immuneUntil = Time.time + reenterDelay;

        if (playerRb != null) playerRb.simulated = true;
        SetPlayerLocked(false);
        SetAnimBool(false);

        if (launch && player != null)
        {
            // Bataklığın ortasından uzağa, en yakın kenara doğru fırlat
            float dir = playerT.position.x >= area.bounds.center.x ? 1f : -1f;
            player.Launch(new Vector2(dir * exitSpeed.x, exitSpeed.y), exitControlLock);
        }
    }

    // Bataklık kapanırsa/yok olursa (örn. ada değişimi) oyuncu kilitli kalmasın
    void OnDisable()
    {
        if (stuck && player != null) ReleasePlayer(false);
        stuck = false;
    }

    void OnDestroy()
    {
        if (stuck && player != null) ReleasePlayer(false);
        stuck = false;
    }

    // ---------------- Oyuncu kilidi ----------------

    // PlayerController IStunnable'ı uyguluyorsa onu kullanır, yoksa bileşeni geçici kapatır
    void SetPlayerLocked(bool locked)
    {
        if (player == null) return;

        if (player is IStunnable s) s.SetControlLocked(locked);
        else player.enabled = !locked;
    }

    // ---------------- Animator ----------------

    void CacheAnimator()
    {
        animParams.Clear();
        anim = player != null ? player.anim : null;
        if (anim == null || anim.runtimeAnimatorController == null) return;

        foreach (var p in anim.parameters) animParams.Add(p.name);
    }

    void SetAnimBool(bool value)
    {
        if (anim != null && !string.IsNullOrEmpty(swampBoolParam) && animParams.Contains(swampBoolParam))
            anim.SetBool(swampBoolParam, value);
    }

    void SetAnimTrigger()
    {
        if (anim != null && !string.IsNullOrEmpty(struggleTrigger) && animParams.Contains(struggleTrigger))
            anim.SetTrigger(struggleTrigger);
    }

    // ---------------- Gizmos ----------------

    void OnDrawGizmos()
    {
        Collider2D col = GetComponent<Collider2D>();
        if (col == null) return;

        Gizmos.color = new Color(0.4f, 0.5f, 0.1f);
        Gizmos.DrawWireCube(col.bounds.center, col.bounds.size);
    }
}