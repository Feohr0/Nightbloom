using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Ada prefab'ının kökündeki bileşen. Ada tek parça önceden çizilmiş olduğu için
/// görünümle ilgili hiçbir şey yapmaz. Oyuncunun doğacağı noktayı bildirir,
/// düşman noktalarını tutar ve istenirse düşman/loot'u spawn eder.
///
/// İki kullanım:
///  - Sabit seviyelerdeki adalar: düşmanları adanın içine kendin yerleştir (ya da Spawns listesini kullan).
///  - Rastgele seviyelerdeki adalar: Spawns listesini BOŞ bırak, Enemy Points noktalarını yerleştir.
///    Düşmanları IslandManager seviye planına göre bu noktalara sırayla koyar.
/// </summary>
public class Island : MonoBehaviour
{
    [Serializable]
    public class SpawnEntry
    {
        public GameObject prefab;
        public Transform point;
    }

    [Header("Konum")]
    public Transform playerSpawn;                 // oyuncunun ışınlanacağı nokta

    [Header("Düşman Noktaları (seviye planındaki düşmanlar buraya gelir)")]
    [Tooltip("Plandaki 0. düşman 0. noktaya, 1. düşman 1. noktaya yerleşir. Düşman sayısı noktadan fazlaysa noktalar baştan kullanılır.")]
    public List<Transform> enemyPoints = new List<Transform>();
    [Tooltip("Noktalar baştan kullanılırken üst üste binmesinler diye her turda sağa kaydırma miktarı.")]
    [SerializeField] float stackSpacing = 1.5f;

    [Header("İçerik (opsiyonel, listedeki sırayla spawn edilir)")]
    [Tooltip("Düşman/loot'u adanın içine yerleştirmediysen buradan sırayla spawn edebilirsin. Rastgele seviyelerde düşman için kullanma.")]
    [SerializeField] List<SpawnEntry> spawns = new List<SpawnEntry>();

    public void Build()
    {
        foreach (SpawnEntry e in spawns)
        {
            if (e.prefab == null || e.point == null) continue;
            Instantiate(e.prefab, e.point.position, e.point.rotation, transform);
        }
    }

    /// <summary>
    /// Verilen düşmanları listedeki sırayla Enemy Points noktalarına yerleştirir.
    /// Aynı liste her zaman aynı yerleşimi verir (rastgelelik yok).
    /// </summary>
    public void SpawnEnemies(IList<GameObject> enemies)
    {
        if (enemies == null || enemies.Count == 0) return;

        if (enemyPoints == null || enemyPoints.Count == 0)
        {
            Debug.LogWarning($"Island '{name}': Enemy Points boş, seviye planındaki düşmanlar spawn edilemedi.", this);
            return;
        }

        for (int i = 0; i < enemies.Count; i++)
        {
            GameObject prefab = enemies[i];
            Transform point = enemyPoints[i % enemyPoints.Count];
            if (prefab == null || point == null) continue;

            int lap = i / enemyPoints.Count;
            Vector3 pos = point.position + Vector3.right * (lap * stackSpacing);

            Instantiate(prefab, pos, point.rotation, transform);
        }
    }

    void OnDrawGizmos()
    {
        if (playerSpawn != null)
        {
            Gizmos.color = Color.green;
            Gizmos.DrawWireSphere(playerSpawn.position, 0.4f);
        }

        if (enemyPoints == null) return;

        Gizmos.color = Color.red;
        foreach (Transform p in enemyPoints)
            if (p != null) Gizmos.DrawWireSphere(p.position, 0.3f);
    }
}