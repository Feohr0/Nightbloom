using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Serialization;

/// <summary>
/// Item kullanılınca çağrılır: bir sonraki seviyenin adasını kurar ve oyuncuyu ışınlar.
/// Eski ada silinir, yeni ada hep aynı noktada kurulur.
/// Kullanım: IslandManager.Instance.TravelToNext();
///
/// Seviye düzeni:
///  1) İlk N seviye (Fixed Themes listesi kadar): senin belirlediğin ada prefab'ları sırayla yüklenir.
///     Bu adaların içeriği (düşmanlar dahil) kendi prefab'ında hazırdır.
///  2) Sonraki seviyeler: ada (arka plan) Random Themes listesinden rastgele seçilir.
///     Düşmanlar adadan bağımsızdır, Enemy Plans listesinden SEVİYE SIRASINA göre gelir:
///     aynı seviye, hangi ada çıkarsa çıksın her zaman aynı düşmanları getirir.
/// </summary>
public class IslandManager : MonoBehaviour
{
    [System.Serializable]
    public class LevelEnemyPlan
    {
        [Tooltip("Sadece Inspector'da düzen için (örn. 'Seviye 3').")]
        public string name;

        [Tooltip("Sırayla adanın Enemy Points noktalarına yerleştirilir: 0. düşman 0. noktaya, 1. düşman 1. noktaya...")]
        public List<GameObject> enemies = new List<GameObject>();
    }

    public static IslandManager Instance { get; private set; }

    [Header("Ada")]
    [SerializeField] Vector3 spawnOrigin = new Vector3(0f, 200f, 0f);    // oyun alanından uzakta bir nokta
    [SerializeField] bool requireAllEnemiesDefeated = false;             // true: sahnede düşman varken item çalışmaz

    [Header("Sabit Seviyeler (sırayla)")]
    [Tooltip("1. eleman = ilk seviye, 2. eleman = ikinci seviye... Listede kaç ada varsa o kadar seviye sabittir.")]
    [SerializeField] List<IslandTheme> fixedThemes = new List<IslandTheme>();

    [Header("Rastgele Seviyeler (sabit seviyeler bittikten sonra)")]
    [FormerlySerializedAs("themes")]
    [Tooltip("Rastgele seçilecek ada prefab'ları. Bu adaların Spawns listesi boş olsun, düşmanlar Enemy Plans'tan gelir.")]
    [SerializeField] List<IslandTheme> randomThemes = new List<IslandTheme>();
    [SerializeField] bool shuffleThemes = true;                          // true: rastgele (tüm adalar bir kez çıkmadan tekrar etmez), false: listedeki sırayla
    [SerializeField] int shuffleSeed = 0;                                // 0 = her oyunda farklı, başka sayı = hep aynı karışım

    [Header("Seviye Düşman Planı (rastgele seviyeler için)")]
    [Tooltip("0. eleman = ilk rastgele seviye (sabit seviyelerden sonraki ilk seviye), 1. eleman = bir sonrakisi...")]
    [SerializeField] List<LevelEnemyPlan> enemyPlans = new List<LevelEnemyPlan>();
    [Tooltip("Kapalı: plan listesi bitince son plan tekrarlanır. Açık: liste baştan başlar.")]
    [SerializeField] bool loopPlans = false;

    [Header("Başlangıç")]
    [Tooltip("Açık: sahne açılınca ilk sabit seviye (örn. tutorial prefab'ı) otomatik yüklenir. Kapalı: ilk geçişi sen tetiklersin.")]
    [SerializeField] bool loadFirstIslandOnStart = false;

    [Header("Geçiş")]
    [SerializeField] CanvasGroup fade;                                   // opsiyonel: ekranı karartan siyah panel
    [SerializeField] float fadeTime = 0.3f;

    Island current;
    IslandTheme lastTheme;
    bool traveling;
    int travelCount;                 // şimdiye kadar yapılan geçiş sayısı
    int sequentialIndex;
    readonly Queue<IslandTheme> bag = new Queue<IslandTheme>();
    System.Random rng;

    public Island CurrentIsland => current;
    public IslandTheme CurrentTheme => lastTheme;

    /// <summary>Şu an bulunulan seviye (1 = manager'ın kurduğu ilk ada, 0 = henüz geçiş yapılmadı).</summary>
    public int CurrentLevel => travelCount;

    void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }
        Instance = this;

        // Boş eleman sırayı kaydırmasın diye sabit listede uyarı verilir
        int removedFixed = fixedThemes.RemoveAll(t => t == null || t.islandPrefab == null);
        if (removedFixed > 0)
            Debug.LogWarning($"IslandManager: Fixed Themes listesinde {removedFixed} boş eleman vardı, çıkarıldı. Seviye sırası kayabilir.", this);

        randomThemes.RemoveAll(t => t == null || t.islandPrefab == null);

        rng = shuffleSeed != 0 ? new System.Random(shuffleSeed) : new System.Random();

        if (fade != null) fade.alpha = 0f;
    }

    void Start()
    {
        if (Instance != this) return;
        if (loadFirstIslandOnStart) TravelToNext();
    }

    /// <summary>Bir sonraki seviyeye geçer. Başlatılamazsa false döner.</summary>
    public bool TravelToNext()
    {
        if (traveling) return false;
        if (fixedThemes.Count == 0 && randomThemes.Count == 0) return false;
        if (requireAllEnemiesDefeated && EnemyController.allEnemies.Count > 0) return false;

        int levelIndex = travelCount;   // 0 tabanlı seviye numarası

        IslandTheme theme = PickTheme(levelIndex);
        if (theme == null) return false;

        LevelEnemyPlan plan = PickPlan(levelIndex);

        travelCount++;
        StartCoroutine(TravelRoutine(theme, plan));
        return true;
    }

    // ---------------- Seçim ----------------

    IslandTheme PickTheme(int levelIndex)
    {
        // İlk seviyeler: senin belirlediğin prefab'lar sırayla
        if (levelIndex < fixedThemes.Count) return fixedThemes[levelIndex];

        // Rastgele havuz boşsa son sabit adada kal
        if (randomThemes.Count == 0)
            return fixedThemes.Count > 0 ? fixedThemes[fixedThemes.Count - 1] : null;

        return NextRandomTheme();
    }

    // Düşmanlar seviye sırasına bağlıdır, adaya değil: aynı seviye hep aynı planı alır
    LevelEnemyPlan PickPlan(int levelIndex)
    {
        int randomLevel = levelIndex - fixedThemes.Count;   // ilk rastgele seviye = 0
        if (randomLevel < 0 || enemyPlans.Count == 0) return null;

        int i = loopPlans
            ? randomLevel % enemyPlans.Count
            : Mathf.Min(randomLevel, enemyPlans.Count - 1);

        return enemyPlans[i];
    }

    IslandTheme NextRandomTheme()
    {
        if (!shuffleThemes)
        {
            IslandTheme t = randomThemes[sequentialIndex % randomThemes.Count];
            sequentialIndex++;
            return t;
        }

        if (bag.Count == 0) RefillBag();
        return bag.Dequeue();
    }

    // Torba yöntemi: her ada bir kez çıkmadan tekrar etmez
    void RefillBag()
    {
        var list = new List<IslandTheme>(randomThemes);

        for (int i = list.Count - 1; i > 0; i--)
        {
            int j = rng.Next(i + 1);
            (list[i], list[j]) = (list[j], list[i]);
        }

        // Yeni torbanın ilk adası bir önceki adayla aynı olmasın
        if (list.Count > 1 && list[0] == lastTheme)
            (list[0], list[list.Count - 1]) = (list[list.Count - 1], list[0]);

        foreach (IslandTheme t in list) bag.Enqueue(t);
    }

    // ---------------- Geçiş ----------------

    IEnumerator TravelRoutine(IslandTheme theme, LevelEnemyPlan plan)
    {
        traveling = true;

        PlayerController player = PlayerController.Instance;
        if (player != null) player.ApplyStun(fadeTime * 2f + 0.15f);

        yield return Fade(1f);
        BuildIsland(theme, plan, player);
        yield return null;          // yeni adanın fiziği otursun
        yield return Fade(0f);

        traveling = false;
    }

    void BuildIsland(IslandTheme theme, LevelEnemyPlan plan, PlayerController player)
    {
        // Eski adayı hemen devre dışı bırak ki collider'ları yeni adayla çakışmasın
        if (current != null)
        {
            current.gameObject.SetActive(false);
            Destroy(current.gameObject);
        }

        current = Instantiate(theme.islandPrefab, spawnOrigin, Quaternion.identity);
        current.Build();

        // Rastgele seviyelerde düşmanlar seviye planından gelir
        if (plan != null) current.SpawnEnemies(plan.enemies);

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