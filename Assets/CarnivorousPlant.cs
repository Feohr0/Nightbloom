using System.Collections;
using UnityEngine;

// Yerinde duran etçil bitki: üstüne basan oyuncuyu havaya fırlatır ve tek seferde öldürür
public class CarnivorousPlant : MonoBehaviour, IDamageable
{
    [Header("Tuzak")]
    [Tooltip("Bitkinin ağzının üstündeki collider (Is Trigger açık).")]
    [SerializeField] Collider2D topTrigger;
    [SerializeField] Vector2 launchForce = new Vector2(0f, 18f);
    [Tooltip("Fırlatıldıktan kaç saniye sonra ölsün (havaya uçuş görünsün diye).")]
    [SerializeField] float killDelay = 0.35f;
    [SerializeField] float killDamage = 99999f;
    [Tooltip("Tuzağın yeniden kurulma süresi.")]
    [SerializeField] float resetTime = 2f;

    [Header("Can")]
    [SerializeField] bool canBeKilled = true;
    [SerializeField] float maxHp = 40f;
    [SerializeField] float destroyDelay = 0.8f;

    [Header("Animator")]
    [SerializeField] Animator animator;
    [SerializeField] string biteTrigger = "Bite";
    [SerializeField] string damageTrigger = "Damage";
    [SerializeField] string dieTrigger = "Die";

    [Header("Ses")]
    [SerializeField] AudioSource audioSource;
    [SerializeField, Range(0f, 1f)] float sfxVolume = 1f;
    [SerializeField] AudioClip biteClip;
    [SerializeField] AudioClip hurtClip;
    [SerializeField] AudioClip deathClip;

    float hp;
    bool isDead;
    bool busy;

    void Awake()
    {
        hp = maxHp;
        if (animator == null) animator = GetComponentInChildren<Animator>();

        if (audioSource == null) audioSource = GetComponent<AudioSource>();
        if (audioSource == null) audioSource = gameObject.AddComponent<AudioSource>();
        audioSource.playOnAwake = false;

        if (topTrigger == null)
            Debug.LogWarning($"{name}: Top Trigger atanmamış, tuzak çalışmaz.", this);
    }

    void FixedUpdate()
    {
        if (isDead || busy || topTrigger == null || !topTrigger.enabled) return;

        PlayerController player = PlayerController.Instance;
        if (player == null) return;

        Collider2D body = player.normalcollider;
        if (body == null || !body.enabled || !body.gameObject.activeInHierarchy) return;

        ColliderDistance2D gap = Physics2D.Distance(topTrigger, body);
        if (!gap.isValid || gap.distance > 0.05f) return;

        // Yandan değmek sayılmaz: oyuncunun ayağı collider'ın alt kenarından yukarıda olmalı
        if (body.bounds.min.y < topTrigger.bounds.min.y - 0.15f) return;

        StartCoroutine(BiteRoutine(player));
    }

    IEnumerator BiteRoutine(PlayerController player)
    {
        busy = true;

        SetTrigger(biteTrigger);
        PlaySound(biteClip);
        player.Launch(launchForce, killDelay);

        yield return new WaitForSeconds(killDelay);
        if (player != null) player.TakeDamage(killDamage);

        yield return new WaitForSeconds(resetTime);
        busy = false;
    }

    public void TakeDamage(float amount)
    {
        if (isDead || !canBeKilled) return;

        hp -= amount;
        if (hp <= 0f)
        {
            Die();
            return;
        }

        SetTrigger(damageTrigger);
        PlaySound(hurtClip);
    }

    void Die()
    {
        isDead = true;

        foreach (Collider2D c in GetComponentsInChildren<Collider2D>()) c.enabled = false;

        if (HasTrigger(biteTrigger)) animator.ResetTrigger(biteTrigger);
        if (HasTrigger(damageTrigger)) animator.ResetTrigger(damageTrigger);
        SetTrigger(dieTrigger);

        // Obje yok edilse de ses yarıda kesilmesin
        if (deathClip != null) AudioSource.PlayClipAtPoint(deathClip, transform.position, sfxVolume);

        // Oyuncu havadayken bitki ölürse öldürme işlemi yarıda kalmasın
        Destroy(gameObject, Mathf.Max(destroyDelay, killDelay + 0.1f));
    }

    void PlaySound(AudioClip clip)
    {
        if (clip != null && audioSource != null) audioSource.PlayOneShot(clip, sfxVolume);
    }

    bool HasTrigger(string triggerName)
    {
        if (animator == null || animator.runtimeAnimatorController == null) return false;

        foreach (var p in animator.parameters)
            if (p.name == triggerName && p.type == AnimatorControllerParameterType.Trigger) return true;
        return false;
    }

    void SetTrigger(string triggerName)
    {
        if (HasTrigger(triggerName)) animator.SetTrigger(triggerName);
    }
}
