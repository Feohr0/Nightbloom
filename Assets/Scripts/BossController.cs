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

    public enum StretchAxis { Auto, X, Y, Z }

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

    [Header("Hook (fırlatılan model + uzayan zincir + çekme + stun)")]
    [Tooltip("TEK model: prefab atarsan bossun eline kopyalanır, sahnede ele yerleştirdiğin objeyi atarsan o kullanılır. Boss elinde taşır, saldırıda fırlatır.")]
    [SerializeField] GameObject hookModel;
    [Tooltip("Bossun eli: hook burada durur, zincir buradan çıkar.")]
    [SerializeField] Transform hookOrigin;
    [Tooltip("AÇIK: model iki ucu kanca, ortası zincir olan TEK 3D mesh'tir. Kancalar sabit kalır, ortadaki zincir bölgesi el ile hedef arasına gerdirilir (ayrı zincir gerekmez). Modelin import ayarında Read/Write açık olmalı.")]
    [SerializeField] bool stretchModel = true;
    [Tooltip("Modelin uzun ekseni. Auto: en uzun eksen otomatik bulunur.")]
    [SerializeField] StretchAxis stretchAxis = StretchAxis.Auto;
    [Tooltip("Oyuncuya giden kanca, uzun eksenin üst (maksimum) ucu mu? Kapalıysa alt (minimum) uçtur; diğer uç elde kalır.")]
    [SerializeField] bool modelTipIsTop = true;
    [Tooltip("Alt (minimum) uçtaki kancanın, toplam uzunluğa oranı. Bu kısım gerilmez.")]
    [SerializeField, Range(0f, 0.45f)] float capFractionMin = 0.18f;
    [Tooltip("Üst (maksimum) uçtaki kancanın, toplam uzunluğa oranı. Bu kısım gerilmez.")]
    [SerializeField, Range(0f, 0.45f)] float capFractionMax = 0.18f;
    [Tooltip("Sadece Stretch Model kapalıyken: modelin ucunu fırlatma yönüne (+X) çevirmek için ek dönüş (örn. Z=90 / -90).")]
    [SerializeField] Vector3 hookEulerOffset = Vector3.zero;
    [Tooltip("Sadece Stretch Model kapalıyken: ayrı zincir için LineRenderer (Use World Space açık, Texture Mode = Tile).")]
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
    Transform hookT;          // tek hook modeli
    Transform hookHoldParent;
    Vector3 hookHoldLocalPos;
    Quaternion hookHoldLocalRot;
    Vector3 hookHoldLocalScale;
    Vector3 hookWorldScale;
    bool stretchMode;
    MeshFilter hookMF;
    Mesh hookMesh;               // gerdirilen mesh kopyası (paylaşılan asıl mesh bozulmasın)
    Vector3[] hookBaseVerts;
    Vector3[] hookVerts;
    int axisIdx;                 // 0 = X, 1 = Y, 2 = Z (mesh-yerel)
    float meshMin, meshMax;      // mesh'in uzun eksendeki sınırları (mesh-yerel)
    float capMin, capMax;        // uçlardaki sabit kanca uzunlukları (mesh-yerel)
    float axisScale = 1f;        // mesh-yerel uzunluk -> dünya uzunluğu çarpanı
    float hookMinLength;         // dünya birimi: iki kanca üst üste gelmeden en kısa hâl
    Vector3 axisVec;
    Vector3 meshAxisInRoot;      // uzun eksen, hook kök objesinin yerel uzayında
    Vector3 anchorMinRoot, anchorMaxRoot;   // iki uç noktanın kök objeye göre yeri
    bool heldPlayer;
    bool playerLockedByBoss;
    float nextDecisionTime;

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
        if (animator != null && animator.runtimeAnimatorController != null)
            foreach (var p in animator.parameters) animParams.Add(p.name);
    }

    void OnDestroy()
    {
        EnemyController.allEnemies.Remove(gameObject);
        EnemyHealthBar.Unregister(this);

        // Fırlatılmış (boss'tan ayrılmış) hook sahnede kalmasın
        if (hookT != null && !hookT.IsChildOf(transform)) Destroy(hookT.gameObject);
        if (hookMesh != null) Destroy(hookMesh);
    }

    void OnDisable()
    {
        ReleasePlayerState();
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
            Stop();   // arenaya girilene kadar olduğu yerde dur
            if (PlayerInArena()) StartCoroutine(IntroRoutine());
            return;
        }

        if (!fightStarted || busy) return;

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
        Trigger(data.trigger);
        PlaySound(data.startSound);

        bool hitDone = false;
        bool throwDone = false;
        float t = 0f;

        while (t < data.duration || hookActive)
        {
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

        if (heldPlayer) ReleaseHeldPlayer();

        SetAnimSpeed(1f);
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

    // ---------------- Hook: fırlatılan model + uzayan zincir ----------------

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

        hookMF = go.GetComponentInChildren<MeshFilter>(true);
        Mesh src = hookMF != null ? hookMF.sharedMesh : null;

        if (stretchModel && src != null && !src.isReadable)
            Debug.LogWarning("BossController: Hook modelinde Read/Write kapalı, gerdirilemiyor. Modelin Import ayarlarında Model > Read/Write'ı aç.", this);

        stretchMode = stretchModel && src != null && src.isReadable;

        if (stretchMode)
        {
            hookMesh = Instantiate(src);
            hookMesh.name = src.name + " (stretch)";
            hookMesh.MarkDynamic();
            hookMF.sharedMesh = hookMesh;

            hookBaseVerts = src.vertices;
            hookVerts = new Vector3[hookBaseVerts.Length];

            Bounds b = src.bounds;
            axisIdx = stretchAxis == StretchAxis.Auto ? LongestAxis(b.size) : (int)stretchAxis - 1;
            axisVec = axisIdx == 0 ? Vector3.right : (axisIdx == 1 ? Vector3.up : Vector3.forward);

            meshMin = b.min[axisIdx];
            meshMax = b.max[axisIdx];
            float total = meshMax - meshMin;
            capMin = total * capFractionMin;
            capMax = total * capFractionMax;

            axisScale = Mathf.Max(0.0001f, Mathf.Abs(hookMF.transform.lossyScale[axisIdx]));
            hookMinLength = (capMin + capMax) * axisScale;

            // Mesh'in uç noktaları ve ekseni, hook kök objesinin yerel uzayında (ölçek/yansıma bağımsız)
            Vector3 minPt = b.center; minPt[axisIdx] = meshMin;
            Vector3 maxPt = b.center; maxPt[axisIdx] = meshMax;

            Quaternion rotInRoot = Quaternion.identity;
            Vector3 pMin = minPt;
            Vector3 pMax = maxPt;
            for (Transform t = hookMF.transform; t != null && t != hookT; t = t.parent)
            {
                rotInRoot = t.localRotation * rotInRoot;
                pMin = t.localPosition + t.localRotation * Vector3.Scale(t.localScale, pMin);
                pMax = t.localPosition + t.localRotation * Vector3.Scale(t.localScale, pMax);
            }

            meshAxisInRoot = rotInRoot * axisVec;
            anchorMinRoot = pMin;
            anchorMaxRoot = pMax;

            go.SetActive(false);   // boştayken gizli, sadece saldırıda görünür
        }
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
        StartCoroutine(HookRoutine(data));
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

    // Hook'u elden ayırır, fırlatma yönüne çevirir, zinciri açar
    void BeginHookFlight(Vector2 origin, Vector2 dir)
    {
        if (hookLine != null)
        {
            hookLine.positionCount = 2;
            hookLine.enabled = true;
        }

        if (hookT != null)
        {
            hookT.SetParent(null, true);
            hookT.localScale = hookWorldScale;   // boss flip'lendiyse ters ölçek taşımasın

            if (stretchMode)
            {
                hookT.gameObject.SetActive(true);   // yön ve uzunluk PlaceHook'ta her karede ayarlanır
            }
            else
            {
                float ang = Mathf.Atan2(dir.y, dir.x) * Mathf.Rad2Deg;
                hookT.rotation = Quaternion.Euler(0f, 0f, ang) * Quaternion.Euler(hookEulerOffset);
            }
        }

        PlaceHook(origin);
    }

    // Hook'u pozisyona koyar, zinciri el ile hook arasında gerer
    void PlaceHook(Vector2 pos)
    {
        if (stretchMode)
        {
            StretchHook(HookOriginPos(), pos);
            return;
        }

        if (hookT != null) hookT.position = new Vector3(pos.x, pos.y, hookT.position.z);

        if (hookLine != null)
        {
            Vector3 start = hookOrigin != null ? hookOrigin.position : transform.position + Vector3.up;
            hookLine.SetPosition(0, start);
            hookLine.SetPosition(1, new Vector3(pos.x, pos.y, start.z));
        }
    }

    // Tek mesh'i el (hand) ile uç (tip) arasına gerdirir: uçlardaki kancalar sabit boyutta kalır, ortadaki zincir bölgesi uzar
    void StretchHook(Vector2 hand, Vector2 tip)
    {
        if (hookT == null || hookMesh == null) return;

        Vector2 delta = tip - hand;
        float dist = Mathf.Max(0.01f, delta.magnitude);
        Vector3 dir = new Vector3(delta.x / dist, delta.y / dist, 0f);

        // Hook'u elden uca giden yöne çevir (el ucu -> oyuncuya giden uç)
        Vector3 axis = meshAxisInRoot * (modelTipIsTop ? 1f : -1f);
        Quaternion baseRot = hookHoldLocalRot;   // modelin prefab'daki duruşu
        Vector3 axisBase = baseRot * axis;

        if (axisBase.x * axisBase.x + axisBase.y * axisBase.y > 0.25f)
        {
            // Uzun eksen ekran düzleminde: sadece Z etrafında döner, model kameraya aynı yüzle bakar
            float ang = Mathf.Atan2(dir.y, dir.x) - Mathf.Atan2(axisBase.y, axisBase.x);
            hookT.rotation = Quaternion.Euler(0f, 0f, ang * Mathf.Rad2Deg) * baseRot;
        }
        else
        {
            hookT.rotation = Quaternion.FromToRotation(axisBase, dir) * baseRot;
        }

        // Mesh'i hedef uzunluğa gerdir
        float lengthWorld = Mathf.Max(dist, hookMinLength);
        ApplyStretch(lengthWorld / axisScale);

        // El ucundaki kanca, elin konumuna oturur
        Vector3 handAnchor = modelTipIsTop ? anchorMinRoot : anchorMaxRoot;
        Vector3 off = hookT.rotation * Vector3.Scale(hookT.localScale, handAnchor);
        float z = hookOrigin != null ? hookOrigin.position.z : transform.position.z;
        hookT.position = new Vector3(hand.x - off.x, hand.y - off.y, z - off.z);
    }

    // Mesh'in uzun eksendeki toplam uzunluğunu (mesh-yerel birim) targetLen yapar
    void ApplyStretch(float targetLen)
    {
        float L0 = meshMax - meshMin;
        float handCap = modelTipIsTop ? capMin : capMax;
        float tipCap = modelTipIsTop ? capMax : capMin;

        float M0 = Mathf.Max(0.0001f, L0 - handCap - tipCap);          // orijinal zincir bölgesi
        float M = Mathf.Max(0.0001f, targetLen - handCap - tipCap);    // yeni zincir bölgesi
        float k = M / M0;
        float shift = M - M0;

        for (int i = 0; i < hookBaseVerts.Length; i++)
        {
            Vector3 v = hookBaseVerts[i];
            float a = v[axisIdx];
            float t = modelTipIsTop ? a - meshMin : meshMax - a;   // el ucundan uzaklık

            float t2;
            if (t <= handCap) t2 = t;                               // el ucundaki kanca: sabit
            else if (t >= L0 - tipCap) t2 = t + shift;              // uçtaki kanca: olduğu gibi kayar
            else t2 = handCap + (t - handCap) * k;                  // zincir: gerilir

            v[axisIdx] = modelTipIsTop ? meshMin + t2 : meshMax - t2;
            hookVerts[i] = v;
        }

        hookMesh.SetVertices(hookVerts);
        hookMesh.RecalculateBounds();
    }

    // Hook'u ele geri takar, zinciri kapatır
    void ResetHook()
    {
        if (hookLine != null) hookLine.enabled = false;
        hookActive = false;

        if (hookT == null) return;

        hookT.SetParent(hookHoldParent != null ? hookHoldParent : transform, false);
        hookT.localPosition = hookHoldLocalPos;
        hookT.localRotation = hookHoldLocalRot;
        hookT.localScale = hookHoldLocalScale;

        if (stretchMode) hookT.gameObject.SetActive(false);   // gerilen sprite boştayken gizli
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
        if (hookLine != null) hookLine.enabled = false;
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
        if (animator != null)
        {
            if (animParams.Contains(damageTrigger)) animator.ResetTrigger(damageTrigger);
            foreach (AttackData a in attacks)
                if (animParams.Contains(a.trigger)) animator.ResetTrigger(a.trigger);
        }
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