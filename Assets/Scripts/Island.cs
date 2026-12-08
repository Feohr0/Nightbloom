using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Ada prefab'ının kökündeki bileşen. Ada tek parça önceden çizilmiş olduğu için
/// görünümle ilgili hiçbir şey yapmaz. Sadece oyuncunun doğacağı noktayı bildirir
/// ve istenirse düşman/loot'u listedeki sırayla spawn eder.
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

    [Header("İçerik (opsiyonel, listedeki sırayla spawn edilir)")]
    [Tooltip("Düşman/loot'u adanın içine yerleştirmediysen buradan sırayla spawn edebilirsin.")]
    [SerializeField] List<SpawnEntry> spawns = new List<SpawnEntry>();

    public void Build()
    {
        foreach (SpawnEntry e in spawns)
        {
            if (e.prefab == null || e.point == null) continue;
            Instantiate(e.prefab, e.point.position, e.point.rotation, transform);
        }
    }
}