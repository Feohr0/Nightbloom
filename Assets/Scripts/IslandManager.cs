using System.Collections;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Item kullanılınca çağrılır: bir sonraki temanın ada prefab'ını kurar ve oyuncuyu ışınlar.
/// Eski ada silinir, yeni ada hep aynı noktada kurulur.
/// Kullanım: IslandManager.Instance.TravelToNext();
/// </summary>
public class IslandManager : MonoBehaviour
{
    public static IslandManager Instance { get; private set; }

    [Header("Ada")]
    [SerializeField] Vector3 spawnOrigin = new Vector3(0f, 200f, 0f);    // oyun alanından uzakta bir nokta
    [SerializeField] bool requireAllEnemiesDefeated = false;             // true: sahnede düşman varken item çalışmaz

    [Header("Temalar (her biri tek parça ada prefab'ı)")]
    [SerializeField] List<IslandTheme> themes = new List<IslandTheme>();
    [SerializeField] bool shuffleThemes = false;                         // false: listedeki sırayla, her oyunda aynı sıra
    [SerializeField] int shuffleSeed = 0;                                // 0 = her oyunda farklı karıştırır, başka sayı = hep aynı karışım

    [Header("Geçiş")]
    [SerializeField] CanvasGroup fade;                                   // opsiyonel: ekranı karartan siyah panel
    [SerializeField] float fadeTime = 0.3f;

    Island current;
    IslandTheme lastTheme;
    bool traveling;
    int sequentialIndex;
    readonly Queue<IslandTheme> bag = new Queue<IslandTheme>();
    System.Random rng;

    public Island CurrentIsland => current;
    public IslandTheme CurrentTheme => lastTheme;

    void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }
        Instance = this;

        themes.RemoveAll(t => t == null || t.islandPrefab == null);
        rng = shuffleSeed != 0 ? new System.Random(shuffleSeed) : new System.Random();

        if (fade != null) fade.alpha = 0f;
    }

    /// <summary>Bir sonraki temalı adaya geçer. Başlatılamazsa false döner.</summary>
    public bool TravelToNext()
    {
        if (traveling || themes.Count == 0) return false;
        if (requireAllEnemiesDefeated && EnemyController.allEnemies.Count > 0) return false;

        StartCoroutine(TravelRoutine(NextTheme()));
        return true;
    }

    IslandTheme NextTheme()
    {
        if (!shuffleThemes)
        {
            IslandTheme t = themes[sequentialIndex % themes.Count];
            sequentialIndex++;
            return t;
        }

        if (bag.Count == 0) RefillBag();
        return bag.Dequeue();
    }

    // Torba yöntemi: her tema bir kez çıkmadan tekrar etmez
    void RefillBag()
    {
        var list = new List<IslandTheme>(themes);

        for (int i = list.Count - 1; i > 0; i--)
        {
            int j = rng.Next(i + 1);
            (list[i], list[j]) = (list[j], list[i]);
        }

        // Yeni torbanın ilk teması bir önceki temayla aynı olmasın
        if (list.Count > 1 && list[0] == lastTheme)
            (list[0], list[list.Count - 1]) = (list[list.Count - 1], list[0]);

        foreach (IslandTheme t in list) bag.Enqueue(t);
    }

    IEnumerator TravelRoutine(IslandTheme theme)
    {
        traveling = true;

        PlayerController player = PlayerController.Instance;
        if (player != null) player.ApplyStun(fadeTime * 2f + 0.15f);

        yield return Fade(1f);
        BuildIsland(theme, player);
        yield return null;          // yeni adanın fiziği otursun
        yield return Fade(0f);

        traveling = false;
    }

    void BuildIsland(IslandTheme theme, PlayerController player)
    {
        // Eski adayı hemen devre dışı bırak ki collider'ları yeni adayla çakışmasın
        if (current != null)
        {
            current.gameObject.SetActive(false);
            Destroy(current.gameObject);
        }

        current = Instantiate(theme.islandPrefab, spawnOrigin, Quaternion.identity);
        current.Build();
        lastTheme = theme;

        if (player != null)
        {
            Vector3 spawn = current.playerSpawn != null ? current.playerSpawn.position : spawnOrigin;
            player.TeleportTo(spawn);
        }

        if (CameraFollow.Instance != null) CameraFollow.Instance.SnapToPlayer();
    }

    IEnumerator Fade(float target)
    {
        if (fade == null) yield break;

        float start = fade.alpha;
        float t = 0f;

        while (t < fadeTime)
        {
            t += Time.unscaledDeltaTime;
            fade.alpha = Mathf.Lerp(start, target, t / fadeTime);
            yield return null;
        }

        fade.alpha = target;
    }
}