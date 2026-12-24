using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Events;

/// <summary>
/// Diken: üstüne basan (değen) oyuncuya damageInterval saniyede bir hasar verir.
/// İlk hasar değdiği anda gelir (hitImmediately), oyuncu üstünde durdukça her 2 saniyede bir tekrarlanır.
///
/// Kurulum: Bu objede Collider2D olmalı. İki seçenek:
///  - Is Trigger AÇIK: oyuncu dikenin içinden geçer, içindeyken hasar alır.
///  - Is Trigger KAPALI: oyuncu dikenin üstünde durur (zemin gibi), üstünde durdukça hasar alır.
/// Oyuncuda Rigidbody2D olmalı.
/// </summary>
[RequireComponent(typeof(Collider2D))]
public class Spike : MonoBehaviour
{
    [Header("Hasar")]
    [Tooltip("Açıksa diken oyuncuyu tek dokunuşta öldürür (aşağıdaki damage değeri yok sayılır).")]
    [SerializeField] bool instantKill = true;
    [SerializeField] float damage = 10f;
    const float KillDamage = 999999f;
    [Tooltip("İki hasar arasındaki süre (saniye).")]
    [SerializeField] float damageInterval = 2f;
    [Tooltip("Açık: değdiği anda hemen hasar verir. Kapalı: ilk hasar damageInterval sonra gelir.")]
    [SerializeField] bool hitImmediately = true;

    [Header("Olaylar (ses, efekt vb.)")]
    public UnityEvent onHit;

    // Dikene değen oyuncu collider'ları (oyuncunun birden fazla collider'ı olabilir)
    readonly HashSet<Collider2D> touching = new HashSet<Collider2D>();
    static readonly System.Predicate<Collider2D> IsGone = c => c == null || !c.enabled || !c.gameObject.activeInHierarchy;

    float nextDamageTime;

    // ---------------- Temas (trigger ve çarpışma ikisi de desteklenir) ----------------

    void OnTriggerEnter2D(Collider2D other) { Add(other); }
    void OnTriggerExit2D(Collider2D other) { touching.Remove(other); }

    void OnCollisionEnter2D(Collision2D collision) { Add(collision.collider); }
    void OnCollisionExit2D(Collision2D collision) { touching.Remove(collision.collider); }

    void Add(Collider2D other)
    {
        if (other.GetComponentInParent<PlayerController>() == null) return;

        // Hemen vurmuyorsa, değdiği andan itibaren interval kadar beklenir
        if (touching.Count == 0 && !hitImmediately)
            nextDamageTime = Mathf.Max(nextDamageTime, Time.time + damageInterval);

        touching.Add(other);
    }

    // ---------------- Hasar ----------------

    // Stay olaylarına bağlı değil: oyuncu üstünde hareketsiz durup fiziği uyusa bile hasar devam eder
    void Update()
    {
        if (touching.Count == 0) return;

        // Devre dışı kalan collider'lar için Exit olayı gelmeyebilir, temizlenir
        touching.RemoveWhere(IsGone);
        if (touching.Count == 0) return;

        if (Time.time < nextDamageTime) return;

        PlayerController player = PlayerController.Instance;
        if (player == null) return;

        player.TakeDamage(instantKill ? KillDamage : damage);
        nextDamageTime = Time.time + damageInterval;
        onHit?.Invoke();
    }

    void OnDisable()
    {
        touching.Clear();
    }

    void OnDrawGizmos()
    {
        Collider2D col = GetComponent<Collider2D>();
        if (col == null) return;

        Gizmos.color = Color.red;
        Gizmos.DrawWireCube(col.bounds.center, col.bounds.size);
    }
}