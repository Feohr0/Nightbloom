using System.Collections;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Sallanan, ESNEMEZ ip (sabit uzunlukta sarkaç). Görsel parçalardan oyun başında kurulur.
///  - Sallanma noktası (pivot) bu objenin konumudur.
///  - Karakter ipin trigger collider'ına girince (zıplayarak ya da düşerek) ipi tutar.
///  - Tutunurken Climb trigger'ı atılır, döngülü Climb animasyonu İLK KAREDE dondurulur,
///    karakter ipten ayrılana kadar öyle kalır.
///  - Sağ/sol tuşu ile salınım büyütülür. Space ile istenen anda ipten atlanır (sallanma hızı korunur).
///  - Aşağı tuşu (dropWithDown) zıplamadan bırakır.
///
/// Kurulum: Rope ve trigger BoxCollider2D aynı objede (Scale 1, Rotation 0), parça sprite'ları Inspector'dan atanır.
/// Fizik tek sarkaçtır, parçalarda Rigidbody/HingeJoint OLMAMALI.
/// </summary>
public class Rope : MonoBehaviour
{
    [Header("Parça Sprite'ları")]
    [SerializeField] Sprite anchorSprite;                 // tavan bağlantısı (opsiyonel, dönmez)
    [SerializeField] Sprite middleSprite;                 // tekrar eden parça (zorunlu)
    [Tooltip("Opsiyonel yıpranmış parçalar, her 'Variant Every' parçada bir kullanılır.")]
    [SerializeField] Sprite[] variantSprites;
    [SerializeField, Min(2)] int variantEvery = 4;
    [SerializeField] Sprite endSprite;                    // alt uç (opsiyonel)

    [Header("İp (esnemez)")]
    [SerializeField, Min(1)] int segmentCount = 10;
    [Tooltip("Parçaların üst üste binme payı (dünya birimi). 16 PPU'da 1 piksel = 0.0625.")]
    [SerializeField] float segmentOverlap = 0.0625f;
    [SerializeField] string sortingLayerName = "Default";
    [SerializeField] int sortingOrder = 0;
    [Tooltip("Tutulan noktanın altı (boştayken tüm ip) sallanma hızına göre bu kadar derece geride kalır. 0 = dümdüz.")]
    [SerializeField] float bendDegrees = 5f;
    [Tooltip("Trigger'ın genişliği.")]
    [SerializeField] float grabWidth = 0.8f;
    [SerializeField] float minGrabLength = 1.2f;          // pivota bundan yakın noktadan tutunulamaz
    [SerializeField, Range(-60f, 60f)] float startAngleDeg = 0f;

    [Header("Tutunma")]
    [SerializeField] float gripInset = 0.2f;              // el, oyuncu collider'ının tepesinden bu kadar aşağıda
    [Tooltip("Oyuncunun eli ipe en fazla bu kadar yakınken tutunur. Küçültürsen ipe daha yakından tutunulur.")]
    [SerializeField] float maxGrabDistance = 0.35f;
    [Tooltip("Açık: sadece havadayken (zıplarken/düşerken) tutunur. Kapalı: yerde ipin içine yürüyen de tutunur.")]
    [SerializeField] bool requireAirborne = true;
    [SerializeField] float regrabDelay = 0.4f;            // bıraktıktan sonra aynı ipe tekrar tutunma beklemesi
    [SerializeField] float minHoldTime = 0.15f;           // tutunduktan sonra bu süre atlama tuşu sayılmaz
    [SerializeField] float maxGrabAngularSpeed = 6f;      // rad/s, tutunurken oyuncunun hızından gelen sınır

    [Header("Sallanma")]
    [SerializeField] float gravityMultiplier = 1.5f;      // büyük = daha hızlı salınım
    [SerializeField] float swingDamping = 0.15f;          // oyuncu tutunurken sönümleme
    [SerializeField] float idleDamping = 1.2f;            // boştayken ip daha çabuk durur
    [SerializeField] float pumpAcceleration = 3f;         // rad/s², sağ/sol tuşu ile verilen ivme
    [SerializeField, Range(20f, 89f)] float maxAngleDeg = 80f;

    [Header("Duvar / Zemin Çarpışması (dağ içinde sallanma)")]
    [Tooltip("Açıksa tutunan oyuncu zemin/duvar collider'larının içinden geçemez; duvara çarpınca sallanma durur ve geri sekerek devam eder.")]
    [SerializeField] bool collideWithTerrain = true;
    [Tooltip("Hangi layer'lar sallanmayı engeller (dağın/zeminin layer'ı). Trigger collider'lar ve oyuncu her zaman yok sayılır.")]
    [SerializeField] LayerMask terrainMask = ~0;
    [Tooltip("Duvara çarpınca sallanma hızının ne kadarı ters yönde geri döner (0 = yapışır durur, 1 = tam seker).")]
    [SerializeField, Range(0f, 1f)] float wallBounce = 0.25f;
    [Tooltip("Çarpışma kontrolünde duvara bu kadar mesafe bırakılır.")]
    [SerializeField] float wallSkin = 0.02f;

    [Header("Bırakma")]
    [Tooltip("Eski Input Manager için atlama tuşu. Yeni Input System kullanıyorsan Space sabittir.")]
    [SerializeField] KeyCode jumpKey = KeyCode.Space;
    [SerializeField] float jumpOffUpSpeed = 7f;           // atlayarak bırakınca yukarı hız
    [SerializeField] float jumpOffBoost = 1f;             // sallanma hızı çarpanı
    [SerializeField] float releaseControlLock = 0.35f;    // bıraktıktan sonra bu süre hava kontrolü kapalı, momentum korunur
    [SerializeField] bool dropWithDown = true;            // aşağı tuşu: zıplamadan bırak

    [Header("Animator (oyuncunun Animator'ı)")]
    [Tooltip("Tutunurken atılan Trigger. Climb animasyonu loop olsa bile ilk karede dondurulur.")]
    [SerializeField] string climbTrigger = "Climb";
    [Tooltip("Tutunurken atılan Swing Trigger'ı. Animator'da varsa Swing animasyonu normal oynar (Climb tetiklenmez ve dondurulmaz). Boş bırakırsan ya da Animator'da yoksa eski Climb davranışı kullanılır.")]
    [SerializeField] string swingTrigger = "Swing";
    [Tooltip("Opsiyonel Bool: tutunurken true, bırakınca false (Climb'den çıkış geçişi için kullanışlı). Animator'da yoksa yok sayılır.")]
    [SerializeField] string ropeBoolParam = "OnRope";

    PlayerController player;
    Rigidbody2D playerRb;
    Collider2D playerCol;

    Transform swingT;          // dönen obje (bu obje)
    Transform pivotSpace;      // pivotun saklandığı uzay (parent, yoksa dünya)
    Vector3 pivotLocal;
    Quaternion restRot;
    BoxCollider2D grabTrigger;
    Transform anchorT;
    readonly List<SpriteRenderer> segments = new List<SpriteRenderer>();
    float length;
    float bend;                // yumuşatılmış bükülme (derece)

    float angle;               // radyan, 0 = dik aşağı, + = sağ
    float angVel;
    float effLen;              // oyuncunun tutunduğu noktanın pivota uzaklığı
    Vector2 gripOffset;        // oyuncu pivotundan eline (dünya ofseti)
    Vector2 snapOffset;        // tutunma anındaki mesafe, yumuşakça sıfırlanır
    bool attached;
    bool jumpRequested;
    float attachTime;
    float lastReleaseTime = -99f;

    Animator anim;
    readonly HashSet<string> animParams = new HashSet<string>();
    float prevAnimSpeed = 1f;
    Coroutine freezeRoutine;

    Vector2 Pivot => pivotSpace != null ? (Vector2)pivotSpace.TransformPoint(pivotLocal) : (Vector2)pivotLocal;

    Vector2 PointAt(float len)
    {
        return Pivot + new Vector2(Mathf.Sin(angle), -Mathf.Cos(angle)) * len;
    }

    // ---------------- Kurulum ----------------
    public Vector2 PivotPoint => Pivot;
    public Vector2 TipPoint => PointAt(length);
    public float AngularVelocity => angVel;

    public bool IsAttached => attached;
    public Vector2 GripPoint => PointAt(effLen);
    public float GripLength => effLen;
    // Script objeye eklenince trigger collider otomatik oluşturulur (boyutu oyun başında ayarlanır)
    void Reset()
    {
        BoxCollider2D box = GetComponent<BoxCollider2D>();
        if (box == null) box = gameObject.AddComponent<BoxCollider2D>();
        box.isTrigger = true;
    }

    void Start()
    {
        if (middleSprite == null)
        {
            Debug.LogError($"Rope ({name}): Middle Sprite atanmamış.", this);
            enabled = false;
            return;
        }

        swingT = transform;
        length = ComputeLength();

        // Eski tek parça ip sprite'ı kaldıysa gizlenir
        if (TryGetComponent(out SpriteRenderer old)) old.enabled = false;

        grabTrigger = GetComponent<BoxCollider2D>();
        if (grabTrigger == null) grabTrigger = gameObject.AddComponent<BoxCollider2D>();
        grabTrigger.isTrigger = true;
        grabTrigger.size = new Vector2(grabWidth, length);
        grabTrigger.offset = new Vector2(0f, -length * 0.5f);

        // Hareketli trigger'ın doğru çalışması için kinematic Rigidbody2D gerekir
        Rigidbody2D body = grabTrigger.attachedRigidbody;
        if (body == null) body = gameObject.AddComponent<Rigidbody2D>();
        if (body.bodyType == RigidbodyType2D.Dynamic) body.bodyType = RigidbodyType2D.Kinematic;
        body.sleepMode = RigidbodySleepMode2D.NeverSleep;

        pivotSpace = swingT.parent;
        pivotLocal = pivotSpace != null ? pivotSpace.InverseTransformPoint(swingT.position) : swingT.position;
        restRot = swingT.rotation;

        angle = startAngleDeg * Mathf.Deg2Rad;
        effLen = length;

        BuildSegments();
        ApplySwing();
    }

    float Spacing => Mathf.Max(0.01f, middleSprite.bounds.size.y - segmentOverlap);

    float ComputeLength()
    {
        float tail = endSprite != null ? endSprite.bounds.size.y : segmentOverlap;
        return Spacing * segmentCount + tail;
    }

    void BuildSegments()
    {
        int total = segmentCount + (endSprite != null ? 1 : 0);
        int variant = 0;

        for (int i = 0; i < total; i++)
        {
            Sprite sprite = middleSprite;
            if (i >= segmentCount) sprite = endSprite;
            else if (variantSprites != null && variantSprites.Length > 0 && (i + 1) % variantEvery == 0)
                sprite = variantSprites[variant++ % variantSprites.Length];

            // Üstteki parça alttakinin üzerine çizilir
            segments.Add(CreateRenderer($"Segment_{i + 1:00}", sprite, swingT, sortingOrder + total - i));
        }

        if (anchorSprite != null)
        {
            anchorT = CreateRenderer(name + "_Anchor", anchorSprite, swingT.parent, sortingOrder + total + 1).transform;
            anchorT.position = Pivot;
        }
    }

    SpriteRenderer CreateRenderer(string objName, Sprite sprite, Transform parent, int order)
    {
        var go = new GameObject(objName);
        go.layer = gameObject.layer;
        go.transform.SetParent(parent, false);

        var sr = go.AddComponent<SpriteRenderer>();
        sr.sprite = sprite;
        sr.sortingLayerName = sortingLayerName;
        sr.sortingOrder = order;
        return sr;
    }

    // Parçaları uç uca dizer. Tutulan noktaya kadar düz (el ipte kalsın), altı hafifçe geride kalır.
    void LayoutSegments()
    {
        float targetBend = -angVel * bendDegrees;
        bend = Mathf.Lerp(bend, targetBend, 1f - Mathf.Exp(-10f * Time.fixedDeltaTime));

        float straight = attached ? effLen : 0f;
        float spacing = Spacing;
        Vector3 joint = Vector3.zero;

        for (int i = 0; i < segments.Count; i++)
        {
            float f = Mathf.Clamp01((i * spacing - straight) / Mathf.Max(0.01f, length - straight));
            Quaternion rot = Quaternion.Euler(0f, 0f, bend * f);

            // Sprite'ın pivot ayarı ne olursa olsun üst orta noktası ekleme oturur
            Bounds b = segments[i].sprite.bounds;
            Transform t = segments[i].transform;
            t.localRotation = rot;
            t.localPosition = joint - rot * new Vector3(b.center.x, b.max.y, 0f);

            joint += rot * (Vector3.down * spacing);
        }
    }

    void OnEnable()
    {
        if (anchorT != null) anchorT.gameObject.SetActive(true);
    }

    // ---------------- Döngü ----------------

    void Update()
    {
        // Tuş her karede okunur, fizik adımında uygulanır (tuş kaçmasın)
        if (attached && JumpPressed()) jumpRequested = true;
    }

    bool JumpPressed()
    {
#if ENABLE_INPUT_SYSTEM
        var kb = UnityEngine.InputSystem.Keyboard.current;
        if (kb != null && kb.spaceKey.wasPressedThisFrame) return true;
#endif
#if ENABLE_LEGACY_INPUT_MANAGER
        if (Input.GetKeyDown(jumpKey)) return true;
#endif
        return false;
    }

    void FixedUpdate()
    {
        if (player == null) CachePlayer();

        if (player != null && attached)
        {
            UpdateAttached();
        }
        else
        {
            Step(length, idleDamping, 0f);      // boştayken ip kendi kendine sallanıp durur
            if (player != null) TryGrab();
        }

        ApplySwing();
    }

    void CachePlayer()
    {
        if (PlayerController.Instance == null) return;

        player = PlayerController.Instance;
        playerRb = player.GetComponent<Rigidbody2D>();
        playerCol = player.normalcollider;
    }

    // ---------------- Sarkaç ----------------

    void Step(float len, float damping, float pump)
    {
        float dt = Time.fixedDeltaTime;
        float g = Mathf.Abs(Physics2D.gravity.y) * gravityMultiplier;

        float alpha = -(g / len) * Mathf.Sin(angle) - damping * angVel + pump;
        angVel += alpha * dt;
        angle += angVel * dt;

        float max = maxAngleDeg * Mathf.Deg2Rad;
        if (Mathf.Abs(angle) > max)
        {
            angle = Mathf.Sign(angle) * max;
            angVel *= -0.3f;   // sınırda yumuşakça geri döner
        }
    }

    // Sert ip: obje sallanma noktası etrafında döner, boyu değişmez
    void ApplySwing()
    {
        swingT.rotation = Quaternion.Euler(0f, 0f, angle * Mathf.Rad2Deg) * restRot;
        swingT.position = Pivot;
        LayoutSegments();
    }

    // ---------------- Tutunma ----------------

    void TryGrab()
    {
        if (Time.time - lastReleaseTime < regrabDelay) return;
        if (!player.CanAct || player.IsOnRope || player.IsNetted) return;

        // Zıplayıp yukarı çıkarken zemin kontrolü henüz "havada" demese bile tutunabilir
        bool rising = playerRb.linearVelocity.y > 0.5f;
        if (requireAirborne && player.IsGrounded && !rising) return;

        // Karakter ipin trigger'ına girdi mi
        if (playerCol == null || !playerCol.enabled || !grabTrigger.IsTouching(playerCol)) return;

        Bounds b = playerCol.bounds;
        Vector2 grip = new Vector2(b.center.x, b.max.y - gripInset);

        float t = ClosestT(Pivot, PointAt(length), grip);
        float grabLen = Mathf.Clamp(t * length, minGrabLength, length);

        // El (grip) noktası ipe yeterince yakın değilse tutunma: trigger geniş olsa bile uzaktan yakalamasın
        if (Vector2.Distance(grip, PointAt(grabLen)) > maxGrabDistance) return;

        Attach(grabLen, b);
    }

    static float ClosestT(Vector2 a, Vector2 b, Vector2 p)
    {
        Vector2 ab = b - a;
        float denom = ab.sqrMagnitude;
        if (denom < 0.0001f) return 0f;
        return Mathf.Clamp01(Vector2.Dot(p - a, ab) / denom);
    }

    void Attach(float grabLen, Bounds playerBounds)
    {
        effLen = grabLen;
        gripOffset = new Vector2(0f, playerBounds.max.y - gripInset - playerRb.position.y);

        // Oyuncunun mevcut hızı sallanmaya dönüşür (koşarak zıplayıp tutunan daha çok sallanır)
        Vector2 v = playerRb.linearVelocity;
        Vector2 tangent = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle));
        angVel = Mathf.Clamp(Vector2.Dot(v, tangent) / effLen, -maxGrabAngularSpeed, maxGrabAngularSpeed);

        // Tutunma anındaki konum farkı yumuşakça kapanır, oyuncu zıplamasın
        Vector2 target = PointAt(effLen) - gripOffset;
        snapOffset = playerRb.position - target;

        attached = true;
        jumpRequested = false;
        attachTime = Time.time;

        player.AttachRope(this);
        StartClimbAnim();
    }

    void UpdateAttached()
    {
        // Dışarıdan müdahale (stun, boss kavraması, ağ): ip bırakılır
        if (player.IsStunned || player.IsExternallyControlled || player.IsNetted)
        {
            ForceRelease();
            return;
        }

        // Space: istenen anda ipten atla
        if (jumpRequested)
        {
            jumpRequested = false;
            if (Time.time - attachTime >= minHoldTime)
            {
                Release(true);
                return;
            }
        }

        Vector2 axis = player.InputAxis;

        if (dropWithDown && axis.y < -0.7f)
        {
            Release(false);
            return;
        }

        float prevAngle = angle;
        float prevAngVel = angVel;
        Vector2 prevSnap = snapOffset;

        Step(effLen, swingDamping, axis.x * pumpAcceleration);
        snapOffset = Vector2.Lerp(snapOffset, Vector2.zero, 1f - Mathf.Exp(-20f * Time.fixedDeltaTime));

        Vector2 desired = PointAt(effLen) - gripOffset + snapOffset;

        // Duvara/zemine çarpacaksa bu adım iptal edilir: ip ve oyuncu duvarın önünde kalır, geri seker
        if (collideWithTerrain && BlockedByTerrain(playerRb.position, desired))
        {
            angle = prevAngle;
            angVel = -prevAngVel * wallBounce;
            snapOffset = prevSnap;
            desired = playerRb.position;
        }

        playerRb.position = desired;
        playerRb.linearVelocity = Vector2.zero;

        // Sallanma yönüne bakar
        if (angVel > 0.3f) player.SetFacing(true);
        else if (angVel < -0.3f) player.SetFacing(false);
    }

    static readonly RaycastHit2D[] castHits = new RaycastHit2D[8];

    // Oyuncunun collider'ı from -> to hareketinde terrainMask'teki katı bir collider'a girer mi?
    bool BlockedByTerrain(Vector2 from, Vector2 to)
    {
        if (playerCol == null || !playerCol.enabled) return false;

        Vector2 delta = to - from;
        float dist = delta.magnitude;
        if (dist < 0.0001f) return false;
        Vector2 dir = delta / dist;

        var filter = new ContactFilter2D();
        filter.useTriggers = false;
        filter.SetLayerMask(terrainMask);

        int count = playerCol.Cast(dir, filter, castHits, dist + wallSkin);
        for (int i = 0; i < count; i++)
        {
            Collider2D c = castHits[i].collider;
            if (c == null || c.isTrigger) continue;
            if (c.GetComponentInParent<PlayerController>() != null) continue;

            // Zaten içindeysek / duvardan uzaklaşıyorsak engelleme (takılı kalmasın)
            if (Vector2.Dot(castHits[i].normal, dir) < -0.01f) return true;
        }
        return false;
    }

    // ---------------- Bırakma ----------------

    /// <summary>PlayerController kendi atlama girdisini işliyorsa, ipteyken o çağırabilir.</summary>
    public void JumpOff()
    {
        if (attached && Time.time - attachTime >= minHoldTime) Release(true);
    }

    /// <summary>Dışarıdan bırakma (stun, ışınlanma vb.), hız verilmez.</summary>
    public void ForceRelease()
    {
        if (attached) EndAttach();
    }

    void Release(bool jump)
    {
        // Sallanma hızı teğet yönünde oyuncuya aktarılır
        Vector2 tangent = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle));
        Vector2 v = tangent * (effLen * angVel * jumpOffBoost);
        if (jump) v.y += jumpOffUpSpeed;

        EndAttach();
        player.Launch(v, releaseControlLock);
    }

    void EndAttach()
    {
        attached = false;
        jumpRequested = false;
        lastReleaseTime = Time.time;

        StopClimbAnim();   // Animator hızı önce geri verilir, sonra oyuncu serbest kalır
        player.DetachRope();
    }

    void OnDisable()
    {
        if (attached && player != null) ForceRelease();
        if (anchorT != null) anchorT.gameObject.SetActive(false);
    }

    void OnDestroy()
    {
        if (anchorT != null) Destroy(anchorT.gameObject);

        if (attached && player != null)
        {
            StopClimbAnim();
            player.DetachRope();
        }
    }

    // ---------------- Climb animasyonu (ilk karede dondurulur) ----------------

    void StartClimbAnim()
    {
        // Animator'da Swing trigger'ı varsa animasyonu PlayerController.AttachRope/DetachRope yönetir
        if (player != null && player.HasSwingAnim) return;

        anim = player != null ? player.anim : null;
        if (anim == null || anim.runtimeAnimatorController == null) return;

        animParams.Clear();
        foreach (var p in anim.parameters) animParams.Add(p.name);

        prevAnimSpeed = anim.speed > 0.01f ? anim.speed : 1f;

        if (HasParam(ropeBoolParam)) anim.SetBool(ropeBoolParam, true);

        // Swing trigger'ı varsa tutunurken o tetiklenir; Swing animasyonu dondurulmadan normal oynar
        if (HasParam(swingTrigger))
        {
            anim.ResetTrigger(swingTrigger);
            anim.SetTrigger(swingTrigger);
            return;
        }

        if (HasParam(climbTrigger))
        {
            anim.ResetTrigger(climbTrigger);
            anim.SetTrigger(climbTrigger);
            freezeRoutine = StartCoroutine(FreezeClimbFrame());
        }
    }

    // Trigger geçişi başlayıp bitene kadar bekler, Climb state'inin ilk karesine alıp animasyonu durdurur
    IEnumerator FreezeClimbFrame()
    {
        int before = anim.GetCurrentAnimatorStateInfo(0).fullPathHash;

        // 1) Geçişin başlamasını bekle
        float t = 0f;
        while (attached && t < 0.5f && !anim.IsInTransition(0) && anim.GetCurrentAnimatorStateInfo(0).fullPathHash == before)
        {
            t += Time.deltaTime;
            yield return null;
        }

        // 2) Geçişin bitmesini bekle
        t = 0f;
        while (attached && t < 1f && anim.IsInTransition(0))
        {
            t += Time.deltaTime;
            yield return null;
        }

        freezeRoutine = null;
        if (!attached || anim == null) yield break;

        // 3) Climb state'inin ilk karesine al ve dondur (loop açık olsa da oynamaz)
        anim.Play(anim.GetCurrentAnimatorStateInfo(0).fullPathHash, 0, 0f);
        anim.Update(0f);
        anim.speed = 0f;
    }

    void StopClimbAnim()
    {
        if (freezeRoutine != null)
        {
            StopCoroutine(freezeRoutine);
            freezeRoutine = null;
        }

        if (anim == null) return;

        anim.speed = prevAnimSpeed;
        if (HasParam(swingTrigger)) anim.ResetTrigger(swingTrigger);   // bekleyen tetik, bıraktıktan sonra tekrar oynamasın
        if (HasParam(ropeBoolParam)) anim.SetBool(ropeBoolParam, false);
    }

    bool HasParam(string name)
    {
        return !string.IsNullOrEmpty(name) && animParams.Contains(name);
    }

    // ---------------- Gizmos ----------------

    void OnDrawGizmos()
    {
        bool playing = Application.isPlaying && swingT != null;
        if (!playing && middleSprite == null) return;

        Vector3 pivot = playing ? (Vector3)Pivot : transform.position;
        float len = playing ? length : ComputeLength();

        Gizmos.color = Color.yellow;
        Gizmos.DrawWireSphere(pivot, 0.15f);                       // sallanma noktası
        Gizmos.DrawLine(pivot, pivot + Vector3.down * len);        // ip ekseni
    }
}