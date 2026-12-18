using UnityEngine;

/// <summary>
/// Trigger collider'a oyuncu girince Compas'ı bulur ve SpawnIsland() metodunu çağırır
/// (yani bir sonraki seviyenin adasını kurar ve oyuncuyu ışınlar).
/// Son adadaysa bunun yerine oyunu bitirir ve ana menüye döner (ayarlar IslandManager'da).
///
/// Kurulum: Bu objede Collider2D olmalı ve Is Trigger açık olmalı (Reset sırasında otomatik açılır).
/// Compas alanını boş bırakırsan sahnedeki Compas otomatik bulunur. Teleporter bir ada prefab'ının
/// içindeyse (sahne objesine inspector'dan bağlanamayacağı için) boş bırakman gerekir.
/// </summary>
[RequireComponent(typeof(Collider2D))]
public class Teleporter : MonoBehaviour
{
    [Header("Bağlantı")]
    [Tooltip("Boşsa sahnedeki aktif Compas otomatik bulunur.")]
    [SerializeField] Compas compas;

    [Header("Tetikleme")]
    [Tooltip("Başarılı geçişten sonra tekrar tetiklenmeden önce beklenecek süre.")]
    [SerializeField] float cooldown = 1f;
    [Tooltip("Geçiş başlamadıysa (örn. sahnede düşman var) oyuncu içeride durdukça tekrar dener.")]
    [SerializeField] bool retryWhileInside = false;
    [SerializeField] float retryInterval = 1f;

    bool locked;           // başarılı geçişten sonra oyuncu trigger'dan çıkana kadar kilitli
    float nextTryTime;

    void Reset()
    {
        Collider2D col = GetComponent<Collider2D>();
        col.isTrigger = true;
    }

    void OnTriggerEnter2D(Collider2D other)
    {
        if (!IsPlayer(other) || locked) return;
        TryTravel(other);
    }

    void OnTriggerStay2D(Collider2D other)
    {
        if (!retryWhileInside || locked || !IsPlayer(other)) return;
        TryTravel(other);
    }

    void OnTriggerExit2D(Collider2D other)
    {
        if (IsPlayer(other)) locked = false;
    }

    void TryTravel(Collider2D other)
    {
        if (Time.time < nextTryTime) return;

        // Son adada teleporter oyun sonu trigger'ıdır, yeni ada kurmaz
        IslandManager islands = IslandManager.Instance;
        if (islands != null && islands.IsFinalLevel)
        {
            if (islands.TryEndGame(other)) locked = true;
            else nextTryTime = Time.time + retryInterval;
            return;
        }

        Compas c = GetCompas();
        if (c == null)
        {
            Debug.LogWarning("Teleporter: Sahnede aktif bir Compas bulunamadı.", this);
            nextTryTime = Time.time + retryInterval;
            return;
        }

        bool started = c.SpawnIsland();

        if (started)
        {
            locked = true;
            nextTryTime = Time.time + cooldown;
        }
        else
        {
            nextTryTime = Time.time + retryInterval;
        }
    }

    Compas GetCompas()
    {
        if (compas == null) compas = FindFirstObjectByType<Compas>();
        return compas;
    }

    // Oyuncunun collider'ı child objede olabilir, bu yüzden parent'lara da bakılır
    static bool IsPlayer(Collider2D other)
    {
        return other.GetComponentInParent<PlayerController>() != null;
    }

    void OnDrawGizmos()
    {
        Collider2D col = GetComponent<Collider2D>();
        if (col == null) return;

        Gizmos.color = Color.cyan;
        Gizmos.DrawWireCube(col.bounds.center, col.bounds.size);
    }
}