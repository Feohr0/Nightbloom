using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Events;

public interface IStunnable
{
    void Stun(float duration);
    void SetControlLocked(bool locked);
}

public class BossController : MonoBehaviour, IDamageable, IHealthBarTarget
{
    [Header("Can Barı")]
    [SerializeField] string barName = "Boss";

    public bool IsTargetingPlayer => !isDead && fightStarted;
    public float Health01 => maxHp > 0f ? hp / maxHp : 0f;
    public string BarName => barName;
    public int BarPriority => 2;

    public enum BossAttack { Hook = 0, Punch = 1, Grab = 2, Kick = 3 }
    const int AttackCount = 4;

    public enum ModelAxis { Auto, X, Y, Z }

    [Serializable]
    public class AttackData
    {
        [Tooltip("Otomatik doldurulur")]
        public string name;
        public string trigger;
        public float minRange;
        public float maxRange;
        public float cooldown = 3f;
        public float damage = 10f;
        [Tooltip("Klibin toplam süresi (sn). Saldırı bu süre dolunca biter.")]
        public float duration = 1.2f;
        [Tooltip("Etkinin gerçekleştiği an: klip başladıktan kaç saniye sonra.")]
        public float hitTime = 0.4f;
        [Tooltip("Saldırı başlarken çalan ses.")]
        public AudioClip startSound;
        [NonSerialized] public float nextTime;
    }

    [Serializable]
    public class TransitionRow
    {
        [Tooltip("Otomatik doldurulur")]
        public string from;
        [Tooltip("Sıra: Hook, Punch, Grab, Kick. Toplamın 1 olması gerekmez, otomatik normalize edilir.")]
        public float[] to;
    }

    [Header("Health")]
    [SerializeField] float maxHp = 500f;
    [Tooltip("Ölünce obje yok edilmeden önceki bekleme süresi. Die klibinin süresine eşitle.")]
    [SerializeField] float destroyDelay = 0.5f;
    float hp;
    float nextDamageAnimTime;
    bool isDead;

    [Header("Loot & Gold")]
    [SerializeField, Range(0f, 1f)] float bossLootDropChance = 0.90f;
    [SerializeField] int minGold = 100;
    [SerializeField] int maxGold = 170;
    [SerializeField] float bossGoldMultiplier = 2.5f;

    [Header("Arena & Giriş Kamerası")]
    [Tooltip("Boş bırakırsan sahnede aşağıdaki Layer'daki Collider2D otomatik bulunur.")]
    [SerializeField] Collider2D arenaArea;
    [Tooltip("Arena Area boşsa bu Layer'daki trigger collider aranır (bossu içeren ya da en yakın olan seçilir).")]
    [SerializeField] string arenaLayerName = "BossArena";
    [Tooltip("Arena bulunamazsa yedek olarak kullanılır.")]
    [SerializeField] float activationRange = 12f;
    [SerializeField] Behaviour[] cameraControllers;
    [SerializeField, Range(0.2f, 1f)] float zoomFactor = 0.6f;
    [SerializeField] float zoomInTime = 0.8f;
    [SerializeField] float introHold = 2f;
    [SerializeField] float returnTime = 0.8f;
    [SerializeField] Vector2 focusOffset = new Vector2(0f, 1.5f);
    [SerializeField] bool lockPlayerDuringIntro = true;

    [Header("Movement (sadece yürüme)")]
    [SerializeField] float walkSpeed = 2.5f;
    [SerializeField] float stopDistance = 1.2f;
    [SerializeField] float decisionDelay = 0.4f;
    [SerializeField] float attackHeight = 1.8f;

    [Header("Tempo (hız ayarı)")]
    [Tooltip("1 = eski hız. Saldırı süreleri (duration, hitTime, grabThrowTime), cooldown ve karar bekleme süresi bu değere bölünür; saldırı animasyonu ve kanca hızı bu kadar hızlanır.")]
    [SerializeField, Range(0.5f, 3f)] float attackTempo = 1.5f;
    [Tooltip("Yürüme hız çarpanı.")]
    [SerializeField, Range(0.5f, 2f)] float moveTempo = 1.25f;

    [Header("Zorluk (kolaylaştırma çarpanları, 1 = eski zorluk)")]
    [Tooltip("Boss'un oyuncuya verdiği TÜM hasar (yumruk, tekme, hook, tutma, fırlatma) bununla çarpılır.")]
    [SerializeField, Range(0.1f, 1.5f)] float damageToPlayerMult = 0.6f;
    [Tooltip("Boss'un canı oyun başında bununla çarpılır (can barı da buna göre dolar).")]
    [SerializeField, Range(0.3f, 1.5f)] float bossHpMult = 0.8f;
    [Tooltip("Saldırı hızı çarpanı (Attack Tempo ile çarpılır). 1'in altı: saldırı animasyonları, vuruş anı ve hook uçuşu yavaşlar, kaçmak ve karşılık vermek kolaylaşır.")]
    [SerializeField, Range(0.4f, 1.5f)] float attackSpeedMult = 0.75f;
    [Tooltip("Yürüme hızı çarpanı. 1'in altı: boss oyuncuya daha yavaş yaklaşır.")]
    [SerializeField, Range(0.4f, 1.5f)] float moveSpeedMult = 0.8f;
    [Tooltip("Saldırı bekleme süreleri (cooldown) ve saldırılar arası karar süresi bununla çarpılır. 1'in üstü: boss daha seyrek saldırır.")]
    [SerializeField, Range(0.5f, 3f)] float pauseMult = 1.5f;
    [Tooltip("Oyuncuyu sersemleten sürelerin (hook, geri savurma, fırlatma) çarpanı. 1'in altı: daha kısa süre kontrolsüz kalırsın.")]
    [SerializeField, Range(0f, 1.5f)] float stunMult = 0.6f;
    [Tooltip("Hook oyuncuyu yakaladıktan sonra boss'un bir sonraki saldırıyı seçmeden önce beklediği süre (sn). Eskiden 0.1 sn'ydi: hook'tan hemen sonra yumruk/tutma geliyordu.")]
    [SerializeField] float hookFollowUpDelay = 0.8f;

    [Header("Markov Zinciri")]
    [SerializeField] float[] startWeights;
    [SerializeField] TransitionRow[] matrix;
    [SerializeField] AttackData[] attacks;

    [Header("Hook (elde taşınan kanca + çekme + stun)")]
    [Tooltip("SADECE KANCA modeli (zincirsiz). Prefab atarsan bossun eline kopyalanır, sahnede ele yerleştirdiğin objeyi atarsan o kullanılır. Boss elinde taşır, saldırıda fırlatır.")]
    [SerializeField] GameObject hookModel;
    [Tooltip("Bossun eli: kanca burada durur, zincir buradan çıkar.")]
    [SerializeField] Transform hookOrigin;
    [Tooltip("Kancanın ucunu fırlatma yönüne (+X) çevirmek için ek dönüş (örn. Z=90 / -90).")]
    [SerializeField] Vector3 hookEulerOffset = Vector3.zero;
    [Tooltip("Kancanın dibi (zincirin bağlandığı nokta), kancanın merkezinden kaç birim geride. Zincir bu noktadan başlayıp ele doğru dizilir. Pivot ortadaysa kanca uzunluğunun yarısı kadar ver.")]
    [SerializeField] float hookBaseOffset = 0.3f;

    [Header("Zincir (ayrı model, mesafeye göre art arda eklenir)")]
    [Tooltip("TEK halkalık zincir modeli (dikey durabilir). Mesafeye göre kancanın dibinden ele doğru kopyalanıp art arda dizilir ve fırlatma yönüne yatırılır. Prefab ya da sahnedeki obje atanabilir.")]
    [SerializeField] GameObject chainModel;
    [Tooltip("Halkanın uzun ekseni (model-yerel). Auto: en uzun eksen otomatik bulunur. Dikey model için Auto ya da Y.")]
    [SerializeField] ModelAxis chainAxis = ModelAxis.Auto;
    [Tooltip("Halkaların birbirine geçme oranı. 0 = uç uca, 0.15 = %15 iç içe. Sadece Chain Link Spacing 0 iken geçerli.")]
    [SerializeField, Range(0f, 0.5f)] float chainLinkOverlap = 0.15f;
    [Tooltip("İki halka arası mesafe (dünya birimi). 0 = halka boyundan otomatik hesaplanır.")]
    [SerializeField] float chainLinkSpacing = 0f;
    [Tooltip("Her ikinci halkayı 90° döndürür (gerçek zincir görünümü).")]
    [SerializeField] bool chainAlternateRoll = true;
    [Tooltip("Güvenlik: aynı anda en fazla bu kadar halka çıkar.")]
    [SerializeField] int chainMaxLinks = 64;
    [Tooltip("Yedek: Chain Model boşsa ayrı zincir için LineRenderer (Use World Space açık, Texture Mode = Tile).")]
    [SerializeField] LineRenderer hookLine;
    [Tooltip("Kancayı durduran duvar/zemin layer'ları.")]
    [SerializeField] LayerMask sightBlockLayer;
    [SerializeField] float hookThrowSpeed = 30f;
    [SerializeField] float hookRetractSpeed = 40f;
    [SerializeField] float hookHitRadius = 0.5f;         // hook'un oyuncuya değme toleransı
    [SerializeField] float hookMaxFlightTime = 1.5f;     // güvenlik: uçuş en fazla bu kadar sürer
    [SerializeField] float hookPullSpeed = 14f;
    [SerializeField] float hookStopDistance = 1.5f;
    [SerializeField] float hookMaxPullTime = 1.2f;
    [SerializeField] float hookStunDuration = 1.5f;

    [Header("Punch / Kick geri savurma")]
    [SerializeField] Vector2 punchKnockback = new Vector2(5f, 2f);
    [SerializeField] Vector2 kickKnockback = new Vector2(11f, 4f);
    [SerializeField] float knockbackStun = 0.25f;

    [Header("Grab (tut + hasar + fırlat)")]
    [SerializeField] Transform grabPoint;
    [SerializeField] float grabThrowTime = 1.2f;
    [SerializeField] float throwDamage = 20f;
    [SerializeField] Vector2 throwForce = new Vector2(14f, 8f);
    [SerializeField] float throwStun = 0.6f;

    [Header("Vuruş Kontrolü")]
    [SerializeField] float hitReachPadding = 0.4f;

    [Header("Animator")]
    [SerializeField] Animator animator;
    [SerializeField] string velocityParam = "Velocity";
    [SerializeField] string damageTrigger = "Damage";
    [SerializeField] string dieTrigger = "Die";
    [SerializeField] float damageReactTime = 0.35f;
    [SerializeField] float damageAnimCooldown = 0.5f;
    [Tooltip("Boss bir animasyonu bitirip çıkış geçişi olmadığı için son karede asılı kalırsa, bu süre (sn) sonra Idle'a zorla döndürülür.")]
    [SerializeField] float stuckAnimTimeout = 0.35f;

    [Header("Ses")]
    [SerializeField] AudioSource audioSource;
    [SerializeField, Range(0f, 1f)] float sfxVolume = 1f;
    [SerializeField] AudioClip introClip;
    [SerializeField] AudioClip footstepClip;
    [SerializeField] AudioClip hurtClip;
    [SerializeField] AudioClip deathClip;
    [SerializeField] AudioClip meleeHitClip;
    [SerializeField] AudioClip hookThrowClip;
    [SerializeField] AudioClip hookHitClip;
    [SerializeField] AudioClip hookRetractClip;
    [SerializeField] AudioClip grabClip;
    [SerializeField] AudioClip grabThrowClip;
    [SerializeField] float stepDistance = 1.2f;
    float nextStepTime;

    [Header("Olaylar")]
    public UnityEvent onIntroStart;
    public UnityEvent onFightStart;
    public UnityEvent onDeath;

    Rigidbody2D rb;
    Transform player;
    Rigidbody2D playerRb;
    Collider2D playerCol;
    HashSet<string> animParams = new HashSet<string>();

    bool facingRight = false;
    bool introStarted;
    bool fightStarted;
    bool busy;
    bool hookActive;          // hook fırlatma / çekme / geri toplama sürüyor
    bool hookConnected;
    Transform hookT;          // sadece kanca modeli
    Transform hookHoldParent;
    Vector3 hookHoldLocalPos;
    Quaternion hookHoldLocalRot;
    Vector3 hookHoldLocalScale;
    Vector3 hookWorldScale;
    Vector2 hookDir = Vector2.right;   // elden kancaya giden yön

    // Zincir: ayrı model, mesafeye göre art arda dizilen halkalar
    GameObject chainRoot;
    readonly List<Transform> chainLinks = new List<Transform>();
    Quaternion chainBaseRot = Quaternion.identity;   // halka modelinin orijinal (dikey) duruşu
    Vector3 chainAxisLocal = Vector3.up;             // halkanın uzun ekseni (model-yerel)
    Vector3 chainAxisWorld = Vector3.up;             // aynı eksen, orijinal duruşta
    float chainSpacing = 0.3f;                       // iki halka arası mesafe (dünya birimi)
    bool heldPlayer;
    bool playerLockedByBoss;
    float nextDecisionTime;
    Coroutine hookCo;          // takılırsa durdurabilmek için hook coroutine'i
    int idleStateHash;         // boss'un başlangıç (Idle) state'i; takılınca buraya dönülür
    float stuckSince = -1f;

    int lastAttack = -1;

    float FacingSign => facingRight ? 1f : -1f;
    float AttackTempo => attackTempo * attackSpeedMult;   // Inspector'daki Attack Tempo x Zorluk çarpanı
    public float Hp01 => Health01;

    void Reset()
    {
        attacks = null; matrix = null; startWeights = null;
        EnsureData();
    }

    void OnValidate() { EnsureData(); }

    void Awake()
    {
        EnsureData();
        maxHp = Mathf.Max(1f, maxHp * bossHpMult);
        hp = maxHp;
        rb = GetComponent<Rigidbody2D>();
        if (animator == null) animator = GetComponentInChildren<Animator>();
        if (animator != null) animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;   // ekran dışındayken animasyon donmasın

        if (audioSource == null) audioSource = GetComponent<AudioSource>();
        if (audioSource == null) audioSource = gameObject.AddComponent<AudioSource>();
        audioSource.playOnAwake = false;
        if (hookLine != null)
        {
            hookLine.useWorldSpace = true;
            hookLine.textureMode = LineTextureMode.Tile;   // uzadıkça zincir halkaları tekrar eder, esnemez
            hookLine.positionCount = 2;
            hookLine.enabled = false;
        }

        EnemyController.allEnemies.Add(gameObject);
        EnemyHealthBar.Register(this);
    }

    void Start()
    {
        CachePlayer();
        FindArenaByLayer();
        SetupHook();
        SetupChain();
        if (animator != null && animator.runtimeAnimatorController != null)
            foreach (var p in animator.parameters) animParams.Add(p.name);
    }

    void OnDestroy()
    {
        EnemyController.allEnemies.Remove(gameObject);
        EnemyHealthBar.Unregister(this);

        // Fırlatılmış (boss'tan ayrılmış) hook sahnede kalmasın
        if (hookT != null && !hookT.IsChildOf(transform)) Destroy(hookT.gameObject);
        if (chainRoot != null) Destroy(chainRoot);
    }

    void OnEnable()
    {
        if (isDead) return;

        // Obje kapanıp açılınca coroutine'ler ölmüş olur; kilitler açık kalırsa boss sonsuza kadar takılırdı
        busy = false;
        stuckSince = -1f;
        SetAnimSpeed(1f);
        ResetHook();           // hook henüz kurulmadıysa (ilk açılış) hiçbir şey yapmaz
        ClearAnimTriggers();
    }

    void OnDisable()
    {
        ReleasePlayerState();

        if (isDead) return;
        busy = false;
        hookCo = null;
    }

    void CachePlayer()
    {
        if (PlayerController.Instance == null) return;
        player = PlayerController.Instance.transform;
        playerRb = PlayerController.Instance.GetComponent<Rigidbody2D>();
        playerCol = PlayerController.Instance.normalcollider;
    }

    void Update()
    {
        if (isDead) return;

        if (player == null)
        {
            CachePlayer();
            if (player == null) return;
        }

        if (!introStarted)
        {
            CaptureIdleState();
            Stop();   // arenaya girilene kadar olduğu yerde dur
            if (PlayerInArena()) StartCoroutine(IntroRoutine());
            return;
        }

        if (!fightStarted || busy)
        {
            stuckSince = -1f;
            return;
        }

        WatchAnimatorStuck();
        FacePlayer();

        if (Time.time < nextDecisionTime)
        {
            Stop();
            return;
        }

        float dx = Mathf.Abs(player.position.x - transform.position.x);
        float dy = Mathf.Abs(player.position.y - transform.position.y);

        int next = ChooseAttack(dx, dy);
        if (next >= 0)
        {
            StartCoroutine(AttackRoutine(next));
            return;
        }

        if (dx > stopDistance) Walk(FacingSign);
        else Stop();
    }

    void LateUpdate()
    {
        if (heldPlayer && player != null)
        {
            player.position = grabPoint != null
                ? grabPoint.position
                : transform.position + new Vector3(FacingSign * 0.9f, 1f, 0f);
        }
    }

    static readonly float[] DefaultStart = { 0.40f, 0.25f, 0.10f, 0.25f };

    static readonly float[][] DefaultMatrix =
    {
        new[] { 0.00f, 0.35f, 0.40f, 0.25f },
        new[] { 0.25f, 0.10f, 0.35f, 0.30f },
        new[] { 0.35f, 0.30f, 0.00f, 0.35f },
        new[] { 0.35f, 0.35f, 0.30f, 0.00f },
    };

    static AttackData DefaultAttack(int i)
    {
        switch ((BossAttack)i)
        {
            case BossAttack.Hook: return new AttackData { trigger = "Hook", minRange = 5f, maxRange = 12f, cooldown = 8f, damage = 8f, duration = 1.5f, hitTime = 0.5f };
            case BossAttack.Punch: return new AttackData { trigger = "Punch", minRange = 0f, maxRange = 2f, cooldown = 1.5f, damage = 15f, duration = 1.0f, hitTime = 0.4f };
            case BossAttack.Grab: return new AttackData { trigger = "Grab", minRange = 0f, maxRange = 1.8f, cooldown = 9f, damage = 10f, duration = 2.0f, hitTime = 0.5f };
            default: return new AttackData { trigger = "Kick", minRange = 0f, maxRange = 2.4f, cooldown = 3f, damage = 18f, duration = 1.2f, hitTime = 0.45f };
        }
    }

    static TransitionRow DefaultRow(int i)
    {
        return new TransitionRow { to = (float[])DefaultMatrix[i].Clone() };
    }

    void EnsureData()
    {
        if (attacks == null || attacks.Length != AttackCount)
        {
            var old = attacks;
            attacks = new AttackData[AttackCount];
            for (int i = 0; i < AttackCount; i++)
                attacks[i] = (old != null && i < old.Length && old[i] != null) ? old[i] : DefaultAttack(i);
        }

        if (startWeights == null || startWeights.Length != AttackCount)
            startWeights = (float[])DefaultStart.Clone();

        if (matrix == null || matrix.Length != AttackCount)
        {
            matrix = new TransitionRow[AttackCount];
            for (int i = 0; i < AttackCount; i++) matrix[i] = DefaultRow(i);
        }

        for (int i = 0; i < AttackCount; i++)
        {
            if (attacks[i] == null) attacks[i] = DefaultAttack(i);
            attacks[i].name = ((BossAttack)i).ToString();

            if (matrix[i] == null || matrix[i].to == null || matrix[i].to.Length != AttackCount)
                matrix[i] = DefaultRow(i);
            matrix[i].from = ((BossAttack)i).ToString();
        }
    }

    // Arena Area atanmamışsa, sahnede arenaLayerName layer'ındaki Collider2D'yi bulur.
    // Birden fazla varsa bossu içeren, yoksa bossa en yakın olanı seçer.
    void FindArenaByLayer()
    {
        if (arenaArea != null) return;

        if (!string.IsNullOrEmpty(arenaLayerName))
        {
            int layer = LayerMask.NameToLayer(arenaLayerName);
            if (layer < 0)
            {
                Debug.LogWarning("BossController: '" + arenaLayerName + "' adında bir Layer yok. Edit > Project Settings > Tags and Layers bölümünden ekle.", this);
            }
            else
            {
                Vector2 bossPos = transform.position;
                float bestDist = float.MaxValue;

                foreach (Collider2D c in FindObjectsByType<Collider2D>(FindObjectsSortMode.None))
                {
                    if (c.gameObject.layer != layer || !c.enabled) continue;
                    if (c.transform.IsChildOf(transform)) continue;   // bossun kendi collider'ı olmasın

                    float d = c.OverlapPoint(bossPos) ? 0f : Vector2.Distance(c.ClosestPoint(bossPos), bossPos);
                    if (d < bestDist)
                    {
                        bestDist = d;
                        arenaArea = c;
                    }
                }
            }
        }

        if (arenaArea == null)
            Debug.LogWarning("BossController: '" + arenaLayerName + "' layer'ında arena collider'ı bulunamadı. Boss sadece Activation Range (" + activationRange + ") içinde uyanacak.", this);
    }

    bool PlayerInArena()
    {
        // Ayak noktası yerine gövde merkezine bakılır (arena kenarında kaçırmasın)
        Vector2 p = (playerCol != null && playerCol.enabled)
            ? (Vector2)playerCol.bounds.center
            : (Vector2)player.position;

        if (arenaArea != null) return arenaArea.OverlapPoint(p);
        return Vector2.Distance(transform.position, p) <= activationRange;
    }

    static float GetZoom(Camera c) { return c.orthographic ? c.orthographicSize : c.fieldOfView; }

    static void SetZoom(Camera c, float v)
    {
        if (c.orthographic) c.orthographicSize = v;
        else c.fieldOfView = v;
    }

    void SetCameraControllers(bool enabled)
    {
        if (cameraControllers == null) return;
        foreach (var c in cameraControllers) if (c != null) c.enabled = enabled;
    }

    IEnumerator IntroRoutine()
    {
        introStarted = true;
        onIntroStart?.Invoke();
        PlaySound(introClip);
        FacePlayer();
        if (lockPlayerDuringIntro) SetPlayerLocked(true);

        Camera cam = Camera.main;
        if (cam != null)
        {
            SetCameraControllers(false);

            Transform ct = cam.transform;
            Vector3 startPos = ct.position;
            float startZoom = GetZoom(cam);
            float targetZoom = startZoom * zoomFactor;
            Vector3 followOffset = startPos - player.position;
            Vector3 bossPos = new Vector3(
                transform.position.x + focusOffset.x,
                transform.position.y + focusOffset.y,
                startPos.z);

            float inTime = Mathf.Max(0.01f, zoomInTime);
            for (float t = 0f; t < inTime; t += Time.deltaTime)
            {
                float k = Mathf.SmoothStep(0f, 1f, t / inTime);
                ct.position = Vector3.Lerp(startPos, bossPos, k);
                SetZoom(cam, Mathf.Lerp(startZoom, targetZoom, k));
                yield return null;
            }
            ct.position = bossPos;
            SetZoom(cam, targetZoom);

            yield return new WaitForSeconds(introHold);

            float outTime = Mathf.Max(0.01f, returnTime);
            for (float t = 0f; t < outTime; t += Time.deltaTime)
            {
                float k = Mathf.SmoothStep(0f, 1f, t / outTime);
                ct.position = Vector3.Lerp(bossPos, player.position + followOffset, k);
                SetZoom(cam, Mathf.Lerp(targetZoom, startZoom, k));
                yield return null;
            }
            ct.position = player.position + followOffset;
            SetZoom(cam, startZoom);

            SetCameraControllers(true);
        }
        else
        {
            yield return new WaitForSeconds(introHold);
        }

        if (lockPlayerDuringIntro) SetPlayerLocked(false);

        fightStarted = true;
        nextDecisionTime = Time.time + 0.3f;
        onFightStart?.Invoke();
    }

    void Walk(float dir)
    {
        FaceDirection(dir > 0f);
        rb.linearVelocity = new Vector2(dir * walkSpeed * moveTempo * moveSpeedMult, rb.linearVelocity.y);
        SetVelocityAnim(Mathf.Abs(rb.linearVelocity.x));
        if (Mathf.Abs(rb.linearVelocity.y) < 0.1f) PlayFootstep(walkSpeed * moveTempo * moveSpeedMult);
    }

    void Stop()
    {
        rb.linearVelocity = new Vector2(0f, rb.linearVelocity.y);
        SetVelocityAnim(0f);
    }

    bool IsUsable(int i, float dx, float dy)
    {
        AttackData a = attacks[i];
        return Time.time >= a.nextTime
               && dx >= a.minRange && dx <= a.maxRange
               && dy <= attackHeight;
    }

    int ChooseAttack(float dx, float dy)
    {
        float[] row = lastAttack < 0 ? startWeights : matrix[lastAttack].to;
        float[] w = new float[AttackCount];
        float total = 0f;
        int usableCount = 0;

        for (int i = 0; i < AttackCount; i++)
        {
            if (!IsUsable(i, dx, dy)) continue;
            usableCount++;
            w[i] = Mathf.Max(0f, row[i]);
            total += w[i];
        }

        if (usableCount == 0) return -1;

        if (total <= 0f)
        {
            for (int i = 0; i < AttackCount; i++) w[i] = IsUsable(i, dx, dy) ? 1f : 0f;
            total = usableCount;
        }

        float roll = UnityEngine.Random.value * total;
        for (int i = 0; i < AttackCount; i++)
        {
            if (w[i] <= 0f) continue;
            if (roll < w[i]) return i;
            roll -= w[i];
        }

        for (int i = AttackCount - 1; i >= 0; i--) if (w[i] > 0f) return i;
        return -1;
    }

    IEnumerator AttackRoutine(int index)
    {
        busy = true;
        hookConnected = false;
        AttackData data = attacks[index];
        BossAttack type = (BossAttack)index;

        lastAttack = index;

        Stop();
        FacePlayer();
        SetAnimSpeed(AttackTempo);
        ClearAnimTriggers();   // bekleyen Damage vb. trigger'lar saldırı animasyonunu bozmasın
        Trigger(data.trigger);
        PlaySound(data.startSound);

        bool hitDone = false;
        bool throwDone = false;
        float t = 0f;

        // Güvenlik: bir şey takılırsa (hook coroutine'i hata verip hookActive açık kalırsa vb.) saldırı sonsuza kadar sürmesin
        float failSafeEnd = Time.time + data.duration / AttackTempo + hookMaxFlightTime + hookMaxPullTime + 3f;
        bool timedOut = false;

        while (t < data.duration || hookActive)
        {
            if (Time.time > failSafeEnd)
            {
                timedOut = true;
                break;
            }

            if (!hitDone && t >= data.hitTime)
            {
                hitDone = true;
                DoHit(type, data);
            }

            if (type == BossAttack.Grab && !throwDone && t >= grabThrowTime)
            {
                throwDone = true;
                DoGrabThrow();
            }

            t += Time.deltaTime * AttackTempo;   // süre daha hızlı akar: duration, hitTime, grabThrowTime kısalır
            yield return null;
        }

        if (timedOut)
        {
            Debug.LogWarning("BossController: '" + data.name + "' saldırısı beklenenden uzun sürdü, kilitler zorla açıldı.", this);
            if (hookCo != null) { StopCoroutine(hookCo); hookCo = null; }
            ReleasePlayerState();
            ResetHook();
        }

        if (heldPlayer) ReleaseHeldPlayer();

        SetAnimSpeed(1f);
        ClearAnimTriggers();   // tüketilmemiş trigger sonradan eski animasyonu oynatmasın
        data.nextTime = Time.time + data.cooldown * pauseMult / AttackTempo;
        nextDecisionTime = Time.time + (hookConnected ? hookFollowUpDelay : decisionDelay * pauseMult) / AttackTempo;
        busy = false;
    }

    void DoHit(BossAttack type, AttackData data)
    {
        if (player == null) return;

        switch (type)
        {
            case BossAttack.Hook: TryHook(data); break;
            case BossAttack.Punch: MeleeHit(data, punchKnockback); break;
            case BossAttack.Kick: MeleeHit(data, kickKnockback); break;
            case BossAttack.Grab: TryGrab(data); break;
        }
    }

    void MeleeHit(AttackData data, Vector2 knockback)
    {
        if (!PlayerInFront(data.maxRange + hitReachPadding)) return;

        DamagePlayer(data.damage);
        PlaySound(meleeHitClip);

        if (playerRb != null)
        {
            playerRb.linearVelocity = new Vector2(FacingSign * knockback.x, knockback.y);
            StunPlayer(knockbackStun);
        }
    }

    // ---------------- Hook: elde taşınan kanca + ayrı zincir ----------------

    void SetupHook()
    {
        if (hookModel == null) return;

        Transform hand = hookOrigin != null ? hookOrigin : transform;

        // Sahnedeki obje atandıysa onu kullanır, prefab atandıysa bossun eline kopyalar
        GameObject go = hookModel.scene.IsValid()
            ? hookModel
            : Instantiate(hookModel, hand, false);   // prefab'ın kendi yerel konum/dönüşünü korur

        hookT = go.transform;
        hookHoldParent = hookT.parent;
        hookHoldLocalPos = hookT.localPosition;
        hookHoldLocalRot = hookT.localRotation;
        hookHoldLocalScale = hookT.localScale;

        Vector3 lossy = hookT.lossyScale;
        hookWorldScale = new Vector3(Mathf.Abs(lossy.x), Mathf.Abs(lossy.y), Mathf.Abs(lossy.z));

        MakeInert(go);
    }

    // Zincir: tek halka modeli ölçülür, sonra mesafeye göre çoğaltılıp art arda dizilir
    void SetupChain()
    {
        if (chainModel == null) return;

        chainBaseRot = chainModel.transform.rotation;   // modelin sahnedeki / prefab'daki duruşu (dikey)
        Vector3 lossy = chainModel.transform.lossyScale;
        Vector3 worldScale = new Vector3(Mathf.Abs(lossy.x), Mathf.Abs(lossy.y), Mathf.Abs(lossy.z));

        chainRoot = new GameObject("BossChain");   // boss'a bağlı değil: boss flip'lenince ters ölçek taşımasın

        GameObject first = Instantiate(chainModel, Vector3.zero, chainBaseRot);
        first.SetActive(true);
        first.transform.localScale = worldScale;
        MakeInert(first);

        // Halkanın boyutunu ölç
        Bounds b = new Bounds(first.transform.position, Vector3.zero);
        bool hasBounds = false;
        foreach (Renderer r in first.GetComponentsInChildren<Renderer>())
        {
            if (!hasBounds) { b = r.bounds; hasBounds = true; }
            else b.Encapsulate(r.bounds);
        }

        if (!hasBounds)
            Debug.LogWarning("BossController: Zincir modelinde Renderer bulunamadı, halka boyutu tahmin edildi. Chain Link Spacing'i elle gir.", this);

        Vector3 size = hasBounds ? b.size : Vector3.one * 0.3f;
        float length;

        if (chainAxis == ModelAxis.Auto)
        {
            // Dünyada en uzun eksen (dikey model için Y) bulunur
            int wi = LongestAxis(size);
            Vector3 worldAxis = wi == 0 ? Vector3.right : (wi == 1 ? Vector3.up : Vector3.forward);
            chainAxisLocal = Quaternion.Inverse(chainBaseRot) * worldAxis;
            length = size[wi];
        }
        else
        {
            chainAxisLocal = chainAxis == ModelAxis.X ? Vector3.right : (chainAxis == ModelAxis.Y ? Vector3.up : Vector3.forward);
            Vector3 aw = chainBaseRot * chainAxisLocal;
            length = Vector3.Dot(size, new Vector3(Mathf.Abs(aw.x), Mathf.Abs(aw.y), Mathf.Abs(aw.z)));
        }

        chainAxisWorld = chainBaseRot * chainAxisLocal;
        chainSpacing = chainLinkSpacing > 0f
            ? chainLinkSpacing
            : Mathf.Max(0.02f, length * (1f - chainLinkOverlap));

        first.name = chainModel.name + " (link)";
        first.transform.SetParent(chainRoot.transform, true);
        chainLinks.Add(first.transform);

        chainRoot.SetActive(false);   // boştayken gizli
        if (chainModel.scene.IsValid()) chainModel.SetActive(false);   // sahnedeki şablon görünmesin
    }

    static int LongestAxis(Vector3 size)
    {
        if (size.x >= size.y && size.x >= size.z) return 0;
        return size.y >= size.z ? 1 : 2;
    }

    // Hook sadece görsel: çarpışma hesabı kodda yapılır
    void MakeInert(GameObject model)
    {
        foreach (var c in model.GetComponentsInChildren<Collectible>(true)) c.enabled = false;
        foreach (var c in model.GetComponentsInChildren<Collider2D>(true)) c.enabled = false;
        foreach (var c in model.GetComponentsInChildren<Collider>(true)) c.enabled = false;
        foreach (var body in model.GetComponentsInChildren<Rigidbody2D>(true)) body.simulated = false;
        foreach (var body in model.GetComponentsInChildren<Rigidbody>(true)) body.isKinematic = true;
    }

    Vector2 HookOriginPos()
    {
        return hookOrigin != null ? (Vector2)hookOrigin.position : (Vector2)transform.position + Vector2.up;
    }

    void TryHook(AttackData data)
    {
        if (hookActive) return;
        hookCo = StartCoroutine(HookRoutine(data));
    }

    IEnumerator HookRoutine(AttackData data)
    {
        if (player == null) yield break;
        hookActive = true;

        Vector2 origin = HookOriginPos();
        Vector2 dir = (PlayerCenter() - origin).normalized;

        // Arkasına fırlatmasın
        if (dir.sqrMagnitude < 0.01f) dir = new Vector2(FacingSign, 0f);
        else if (dir.x * FacingSign < 0f) dir = new Vector2(FacingSign, dir.y).normalized;

        float maxDistance = data.maxRange + hitReachPadding;
        BeginHookFlight(origin, dir);
        PlaySound(hookThrowClip);

        Vector2 pos = origin;
        float travelled = 0f;
        float t = 0f;
        bool hit = false;

        // 1) Fırlatma: hook ilerler, zincir hook'a doğru uzar
        while (travelled < maxDistance && t < hookMaxFlightTime)
        {
            float step = hookThrowSpeed * AttackTempo * Time.deltaTime;
            Vector2 next = pos + dir * step;

            // Duvara/zemine çarparsa kanca boşa gider
            if (Physics2D.Linecast(pos, next, sightBlockLayer).collider != null) break;

            hit = SegmentTouchesPlayer(pos, next);
            pos = next;
            travelled += step;
            t += Time.deltaTime;
            PlaceHook(pos);

            if (hit) break;
            yield return null;
        }

        // 2) Oyuncuya takıldıysa çek + hasar + stun
        if (hit)
        {
            hookConnected = true;
            PlaySound(hookHitClip);
            yield return HookPullRoutine(data);
            pos = PlayerCenter();
        }

        // 3) Hook ve zincir ele geri toplanır
        PlaySound(hookRetractClip);
        yield return HookRetractRoutine(pos);
        ResetHook();
        hookCo = null;
    }

    IEnumerator HookPullRoutine(AttackData data)
    {
        SetPlayerLocked(true);

        float t = 0f;
        while (t < hookMaxPullTime && player != null)
        {
            float dx = transform.position.x - player.position.x;
            if (Mathf.Abs(dx) <= hookStopDistance) break;

            if (playerRb != null)
                playerRb.linearVelocity = new Vector2(Mathf.Sign(dx) * hookPullSpeed, playerRb.linearVelocity.y);

            PlaceHook(PlayerCenter());   // hook oyuncuya takılı, zincir gerilir

            t += Time.fixedDeltaTime;
            yield return new WaitForFixedUpdate();
        }

        if (playerRb != null) playerRb.linearVelocity = new Vector2(0f, playerRb.linearVelocity.y);

        DamagePlayer(data.damage);

        SetPlayerLocked(false);
        StunPlayer(hookStunDuration);
    }

    IEnumerator HookRetractRoutine(Vector2 from)
    {
        Vector2 pos = from;
        float t = 0f;

        while (t < 2f)
        {
            Vector2 hand = HookOriginPos();
            float step = hookRetractSpeed * AttackTempo * Time.deltaTime;
            if (Vector2.Distance(pos, hand) <= step) break;

            pos = Vector2.MoveTowards(pos, hand, step);
            PlaceHook(pos);

            t += Time.deltaTime;
            yield return null;
        }
    }

    // Hook'u elden ayırır, fırlatma yönünü belirler, zinciri açar
    void BeginHookFlight(Vector2 origin, Vector2 dir)
    {
        hookDir = dir;

        if (chainRoot != null)
        {
            chainRoot.SetActive(true);
        }
        else if (hookLine != null)
        {
            hookLine.positionCount = 2;
            hookLine.enabled = true;
        }

        if (hookT != null)
        {
            hookT.SetParent(null, true);
            hookT.localScale = hookWorldScale;   // boss flip'lendiyse ters ölçek taşımasın
        }

        PlaceHook(origin);
    }

    // Kancayı pozisyona koyar, yönüne çevirir, zinciri el ile kanca arasına dizer
    void PlaceHook(Vector2 pos)
    {
        Vector2 hand = HookOriginPos();
        Vector2 delta = pos - hand;
        float dist = delta.magnitude;
        if (dist > 0.05f) hookDir = delta / dist;

        if (hookT != null)
        {
            float ang = Mathf.Atan2(hookDir.y, hookDir.x) * Mathf.Rad2Deg;
            hookT.SetPositionAndRotation(
                new Vector3(pos.x, pos.y, hookT.position.z),
                Quaternion.Euler(0f, 0f, ang) * Quaternion.Euler(hookEulerOffset));
        }

        if (chainRoot != null)
        {
            UpdateChain(hand, pos, dist);
            return;
        }

        // Yedek: zincir modeli yoksa LineRenderer
        if (hookLine != null)
        {
            Vector3 start = hookOrigin != null ? hookOrigin.position : transform.position + Vector3.up;
            hookLine.SetPosition(0, start);
            hookLine.SetPosition(1, new Vector3(pos.x, pos.y, start.z));
        }
    }

    // Zincir halkalarını kancanın dibinden başlayarak ele doğru, mesafe kadar art arda dizer
    void UpdateChain(Vector2 hand, Vector2 hookPos, float dist)
    {
        Vector2 dir = hookDir;
        float available = Mathf.Max(0f, dist - hookBaseOffset);   // kanca dibi ile el arasındaki boşluk
        int count = 0;
        if (available > 0.01f)
            count = Mathf.Min(Mathf.Max(1, chainMaxLinks), Mathf.CeilToInt(available / chainSpacing));

        Vector2 chainEnd = hookPos - dir * hookBaseOffset;         // kancanın dibi
        float z = hookOrigin != null ? hookOrigin.position.z : transform.position.z;

        // Dikey model, fırlatma yönüne yatırılır
        Quaternion rot = ChainRotation(dir);
        Quaternion rolled = Quaternion.AngleAxis(90f, new Vector3(dir.x, dir.y, 0f)) * rot;   // her ikinci halka 90° dönük (gerçek zincir görünümü)

        for (int i = 0; i < count; i++)
        {
            Transform link = GetChainLink(i);
            if (!link.gameObject.activeSelf) link.gameObject.SetActive(true);

            float back = Mathf.Min(chainSpacing * (i + 0.5f), available);   // kanca dibinden geriye doğru
            Vector2 p = chainEnd - dir * back;

            bool odd = chainAlternateRoll && (i & 1) == 1;
            link.SetPositionAndRotation(new Vector3(p.x, p.y, z), odd ? rolled : rot);
        }

        for (int i = count; i < chainLinks.Count; i++)
            if (chainLinks[i].gameObject.activeSelf) chainLinks[i].gameObject.SetActive(false);
    }

    // Zincir modelinin uzun eksenini verilen yöne çevirir
    Quaternion ChainRotation(Vector2 dir)
    {
        Vector3 d = new Vector3(dir.x, dir.y, 0f);
        Vector3 a = chainAxisWorld;

        if (a.x * a.x + a.y * a.y > 0.25f)
        {
            // Uzun eksen ekran düzleminde (dikey / yatay): sadece Z etrafında döner, model kameraya aynı yüzle bakar
            float ang = Mathf.Atan2(d.y, d.x) - Mathf.Atan2(a.y, a.x);
            return Quaternion.Euler(0f, 0f, ang * Mathf.Rad2Deg) * chainBaseRot;
        }

        return Quaternion.FromToRotation(a, d) * chainBaseRot;
    }

    Transform GetChainLink(int index)
    {
        while (chainLinks.Count <= index)
        {
            GameObject g = Instantiate(chainLinks[0].gameObject, chainRoot.transform);
            g.name = chainLinks[0].name;
            chainLinks.Add(g.transform);
        }
        return chainLinks[index];
    }

    void HideChain()
    {
        if (hookLine != null) hookLine.enabled = false;
        if (chainRoot != null) chainRoot.SetActive(false);
    }

    // Hook'u ele geri takar, zinciri kapatır
    void ResetHook()
    {
        HideChain();
        hookActive = false;

        if (hookT == null) return;

        hookT.SetParent(hookHoldParent != null ? hookHoldParent : transform, false);
        hookT.localPosition = hookHoldLocalPos;
        hookT.localRotation = hookHoldLocalRot;
        hookT.localScale = hookHoldLocalScale;
    }

    bool SegmentTouchesPlayer(Vector2 a, Vector2 b)
    {
        // Hızlı hook oyuncunun içinden geçip tünellemesin diye yol parçalara bölünür
        int n = Mathf.Max(1, Mathf.CeilToInt(Vector2.Distance(a, b) / Mathf.Max(0.05f, hookHitRadius)));
        for (int i = 1; i <= n; i++)
            if (HookTouchesPlayer(Vector2.Lerp(a, b, i / (float)n))) return true;
        return false;
    }

    bool HookTouchesPlayer(Vector2 p)
    {
        if (playerCol != null && playerCol.enabled && playerCol.gameObject.activeInHierarchy)
        {
            Vector2 closest = playerCol.ClosestPoint(p);
            return (closest - p).sqrMagnitude <= hookHitRadius * hookHitRadius;
        }
        return Vector2.Distance(p, PlayerCenter()) <= hookHitRadius + 0.4f;
    }

    Vector2 PlayerCenter()
    {
        if (player == null) return (Vector2)transform.position + Vector2.up * 0.5f;
        if (playerCol != null && playerCol.enabled) return playerCol.bounds.center;
        return (Vector2)player.position + Vector2.up * 0.5f;
    }

    void TryGrab(AttackData data)
    {
        if (heldPlayer || !PlayerInFront(data.maxRange + hitReachPadding)) return;

        heldPlayer = true;
        SetPlayerLocked(true);
        PlaySound(grabClip);
        if (playerRb != null)
        {
            playerRb.linearVelocity = Vector2.zero;
            playerRb.simulated = false;
        }
        DamagePlayer(data.damage);
    }

    void DoGrabThrow()
    {
        if (!heldPlayer || player == null) return;

        ReleaseHeldPlayer();
        if (playerRb != null)
            playerRb.linearVelocity = new Vector2(FacingSign * throwForce.x, throwForce.y);
        PlaySound(grabThrowClip);

        DamagePlayer(throwDamage);
        StunPlayer(throwStun);
    }

    void ReleaseHeldPlayer()
    {
        heldPlayer = false;
        if (playerRb != null) playerRb.simulated = true;
        SetPlayerLocked(false);
    }

    bool PlayerInFront(float reach)
    {
        float dx = (player.position.x - transform.position.x) * FacingSign;
        float dy = Mathf.Abs(player.position.y - transform.position.y);
        return dx >= -0.3f && dx <= reach && dy <= attackHeight;
    }

    void DamagePlayer(float amount)
    {
        if (PlayerController.Instance != null)
            PlayerController.Instance.TakeDamage(amount * damageToPlayerMult);
    }

    void SetPlayerLocked(bool locked)
    {
        if (PlayerController.Instance == null) return;
        playerLockedByBoss = locked;

        if (locked && playerRb != null && playerRb.simulated)
            playerRb.linearVelocity = new Vector2(0f, playerRb.linearVelocity.y);

        if (PlayerController.Instance is IStunnable s) s.SetControlLocked(locked);
        else PlayerController.Instance.enabled = !locked;
    }

    void StunPlayer(float duration)
    {
        duration *= stunMult;
        if (PlayerController.Instance == null || duration <= 0f) return;

        if (PlayerController.Instance is IStunnable s) s.Stun(duration);
        else StartCoroutine(FallbackStun(duration));
    }

    IEnumerator FallbackStun(float duration)
    {
        SetPlayerLocked(true);
        yield return new WaitForSeconds(duration);
        SetPlayerLocked(false);
    }

    void ReleasePlayerState()
    {
        HideChain();
        hookActive = false;

        if (heldPlayer)
        {
            heldPlayer = false;
            if (playerRb != null) playerRb.simulated = true;
        }

        if (playerLockedByBoss) SetPlayerLocked(false);
    }

    public void TakeDamage(float attackDamage)
    {
        if (isDead) return;
        if (!fightStarted) return;

        hp -= attackDamage;

        if (hp <= 0f)
        {
            Die();
            return;
        }

        PlaySound(hurtClip);

        if (!busy && Time.time >= nextDamageAnimTime)
        {
            nextDamageAnimTime = Time.time + damageAnimCooldown;
            ClearAnimTriggers();
            Trigger(damageTrigger);
            nextDecisionTime = Mathf.Max(nextDecisionTime, Time.time + damageReactTime / AttackTempo);
        }
    }

    void Die()
    {
        isDead = true;
        busy = false;
        StopAllCoroutines();
        SetAnimSpeed(1f);
        ReleasePlayerState();
        ResetHook();   // fırlatılmış hook'u ele geri takar
        SetCameraControllers(true);

        foreach (Collider2D c in GetComponents<Collider2D>()) c.enabled = false;

        if (rb != null)
        {
            rb.linearVelocity = Vector2.zero;
            rb.bodyType = RigidbodyType2D.Kinematic;
        }

        SetVelocityAnim(0f);

        // Bekleyen diğer trigger'lar ölüm animasyonunu bölmesin
        ClearAnimTriggers();
        Trigger(dieTrigger);
        PlayDeathSound();

        LootDropSystem.AwardGold(minGold, maxGold, bossGoldMultiplier);
        LootDropSystem.TryDropLoot(transform.position, bossLootDropChance, true);

        onDeath?.Invoke();
        Destroy(gameObject, destroyDelay);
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

    // Obje yok edilse ya da kapatılsa da ses yarıda kesilmesin diye ayrı bir objede çalar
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

    // Bekleyen (tüketilmemiş) Damage ve saldırı trigger'larını siler; Die trigger'ına dokunmaz.
    void ClearAnimTriggers()
    {
        if (animator == null || animParams.Count == 0) return;

        if (animParams.Contains(damageTrigger)) animator.ResetTrigger(damageTrigger);
        foreach (AttackData a in attacks)
            if (a != null && animParams.Contains(a.trigger)) animator.ResetTrigger(a.trigger);
    }

    // Boss arenaya girmeden önce Idle'dadır: o anki state kaydedilir, takılınca buraya dönülür.
    void CaptureIdleState()
    {
        if (idleStateHash != 0 || animator == null || animator.runtimeAnimatorController == null) return;
        if (animator.IsInTransition(0)) return;

        int h = animator.GetCurrentAnimatorStateInfo(0).shortNameHash;
        if (h != 0) idleStateHash = h;
    }

    // Döngüsüz bir animasyon bitmiş ama Animator'da çıkış geçişi yoksa boss son karede asılı kalır.
    // Boss meşgul değilken bu durum Stuck Anim Timeout süresince sürerse Idle'a zorla döndürülür.
    void WatchAnimatorStuck()
    {
        if (animator == null || idleStateHash == 0 || animator.runtimeAnimatorController == null) return;

        AnimatorStateInfo st = animator.GetCurrentAnimatorStateInfo(0);
        bool holdingLastFrame = !animator.IsInTransition(0)
                                && !st.loop
                                && st.shortNameHash != idleStateHash
                                && st.normalizedTime >= 1f;

        if (!holdingLastFrame)
        {
            stuckSince = -1f;
            return;
        }

        if (stuckSince < 0f)
        {
            stuckSince = Time.time;
            return;
        }

        if (Time.time - stuckSince < stuckAnimTimeout) return;

        stuckSince = -1f;

        AnimatorClipInfo[] clips = animator.GetCurrentAnimatorClipInfo(0);
        string clipName = clips.Length > 0 && clips[0].clip != null ? clips[0].clip.name : "?";
        Debug.LogWarning("BossController: '" + clipName + "' animasyonu bittikten sonra Animator'da çıkış geçişi yok, boss Idle'a döndürüldü. Animator Controller'da bu state'ten Idle'a geçiş (Has Exit Time) eklemen en doğrusu.", this);

        ClearAnimTriggers();
        animator.CrossFadeInFixedTime(idleStateHash, 0.1f);
    }

    void OnDrawGizmosSelected()
    {
        if (arenaArea == null)
        {
            Gizmos.color = Color.yellow;
            Gizmos.DrawWireSphere(transform.position, activationRange);
        }

        if (attacks == null) return;
        Color[] colors = { Color.magenta, Color.red, new Color(1f, 0.5f, 0f), Color.green };
        for (int i = 0; i < attacks.Length && i < colors.Length; i++)
        {
            if (attacks[i] == null) continue;
            Gizmos.color = colors[i];
            Vector3 y = Vector3.up * (0.2f + i * 0.15f);
            Gizmos.DrawLine(transform.position + y + Vector3.right * attacks[i].minRange,
                            transform.position + y + Vector3.right * attacks[i].maxRange);
        }
    }
}