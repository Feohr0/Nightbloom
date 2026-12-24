using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.VFX;

/// <summary>Parry yiyince sersemleyecek düşman/boss script'leri bunu uygular.</summary>
public interface IParryable
{
    void OnParried(float stunDuration);
}

public class PlayerCombat : MonoBehaviour
{
    PlayerController controller;
    Inventory inv;
    [SerializeField] Animator animator;
    public float attackRange = 1.5f; // Varsayılan menzil (Inspector'dan da görülebilir)
    [SerializeField] LayerMask enemyLayer;
    MeshFilter meshFilter;

    [Header("VFX (VFXManager ile oynatılır)")]
    [SerializeField] GameObject swingVfx;   // silahın VFXclip alanından otomatik atanır, boşsa buradaki kullanılır
    GameObject defaultSwingVfx;
    [SerializeField] GameObject hitVfx;     // vurulan her düşmanın üzerinde
    [Tooltip("VFX'in, referans sprite'ın (karakter/düşman) sorting order'ının kaç üstünde çizileceği.")]
    [SerializeField] int vfxSortingOffset = 1;
    [Tooltip("Swing VFX'i karakterin baktığı yönde, karakterden en az bu kadar ileride çıkar (silah ucu daha yakınsa buraya çekilir).")]
    [SerializeField] float vfxMinForward = 0.5f;

    [Header("Can Barı (can PlayerController'da tutulur, bar buradan güncellenir)")]
    [Tooltip("Canvas'taki bar Image'ı. Source Image atanmış olmalı.")]
    [SerializeField] Image healthFill;
    [Tooltip("Barın dolma/boşalma hızı (saniyede 0-1). 0 = anında.")]
    [SerializeField] float healthSmoothSpeed = 2f;
    [Tooltip("Oyuncunun en yüksek can değeri (bar = can / bu değer). 0 bırakılırsa oyun başında görülen en yüksek can değeri maksimum kabul edilir.")]
    [SerializeField] float maxHealth = 0f;
    float knownMaxHealth;

    [Header("Ses")]
    [SerializeField] AudioSource audioSource;
    [SerializeField, Range(0f, 1f)] float sfxVolume = 1f;
    [SerializeField] AudioClip swingClip;
    [SerializeField] AudioClip hitClip;
    [SerializeField] AudioClip hurtClip;
    [SerializeField] AudioClip deathClip;
    [SerializeField] string dieTrigger = "Die";
    float lastHp = -1f;
    bool isDead;
    bool hasDieParam;
    [Tooltip("Ölümde hareketin kilitli kalacağı süre (sn). Yeniden doğma sahneyi yenilediği için uzun olması sorun değil.")]
    [SerializeField] float deathStunDuration = 10f;

    float shownHealth = 1f;

    [Header("Saldırı Hızı (silahın attackSpeed değeri = iki saldırı arası saniye)")]
    [SerializeField, Range(0.5f, 3f)] float attackTempo = 1f;
    [Header("Saldırı Animasyonu (süre = kare sayısı / kare hızı, hasar da bu sürenin sonunda verilir)")]
    [Tooltip("Saldırı kliplerinin saniyedeki kare sayısı (Animation penceresindeki Samples değeri).")]
    [SerializeField] float animFrameRate = 24f;
    [Tooltip("AttackIndex = 0 (Sword) animasyonunun kare sayısı.")]
    [SerializeField] int attackIndex0Frames = 7;
    [Tooltip("AttackIndex = 1 (THSword, Axe) animasyonunun kare sayısı.")]
    [SerializeField] int attackIndex1Frames = 18;
    [Tooltip("Hasar/VFX, saldırı state'i bu oranda ilerleyince verilir (0 = başlangıç, 1 = animasyonun son karesi).")]
    [SerializeField, Range(0f, 1f)] float hitNormalizedTime = 1f;
    [Tooltip("Swing VFX'i saldırı animasyonu bu oranda ilerleyince çıkar (0 = animasyonla aynı anda başlar).")]
    [SerializeField, Range(0f, 1f)] float swingVfxNormalizedTime = 0f;
    const string AttackTrigger = "isAttacking";
    bool hasAttackTrigger;
    [Tooltip("Animator'daki Float parametresi. Saldırı state'lerinde Speed > Multiplier olarak seçilmeli.")]
    [SerializeField] string attackSpeedParam = "AttackSpeed";
    [Tooltip("AttackIndex = 2 (Spear) animasyonunun kare sayısı.")]
    [SerializeField] int attackIndex2Frames = 12;
    float nextAttackTime;
    bool hasAttackSpeedParam;

    [Header("Parry (süreler saniye)")]
    [Tooltip("Tuşa basıldıktan sonra korumanın başlamasına kadar geçen süre.")]
    [SerializeField] float parryStartup = 0.05f;
    [Tooltip("Hasarın parry'lendiği süre.")]
    [SerializeField] float parryWindow = 0.25f;
    [Tooltip("Iskalanan parry sonrası açık kalınan süre.")]
    [SerializeField] float parryRecovery = 0.2f;
    [SerializeField] float parryCooldown = 0.6f;
    [Tooltip("Başarılı parry sonrası hasar alınmayan süre.")]
    [SerializeField] float parrySuccessProtection = 0.3f;
    [Tooltip("Başarılı parry'de öndeki düşmanların sersemletildiği yarıçap ve süre.")]
    [SerializeField] float parryStunRadius = 2f;
    [SerializeField] float parryStunDuration = 1f;
    [SerializeField] GameObject parryVfx;
    [SerializeField] AudioClip parryClip;
    [SerializeField] AudioClip parrySuccessClip;

    const string ParryTrigger = "Parry";              // Trigger
    const string ParrySuccessTrigger = "ParrySuccess"; // Trigger
    const string ParryingBool = "Parrying";            // Bool
    bool hasParryTrigger, hasParrySuccessTrigger, hasParryingBool;

    bool isParrying;
    bool parrySucceeded;
    float parryActiveFrom, parryActiveUntil, parryEndTime, nextParryTime, protectedUntil;

    public bool IsParrying => isParrying;
    /// <summary>Parry sürüyor ve henüz başarılı olmadı: hareket, zıplama, roll ve saldırı kilitli.</summary>
    public bool IsParryLocked => isParrying && !parrySucceeded;
    int defaultStateHash;

    // PlayerController saldırı animasyonu/sesi başlatmadan önce buna bakar
    public bool CanAttack => Time.time >= nextAttackTime;

    private void Awake()
    {
        controller = GetComponent<PlayerController>();
        inv = GetComponent<Inventory>();
        defaultSwingVfx = swingVfx;

        if (audioSource == null) audioSource = GetComponent<AudioSource>();
        if (audioSource == null) audioSource = gameObject.AddComponent<AudioSource>();
        audioSource.playOnAwake = false;
    }

    private void Start()
    {
        if (healthFill != null)
        {
            healthFill.type = Image.Type.Filled;
            healthFill.fillMethod = Image.FillMethod.Horizontal;
        }
        RefreshHealthBar();

        if (animator != null)
        {
            foreach (var p in animator.parameters)
            {
                if (p.name == attackSpeedParam && p.type == AnimatorControllerParameterType.Float)
                    hasAttackSpeedParam = true;
                if (p.name == dieTrigger && p.type == AnimatorControllerParameterType.Trigger)
                    hasDieParam = true;
                if (p.name == AttackTrigger && p.type == AnimatorControllerParameterType.Trigger)
                    hasAttackTrigger = true;
                if (p.name == ParryTrigger && p.type == AnimatorControllerParameterType.Trigger)
                    hasParryTrigger = true;
                if (p.name == ParrySuccessTrigger && p.type == AnimatorControllerParameterType.Trigger)
                    hasParrySuccessTrigger = true;
                if (p.name == ParryingBool && p.type == AnimatorControllerParameterType.Bool)
                    hasParryingBool = true;
            }

            // Başlangıç (Idle) state'i; ışınlanmada yarım kalan saldırı animasyonundan buraya dönülür
            animator.Update(0f);
            defaultStateHash = animator.GetCurrentAnimatorStateInfo(0).fullPathHash;
        }
    }

    /// <summary>
    /// Oyuncu başka adaya ışınlanınca çağrılır (IslandManager). Yarım kalan saldırıyı, bekleme süresini ve
    /// animasyon tetikleyicisini sıfırlar; saldırı animasyonunda takılı kalan Animator başlangıç state'ine döner.
    /// </summary>
    public void ResetCombatState()
    {
        StopAllCoroutines();   // yarıda kalan HitRoutine yeni adada hasar vermesin
        nextAttackTime = 0f;
        CancelParry();
        nextParryTime = 0f;
        protectedUntil = 0f;

        if (animator == null) return;

        if (hasAttackTrigger) animator.ResetTrigger(AttackTrigger);
        if (defaultStateHash != 0 && !isDead) animator.Play(defaultStateHash, 0, 0f);
    }

    private void Update()
    {
        CheckHealth();
        UpdateHealthBar(false);

        if (isParrying && Time.time >= parryEndTime) CancelParry();
    }

    public void StartParry()
    {
        if (isDead || isParrying || Time.time < nextParryTime || !CanAttack) return;
        if (inv.equippedWeapon == null || inv.equippedWeapon.Weapon == null) return;

        isParrying = true;
        parrySucceeded = false;
        parryActiveFrom = Time.time + parryStartup;
        parryActiveUntil = parryActiveFrom + parryWindow;
        parryEndTime = parryActiveUntil + parryRecovery;
        nextParryTime = Time.time + parryCooldown;

        if (animator != null)
        {
            SetWeaponAttackIndex();   // silaha göre farklı parry animasyonu seçilebilsin
            if (hasParryingBool) animator.SetBool(ParryingBool, true);
            if (hasParryTrigger) animator.SetTrigger(ParryTrigger);
        }
        PlaySound(parryClip);
    }

    public void CancelParry()
    {
        isParrying = false;
        parrySucceeded = false;

        if (animator == null) return;
        if (hasParryingBool) animator.SetBool(ParryingBool, false);
        if (hasParryTrigger) animator.ResetTrigger(ParryTrigger);
    }

    /// <summary>PlayerController.TakeDamage çağırır. true dönerse hasar uygulanmaz.</summary>
    public bool TryBlockDamage()
    {
        if (isDead) return false;
        if (Time.time < protectedUntil) return true;
        if (!isParrying || Time.time < parryActiveFrom || Time.time > parryActiveUntil) return false;

        OnParrySuccess();
        return true;
    }

    void OnParrySuccess()
    {
        parrySucceeded = true;
        protectedUntil = Time.time + parrySuccessProtection;
        parryEndTime = protectedUntil;
        nextParryTime = Time.time;
        nextAttackTime = 0f;   // hemen karşı saldırı yapılabilsin

        if (animator != null && hasParrySuccessTrigger) animator.SetTrigger(ParrySuccessTrigger);
        PlaySound(parrySuccessClip);

        float dirX = controller != null ? controller.FacingDirection.x : 1f;
        if (parryVfx != null)
        {
            Vector3 pos = transform.position + new Vector3(dirX * vfxMinForward, 0f, 0f);
            SortInFront(VFXManager.Play(parryVfx, pos, dirX), GetPlayerSprite());
        }

        var stunned = new HashSet<IParryable>();
        foreach (Collider2D enemy in Physics2D.OverlapCircleAll(transform.position, parryStunRadius, enemyLayer))
        {
            IParryable target = enemy.GetComponentInParent<IParryable>();
            if (target != null && IsInFront(enemy.bounds.center, dirX) && stunned.Add(target))
                target.OnParried(parryStunDuration);
        }
    }

    void SetWeaponAttackIndex()
    {
        switch (inv.equippedWeapon.Weapon.type)
        {
            case Weapon.WeaponTypes.Sword:
                animator.SetInteger("AttackIndex", 0);
                break;
            case Weapon.WeaponTypes.THSword:
            case Weapon.WeaponTypes.Axe:
                animator.SetInteger("AttackIndex", 1);
                break;
            case Weapon.WeaponTypes.Spear:
                animator.SetInteger("AttackIndex", 2);
                break;
        }
    }

    // Can PlayerController'da tutulduğu için hasar ve ölüm, candaki değişimden anlaşılır
    void CheckHealth()
    {
        if (controller == null) return;

        float current = controller.playerHp;

        if (current <= 0f && lastHp > 0f) Die();
        else if (current > 0f)
        {
            isDead = false;
            if (current < lastHp) PlaySound(hurtClip);
        }

        lastHp = current;
    }

    void Die()
    {
        isDead = true;
        CancelParry();

        if (animator != null && hasDieParam)
        {
            animator.ResetTrigger("isAttacking");
            animator.SetTrigger(dieTrigger);
        }

        PlayDeathSound();

        // Ölünce hareket/zıplama durur. Sahne yeniden yüklenip oyuncu yok edilene kadar sürsün diye uzun tutulur.
        if (controller != null) controller.ApplyStun(deathStunDuration);

        // IslandManager respawnDelay (1 sn) kadar bekler, ekranı karartır ve son kayıttan yeniden başlatır
        if (IslandManager.Instance != null) IslandManager.Instance.RespawnFromSave();
        else Debug.LogWarning("PlayerCombat: Sahnede IslandManager yok, oyuncu yeniden doğurulamadı.", this);
    }

    public void RefreshHealthBar()
    {
        UpdateHealthBar(true);
    }

    // Can barının da kullandığı en yüksek can: Inspector'daki Max Health, 0 ise görülen en yüksek can
    public float MaxHealth => maxHealth > 0f ? maxHealth : knownMaxHealth;

    /// <summary>Oyuncunun canını tam doldurur (her seviye başında IslandManager çağırır).</summary>
    public void RestoreFullHealth()
    {
        if (controller == null) return;

        float max = MaxHealth;
        if (max > controller.playerHp) controller.playerHp = max;

        RefreshHealthBar();
    }

    // Can 0-1 aralığında olmadığı için barın dolum oranı (0-1) can / maksimum can olarak hesaplanır
    float HealthPercent()
    {
        float current = controller.playerHp;

        // Maksimum elle girilmediyse görülen en yüksek can değeri maksimum sayılır
        if (current > knownMaxHealth) knownMaxHealth = current;
        float max = maxHealth > 0f ? maxHealth : knownMaxHealth;

        return max > 0f ? Mathf.Clamp01(current / max) : 0f;
    }

    void UpdateHealthBar(bool instant)
    {
        if (healthFill == null || controller == null) return;

        float target = HealthPercent();
        shownHealth = (instant || healthSmoothSpeed <= 0f)
            ? target
            : Mathf.MoveTowards(shownHealth, target, healthSmoothSpeed * Time.unscaledDeltaTime);

        healthFill.fillAmount = shownHealth;
    }

    public void CalculateRange(GameObject equippedWeapon)
    {
        // Alt objelerde olma ihtimaline karşı GetComponentInChildren kullanıldı
        meshFilter = equippedWeapon.GetComponent<MeshFilter>();
        if (meshFilter != null && meshFilter.sharedMesh != null)
        {
            Vector3 boundsSize = meshFilter.sharedMesh.bounds.size;
            float rawLength = Mathf.Max(boundsSize.x, boundsSize.y, boundsSize.z);
            float maxScale = Mathf.Max(meshFilter.transform.lossyScale.x, meshFilter.transform.lossyScale.y, meshFilter.transform.lossyScale.z);
            attackRange = rawLength * maxScale;
            Debug.Log("Yeni Otomatik Menzil Hesaplandı: " + attackRange);
        }
        else
        {
            Debug.LogWarning("Silah üzerinde MeshFilter bulunamadı! Varsayılan attackRange kullanılıyor: " + attackRange);
        }
    }

    public void PerformAttack()
    {
        Debug.Log("PerformAttack çağrıldı");
        if (inv.equippedWeapon == null || inv.equippedWeapon.Weapon == null || inv.usedWeapon == null)
        {
            Debug.LogWarning($"PlayerCombat: Saldırı iptal, silah yok (equippedWeapon:{inv.equippedWeapon != null}, usedWeapon:{inv.usedWeapon != null}).", this);
            return;
        }

        // Silahın bekleme süresi dolmadan yeni saldırı yapılmaz
        if (isDead)
        {
            Debug.Log("PlayerCombat: Saldırı iptal, oyuncu ölü işaretli (isDead).", this);
            return;
        }
        if (!CanAttack || IsParryLocked) return;
        CancelParry();   // başarılı parry'den karşı saldırıya geçiş
        float cooldown = inv.equippedWeapon.Weapon.attackSpeed / attackTempo;
        nextAttackTime = Time.time + cooldown;

        SetWeaponAttackIndex();

        // Animasyon süresi, silahın AttackIndex'ine göre kare sayısından hesaplanır (0 → Sword, 1 → THSword/Axe, 2 → Spear)
        int attackIndex = animator.GetInteger("AttackIndex");
        int frames = attackIndex == 0 ? attackIndex0Frames : attackIndex == 2 ? attackIndex2Frames : attackIndex1Frames;
        float animLength = frames / Mathf.Max(1f, animFrameRate);

        float animMult = 1f;
        if (hasAttackSpeedParam)
        {
            if (cooldown > 0f) animMult = Mathf.Max(1f, animLength / cooldown);
            animator.SetFloat(attackSpeedParam, animMult);
        }

        // Saldırı state'ine geçişi yakalayabilmek için tetiklemeden önceki state saklanır
        int prevStateHash = animator.GetCurrentAnimatorStateInfo(0).fullPathHash;

        animator.SetTrigger("isAttacking");
        PlaySound(swingClip);

        swingVfx = WeaponVfx(inv.equippedWeapon.Weapon.VFXclip);

        // Hasar animasyonun bittiği anda verilir. Süre, Animator'daki gerçek ilerlemeden okunur;
        // hesaplanan süre (kare sayısı / kare hızı) yalnızca yedek olarak kullanılır.
        StartCoroutine(HitRoutine(animLength / animMult, prevStateHash, inv.equippedWeapon.Weapon.attackDamage));
    }

    // Silahın ucu: mesh'in en uzun ekseninin, tutma noktasından (silah pivotu) uzak olan ucu
    Vector3 GetWeaponTip(float dirX)
    {
        if (Mathf.Approximately(dirX, 0f)) dirX = 1f;

        Transform weapon = inv.usedWeapon.transform;
        MeshFilter mf = weapon.GetComponentInChildren<MeshFilter>();
        if (mf == null) mf = meshFilter;

        Vector3 tip;
        if (mf == null || mf.sharedMesh == null)
        {
            tip = weapon.position + new Vector3(dirX, 0f, 0f) * attackRange;
        }
        else
        {
            Bounds b = mf.sharedMesh.bounds;
            Vector3 ext = b.extents;
            int axis = (ext.x >= ext.y && ext.x >= ext.z) ? 0 : (ext.y >= ext.z ? 1 : 2);

            Vector3 half = Vector3.zero;
            half[axis] = ext[axis];

            Vector3 endA = mf.transform.TransformPoint(b.center + half);
            Vector3 endB = mf.transform.TransformPoint(b.center - half);
            Vector3 grip = weapon.position;

            // Önce tutma noktasından uzak olan uç denenir; pivot silahın ortasındaysa iki uç eşit uzaklıkta
            // olur ve yanlış (arkadaki) uç seçilebilir, bu yüzden bakılan yönde önde olan uç tercih edilir.
            bool aFarther = (endA - grip).sqrMagnitude >= (endB - grip).sqrMagnitude;
            Vector3 far = aFarther ? endA : endB;
            Vector3 near = aFarther ? endB : endA;
            tip = IsInFront(far, dirX) || !IsInFront(near, dirX) ? far : near;
        }

        // Hâlâ karakterin arkasında kalıyorsa (silah dikey/geride tutuluyorsa) X, karakterin önüne yansıtılır;
        // her durumda karakterden en az vfxMinForward kadar ileride çıkar
        float forward = (tip.x - transform.position.x) * dirX;
        tip.x = transform.position.x + dirX * Mathf.Max(Mathf.Abs(forward), vfxMinForward);

        tip.z = transform.position.z; // 2D kamerada efekt kesilmesin
        return tip;
    }

    // Nokta, karakterin baktığı yönde (önünde) mi?
    bool IsInFront(Vector3 point, float dirX)
    {
        return (point.x - transform.position.x) * dirX > 0f;
    }

    // VFX'i referans sprite'ın (karakter ya da vurulan düşman) önünde çizdirir
    void SortInFront(PooledVFX vfx, SpriteRenderer reference)
    {
        if (vfx == null || reference == null) return;
        vfx.SetSorting(reference.sortingLayerID, reference.sortingOrder + vfxSortingOffset);
    }

    // Karakterde birden fazla sprite varsa en üstte çizileni referans alır
    SpriteRenderer GetPlayerSprite()
    {
        SpriteRenderer best = null;
        foreach (SpriteRenderer sr in GetComponentsInChildren<SpriteRenderer>())
        {
            if (best == null || sr.sortingOrder > best.sortingOrder) best = sr;
        }
        return best;
    }

    // Swing efekti silahın ucunda ve karakterin önünde çıkar
    void PlaySwingVfx()
    {
        if (inv.usedWeapon == null) return;

        if (swingVfx == null)
        {
            Debug.LogWarning("PlayerCombat: Swing VFX yok (silahın VFXclip alanı da, buradaki Swing Vfx alanı da boş).", this);
            return;
        }

        float dirX = controller != null ? controller.FacingDirection.x : 1f;
        PooledVFX swing = VFXManager.Play(swingVfx, GetWeaponTip(dirX), dirX);
        SortInFront(swing, GetPlayerSprite());
    }

    // VFX ve hasar, saldırı animasyonunun gerçek ilerlemesine göre verilir:
    // Animator'un saldırıya geçtiği an animasyonun başlangıcıdır, hasar hitNormalizedTime'da olur.
    IEnumerator HitRoutine(float fallbackLength, int prevStateHash, float damage)
    {
        float vfxAt = Mathf.Min(swingVfxNormalizedTime, hitNormalizedTime);
        bool vfxPlayed = false;
        bool entered = false;
        int attackHash = 0;
        float waited = 0f;
        float startedAt = 0f;

        while (waited < 5f)
        {
            // Animasyonun ilerlemesi (0-1). Henüz başlamadıysa -1
            float progress = -1f;

            if (animator == null)
            {
                progress = waited / Mathf.Max(0.01f, fallbackLength);
            }
            else
            {
                bool inTransition = animator.IsInTransition(0);
                AnimatorStateInfo cur = animator.GetCurrentAnimatorStateInfo(0);
                AnimatorStateInfo next = animator.GetNextAnimatorStateInfo(0);   // geçiş sürerken hedef state

                if (!entered)
                {
                    // Trigger tüketildiyse Animator saldırıya geçişi başlatmıştır (Has Exit Time varsa tetik, geçiş başlayana kadar bekler).
                    // Saldırı state'i ancak kesin olarak anlaşılınca (geçişin hedefi ya da yeni state) kaydedilir;
                    // yoksa Idle gibi önceki state saldırı sanılır ve hasar animasyonun başında verilir.
                    bool consumed = !hasAttackTrigger || !animator.GetBool(AttackTrigger);

                    if (consumed)
                    {
                        if (inTransition)
                        {
                            attackHash = next.fullPathHash;
                            entered = true;
                        }
                        else if (cur.fullPathHash != prevStateHash || waited >= 0.1f)
                        {
                            attackHash = cur.fullPathHash;
                            entered = true;
                        }

                        if (entered) startedAt = waited;
                    }

                    if (!entered && waited >= 1.5f)
                    {
                        progress = 1f;   // animasyon hiç başlamadı: beklemeyi bırak
                    }
                }

                if (entered)
                {
                    if (inTransition && next.fullPathHash == attackHash) progress = 0f;       // saldırıya geçiş sürüyor
                    else if (cur.fullPathHash == attackHash) progress = cur.normalizedTime;   // saldırı state'i oynuyor
                    else progress = 1f;                                                       // saldırıdan çıkıldı
                }
            }

            if (progress >= 0f)
            {
                if (!vfxPlayed && progress >= vfxAt)
                {
                    vfxPlayed = true;
                    if (!isDead) PlaySwingVfx();
                }

                if (progress >= hitNormalizedTime) break;
            }

            waited += Time.deltaTime;
            yield return null;
        }

        Debug.Log($"Animasyon {startedAt:F3} sn sonra başladı, hasar {waited:F3} sn sonra verildi (kare hesabı: {fallbackLength:F3} sn)");

        if (isDead || inv.usedWeapon == null) yield break;
        if (!vfxPlayed) PlaySwingVfx();

        Vector3 origin = inv.usedWeapon.transform.position;
        float dirX = controller != null ? controller.FacingDirection.x : 1f;

        Collider2D[] hitEnemies = Physics2D.OverlapCircleAll(origin, attackRange, enemyLayer);

        // Bir düşmanın birden fazla collider'ı varsa tek seferde tek hasar alsın
        var damaged = new HashSet<object>();

        foreach (Collider2D enemy in hitEnemies)
        {
            // Yeni düşmanlar IDamageable üzerinden, eski EnemyController geçiş için ayrıca desteklenir
            IDamageable target = enemy.GetComponentInParent<IDamageable>();

            if (target != null)
            {
                if (!damaged.Add(target)) continue;
                target.TakeDamage(damage);
            }
            else if (enemy.TryGetComponent<EnemyController>(out EnemyController enemCont))
            {
                if (!damaged.Add(enemCont)) continue;
                enemCont.TakeDamage(damage);
            }
            else
            {
                continue;
            }

            // Hit efekti düşmanın sprite'ının önünde çizilir (düşmanda sprite yoksa karakterinkine göre)
            PooledVFX hit = VFXManager.Play(hitVfx, enemy.ClosestPoint(origin), dirX);
            SpriteRenderer enemySprite = enemy.GetComponentInParent<SpriteRenderer>();
            if (enemySprite == null) enemySprite = enemy.GetComponentInChildren<SpriteRenderer>();
            SortInFront(hit, enemySprite != null ? enemySprite : GetPlayerSprite());
            Debug.Log("Enemy hit! " + damage);
        }

        // Birden fazla düşmana vurulsa da ses bir kez çalar
        if (damaged.Count > 0) PlaySound(hitClip);
    }

    void PlaySound(AudioClip clip)
    {
        if (clip != null && audioSource != null) audioSource.PlayOneShot(clip, sfxVolume);
    }

    // Obje yok edilse ya da kapatılsa da ses yarıda kesilmesin diye ayrı bir objede çalar
    void PlayDeathSound()
    {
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

    // VFXclip prefab (GameObject) ya da component (ör. ParticleSystem) olabilir
    GameObject WeaponVfx(Object vfx)
    {
        if (vfx == null) return defaultSwingVfx;
        if (vfx is GameObject go) return go;
        if (vfx is Component c) return c.gameObject;

        Debug.LogWarning($"VFXclip prefab değil, tipi: {vfx.GetType().Name}", this);
        return defaultSwingVfx;
    }

    private void OnDrawGizmos()
    {
        if (inv != null && inv.equippedWeapon != null && inv.usedWeapon != null && attackRange > 0)
        {
            Gizmos.color = Color.red;
            Gizmos.DrawWireSphere(inv.usedWeapon.transform.position, attackRange);
        }
    }
}