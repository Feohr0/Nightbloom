using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.Serialization;

/// <summary>
/// Item kullanılınca çağrılır: bir sonraki seviyenin adasını kurar ve oyuncuyu ışınlar.
/// Eski ada silinir, yeni ada hep aynı noktada kurulur.
/// Kullanım: IslandManager.Instance.TravelToNext();
///
/// Sıra:
///  0) Fixed Themes[0] (kendi prefab içeriği)
///  1) Random Theme + Enemy Plans[0]
///  2) Fixed Themes[1] (kendi prefab içeriği)
///  3) Random Theme + Enemy Plans[1]
///  4) Fixed Themes[2] ... (böyle devam eder)
///
/// Her yeni ada kurulduğunda ilerleme ve oyuncu verisi SaveSystem ile kaydedilir;
/// oyun açılınca kayıtlı seviyeden devam edilir.
/// </summary>
public class IslandManager : MonoBehaviour
{
    [System.Serializable]
    public class LevelEnemyPlan
    {
        [Tooltip("Sadece Inspector'da düzen için (örn. 'Seviye 2').")]
        public string name;

        [Tooltip("Sırayla adanın Enemy Points noktalarına yerleştirilir: 0. düşman 0. noktaya, 1. düşman 1. noktaya...")]
        public List<GameObject> enemies = new List<GameObject>();

        [Tooltip("Elite yalnızca bu değer 0'dan büyükse ağ atar. Yakalanınca gidilecek sabit tema: 1 = Element 0, 2 = Element 1. 0 = bu seviyede ağ yok.")]
        public int netCaptureFixedTheme = 0;

        [Header("Elite Düşük Can Geçişi")]
        [Tooltip("Açıksa bu seviyedeki Elite'in canı aşağıdaki yüzdenin altına inince ekran kararır ve aşağıdaki sabit seviye kurulur.")]
        public bool eliteLowHpTravel = false;

        [Tooltip("Elite'in can oranı bunun altına inince geçiş başlar (0.3 = %30).")]
        [Range(0.05f, 0.9f)] public float eliteLowHpPercent = 0.3f;

        [Tooltip("Gidilecek Fixed Themes elemanı (0 tabanlı): 1 = Element 1 (2. sabit seviye).")]
        public int eliteLowHpFixedIndex = 1;
    }

    public static IslandManager Instance { get; private set; }

    [Header("Ada")]
    [SerializeField] Vector3 spawnOrigin = new Vector3(0f, 200f, 0f);
    [SerializeField] bool requireAllEnemiesDefeated = false;

    // Oyuncunun X ve Y konumu adanın Player Spawn noktasından gelir.
    // Z konumu HER doğmada (her seviye, ışınlanma, ölüm sonrası yükleme) zorla bu değer olur.
    // Inspector'dan bağımsız sabit: sahnedeki eski serialize değerleri bunu bozamaz.
    const float PlayerSpawnZ = -3.78f;

    // Düşmanlar da dünya (global) Z konumunda -3.78'de doğar. Başka spawn scriptleri de kullanabilsin diye public.
    public const float EnemySpawnZ = -3.78f;

    [Header("Sabit Seviyeler (sırayla)")]
    [Tooltip("Çift adımlarda (0, 2, 4...) sırayla kullanılır; içeriği kendi prefab'ından gelir.")]
    [SerializeField] List<IslandTheme> fixedThemes = new List<IslandTheme>();

    [Header("Rastgele Seviyeler")]
    [FormerlySerializedAs("themes")]
    [Tooltip("Tek adımlarda (1, 3, 5...) rastgele seçilecek ada prefab'ları.")]
    [SerializeField] List<IslandTheme> randomThemes = new List<IslandTheme>();
    [SerializeField] bool shuffleThemes = true;
    [SerializeField] int shuffleSeed = 0;

    [Header("Seviye Düşman Planı (rastgele seviyeler için)")]
    [Tooltip("Rastgele ada içerikleri sırayla kullanılır: 1. rastgele ada = Element 0, 2. rastgele ada = Element 1...")]
    [SerializeField] List<LevelEnemyPlan> enemyPlans = new List<LevelEnemyPlan>();
    [SerializeField] bool loopPlans = false;
    [Tooltip("Ağa yakalandıktan kaç saniye sonra geçiş başlasın.")]
    [SerializeField] float webTravelDelay = 1f;

    [Header("Başlangıç")]
    [SerializeField] bool loadFirstIslandOnStart = false;

    [Header("Kayıt")]
    [Tooltip("Açıksa oyun başlarken kayıt varsa oradan devam edilir.")]
    [SerializeField] bool loadSaveOnStart = true;
    [Tooltip("Kayıttaki silah isimlerini asset'e çevirmek için. Editor'da otomatik doldurulur.")]
    [SerializeField] List<Weapon> allWeapons = new List<Weapon>();
    [Tooltip("Kayıttaki skill isimlerini asset'e çevirmek için. Editor'da otomatik doldurulur.")]
    [SerializeField] List<Skills> allSkills = new List<Skills>();

    [Header("Oyun Sonu")]
    [Tooltip("0 = otomatik: Fixed Themes ve Random Themes listelerinde spawn olmamış eleman kalmayınca son kurulan ada final olur. Elle belirlemek için kaçıncı rastgele adanın son ada olacağını yaz.")]
    [SerializeField] int finalRandomLevel = 0;
    [SerializeField] string mainMenuScene = "MainMenu";
    [Tooltip("Oyun bitince kayıt silinsin, yeni oyun baştan başlasın.")]
    [SerializeField] bool deleteSaveOnGameEnd = true;

    [Header("Ölüm")]
    [Tooltip("Ölümden kaç saniye sonra ekran kararıp kayıttan yeniden başlansın.")]
    [SerializeField] float respawnDelay = 1f;

    [Header("Test (sadece geliştirme için)")]
    [Tooltip("Açıksa oyun başlarken kayıt yüklenmez; aşağıdaki Test Theme adası kurulur. Test sırasında kayıt YAZILMAZ, mevcut kaydın bozulmaz.")]
    [SerializeField] bool testOnStart = false;
    [Tooltip("Test etmek istediğin ada (Fixed veya Random fark etmez, herhangi bir IslandTheme).")]
    [SerializeField] IslandTheme testTheme;
    [Tooltip("Bu adada kullanılacak Enemy Plans elemanı (0 tabanlı). -1 = düşman planı yok (sabit ada gibi).")]
    [SerializeField] int testEnemyPlanIndex = -1;

    [Header("Geçiş")]
    [SerializeField] CanvasGroup fade;
    [SerializeField] float fadeTime = 0.3f;

    Island current;
    LevelEnemyPlan currentPlan;   // güncel adanın düşman planı (sabit seviyelerde null)
    IslandTheme lastTheme;
    bool traveling;
    bool respawning;
    static bool loadAfterDeath;   // sahne yeniden yüklenirken korunur
    bool gameEnded;
    bool testActive;   // test adasındayken kayıt yazılmaz
    int travelCount;
    int fixedStepCount;
    int randomStepCount;
    int sequentialIndex;
    readonly Queue<IslandTheme> bag = new Queue<IslandTheme>();
    System.Random rng;

    public Island CurrentIsland => current;
    public IslandTheme CurrentTheme => lastTheme;
    public int CurrentLevel => travelCount;

    // Sabit adalar tek (1, 3, 5...), rastgele adalar çift (2, 4, 6...) seviyelerde gelir.
    // Otomatik modda final seviye, iki listedeki tüm elemanların en az bir kez spawn olduğu ilk seviyedir:
    //   n. sabit ada = 2n-1. seviye, n. rastgele ada = 2n. seviye → final = en geç gelenin seviyesi.
    public int FinalLevel
    {
        get
        {
            if (finalRandomLevel > 0) return finalRandomLevel * 2;

            int f = fixedThemes.Count;
            int r = randomThemes.Count;

            if (f == 0) return r;                               // sadece rastgele: her adım rastgele ada
            if (r == 0) return Mathf.Max(1, 2 * (f - 1));       // sadece sabit: son sabit ada ilk kez bu seviyede gelir
            return Mathf.Max(2 * f - 1, 2 * r);
        }
    }

    public bool IsFinalLevel => FinalLevel > 0 && travelCount >= FinalLevel;

    void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }
        Instance = this;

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

        bool load = loadSaveOnStart || loadAfterDeath;
        loadAfterDeath = false;

        if (testOnStart && testTheme != null)
            StartCoroutine(TestRoutine());
        else if (load && SaveSystem.TryLoad(out IslandSaveData data))
            StartCoroutine(LoadRoutine(data));
        else if (loadFirstIslandOnStart)
            TravelToNext();
    }

    public bool TravelToNext()
    {
        if (traveling || IsFinalLevel) return false;   // son adadan ileri gidilmez
        if (fixedThemes.Count == 0 && randomThemes.Count == 0) return false;
        if (requireAllEnemiesDefeated && EnemyController.allEnemies.Count > 0) return false;

        bool useFixedStep = (travelCount % 2 == 0);
        int fixedSlot = fixedStepCount;
        int randomSlot = randomStepCount;

        IslandTheme theme = PickTheme(useFixedStep, fixedSlot);
        if (theme == null) return false;

        LevelEnemyPlan plan = useFixedStep ? null : PickPlanForRandomStep(randomSlot);

        travelCount++;
        if (useFixedStep) fixedStepCount++;
        else randomStepCount++;

        StartCoroutine(TravelRoutine(theme, plan));
        return true;
    }

    // ---------------- Test ----------------

    /// <summary>Oyun çalışırken Inspector'da bileşenin ⋮ menüsünden istediğin test adasını kurar.</summary>
    [ContextMenu("Test Adasını Kur")]
    void TravelToTestIsland()
    {
        if (!Application.isPlaying)
        {
            Debug.LogWarning("IslandManager: Test adası sadece Play modunda kurulabilir.", this);
            return;
        }
        if (traveling) return;
        StartCoroutine(TestRoutine());
    }

    IEnumerator TestRoutine()
    {
        if (testTheme == null || testTheme.islandPrefab == null)
        {
            Debug.LogWarning("IslandManager: Test Theme atanmamış.", this);
            yield break;
        }

        traveling = true;
        testActive = true;
        if (fade != null) fade.alpha = 1f;

        yield return null;   // oyuncu ve UI Start() metotları çalışsın

        LevelEnemyPlan plan = null;
        if (testEnemyPlanIndex >= 0 && testEnemyPlanIndex < enemyPlans.Count)
            plan = enemyPlans[testEnemyPlanIndex];
        else if (testEnemyPlanIndex >= enemyPlans.Count)
            Debug.LogWarning($"IslandManager: Enemy Plans'ta Element {testEnemyPlanIndex} yok, düşmansız kuruluyor.", this);

        // Seviye sayacı plana göre ayarlanır ki ağ / elite geçişi gibi özellikler doğru çalışsın
        travelCount = plan != null ? (testEnemyPlanIndex + 1) * 2 : 1;
        fixedStepCount = (travelCount + 1) / 2;
        randomStepCount = travelCount / 2;

        yield return TravelRoutine(testTheme, plan);
    }

    // ---------------- Oyun sonu ----------------

    /// <summary>
    /// Teleporter'ın trigger'ından çağrılır. Son adadaysa ve giren oyuncuysa ana menüye döner
    /// ve true verir; değilse hiçbir şey yapmaz.
    /// </summary>
    public bool TryEndGame(Collider2D other)
    {
        if (gameEnded || traveling || !IsFinalLevel) return false;
        if (other.GetComponentInParent<PlayerController>() == null) return false;
        if (requireAllEnemiesDefeated && EnemyController.allEnemies.Count > 0) return false;

        if (!Application.CanStreamedLevelBeLoaded(mainMenuScene))
        {
            Debug.LogError($"IslandManager: '{mainMenuScene}' sahnesi yüklenemiyor. Adını kontrol et ve build sahne listesine ekle.", this);
            return false;
        }

        gameEnded = true;
        if (deleteSaveOnGameEnd) SaveSystem.Delete();

        Time.timeScale = 1f;
        UnityEngine.Cursor.lockState = CursorLockMode.None;
        UnityEngine.Cursor.visible = true;

        // Oyuncu DontDestroyOnLoad olduğu için elle silinmezse menüye de taşınır
        if (PlayerController.Instance != null) Destroy(PlayerController.Instance.gameObject);

        SceneManager.LoadScene(mainMenuScene);
        return true;
    }

    // ---------------- Ölüm ----------------

    /// <summary>Oyuncu ölünce çağrılır: sahneyi yeniden yükler ve son kayıttan devam eder.</summary>
    public void RespawnFromSave()
    {
        if (respawning) return;
        respawning = true;

        StopAllCoroutines();   // yarıda kalan geçiş / ağ takibi kayıt ezmesin
        traveling = true;
        StartCoroutine(RespawnRoutine());
    }

    IEnumerator RespawnRoutine()
    {
        yield return new WaitForSeconds(respawnDelay);
        yield return Fade(1f);

        loadAfterDeath = true;
        Time.timeScale = 1f;

        // Envanter/skill üst üste binmesin diye oyuncu da sıfırdan oluşur
        if (PlayerController.Instance != null) Destroy(PlayerController.Instance.gameObject);

        SceneManager.LoadScene(SceneManager.GetActiveScene().buildIndex);
    }

    // ---------------- Ağa yakalanma ----------------

    /// <summary>
    /// Güncel seviyede ağ atılabilir mi? Plan listesi bitip aynı plan sonraki seviyelerde
    /// tekrar kullanılırsa kapalı kalır (her plan yalnızca kendi seviyesinde ağ açar).
    /// Rastgele ada seviyeleri çifttir (2, 4, 6...): n. rastgele ada = Enemy Plans[n-1].
    /// </summary>
    public bool NetAllowed => currentPlan != null
        && currentPlan.netCaptureFixedTheme > 0
        && enemyPlans.IndexOf(currentPlan) == travelCount / 2 - 1;

    /// <summary>Elite düşman ağ attığında çağırır. Güncel seviyede özellik kapalıysa bir şey yapmaz.</summary>
    public void WatchNet(GameObject net)
    {
        if (!NetAllowed) return;

        PlayerController player = PlayerController.Instance;
        if (player == null || player.IsNetted) return;

        // Takip burada yapılır: düşman ağ havadayken ölse de yakalanma algılanır
        StartCoroutine(NetCaptureRoutine(net, player, current, currentPlan.netCaptureFixedTheme));
    }

    IEnumerator NetCaptureRoutine(GameObject net, PlayerController player, Island island, int fixedNumber)
    {
        while (net != null && !player.IsNetted) yield return null;
        if (!player.IsNetted) yield break;   // ağ ıskaladı

        player.ApplyStun(webTravelDelay);   // zıplayarak kurtulup kaçamasın
        yield return new WaitForSeconds(webTravelDelay);

        if (current == island) TravelToFixed(fixedNumber);   // bu arada ada değişmediyse
    }

    // ---------------- Elite düşük can geçişi ----------------

    /// <summary>
    /// Elite düşman canı düştükçe çağırır. Bu seviyenin planında düşük can geçişi açıksa ve can oranı
    /// eşiğin altındaysa ekranı karartıp ayarlanan sabit seviyeyi kurar. Geçiş başladıysa true döner.
    /// </summary>
    public bool NotifyEliteHealth(float health01)
    {
        LevelEnemyPlan plan = currentPlan;
        if (plan == null || !plan.eliteLowHpTravel) return false;

        // Plan listesi bitip aynı plan sonraki seviyelerde tekrar kullanılırsa kapalı kalır
        if (enemyPlans.IndexOf(plan) != travelCount / 2 - 1) return false;

        if (health01 >= plan.eliteLowHpPercent) return false;
        if (traveling || respawning || gameEnded) return false;

        int number = plan.eliteLowHpFixedIndex + 1;   // TravelToFixed 1 tabanlıdır
        if (number < 1 || number > fixedThemes.Count)
        {
            Debug.LogWarning($"IslandManager: Elite düşük can geçişi için Fixed Themes'ta Element {plan.eliteLowHpFixedIndex} yok.", this);
            return false;
        }

        if (number * 2 - 1 <= travelCount)
            Debug.LogWarning($"IslandManager: Elite düşük can geçişi geriye gidiyor (Fixed Themes Element {plan.eliteLowHpFixedIndex} = {number * 2 - 1}. seviye, şu an {travelCount}. seviyedesin).", this);

        TravelToFixed(number);
        return true;
    }

    // Verilen sabit temaya gider; seviye sırası oradan devam eder (2. sabit tema = 3. seviye)
    void TravelToFixed(int number)
    {
        if (traveling) return;
        if (number > fixedThemes.Count)
        {
            Debug.LogWarning($"IslandManager: Fixed Themes listesinde {number}. tema yok.", this);
            return;
        }

        travelCount = number * 2 - 1;
        fixedStepCount = number;
        randomStepCount = number - 1;

        StartCoroutine(TravelRoutine(fixedThemes[number - 1], null));
    }

    // ---------------- Seçim ----------------

    IslandTheme PickTheme(bool useFixedStep, int fixedSlot)
    {
        if (useFixedStep)
        {
            if (fixedThemes.Count > 0)
            {
                int index = Mathf.Min(fixedSlot, fixedThemes.Count - 1);
                return fixedThemes[index];
            }
            return randomThemes.Count > 0 ? NextRandomTheme() : null;
        }

        if (randomThemes.Count > 0) return NextRandomTheme();

        if (fixedThemes.Count > 0)
        {
            int index = Mathf.Min(fixedSlot, fixedThemes.Count - 1);
            return fixedThemes[index];
        }

        return null;
    }

    // Rastgele adım sırası plan sırasıdır: 1. rastgele ada (randomSlot 0) = Enemy Plans[0], 2. = Enemy Plans[1]...
    LevelEnemyPlan PickPlanForRandomStep(int randomSlot)
    {
        if (enemyPlans.Count == 0) return null;

        int targetIndex = randomSlot;
        int i = loopPlans
            ? targetIndex % enemyPlans.Count
            : Mathf.Min(targetIndex, enemyPlans.Count - 1);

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

    void RefillBag()
    {
        var list = new List<IslandTheme>(randomThemes);

        for (int i = list.Count - 1; i > 0; i--)
        {
            int j = rng.Next(i + 1);
            (list[i], list[j]) = (list[j], list[i]);
        }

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
        SaveProgress();
        yield return null;
        ForcePlayerZ(player);   // ışınlanma/fizik bir kare sonra Z'yi değiştirdiyse düzelt
        ForceEnemiesZ();        // düşmanlar Start'ta kayıt oluyorsa onları da yakala
        yield return Fade(0f);

        traveling = false;
    }

    void BuildIsland(IslandTheme theme, LevelEnemyPlan plan, PlayerController player)
    {
        if (current != null)
        {
            current.gameObject.SetActive(false);
            Destroy(current.gameObject);
        }

        current = Instantiate(theme.islandPrefab, spawnOrigin, Quaternion.identity);
        current.Build();

        if (plan != null) current.SpawnEnemies(plan.enemies);
        ForceEnemiesZ();

        lastTheme = theme;
        currentPlan = plan;

        if (player != null)
        {
            Vector3 spawn = ResolvePlayerSpawn(current);
            player.ClearNet();   // ağ yeni adaya taşınmasın
            player.TeleportTo(spawn);
            ForcePlayerZ(player);

            // Saldırı sırasında ışınlanıldıysa (ör. Elite'e vururken) yarım kalan saldırı/animasyon yeni adaya taşınmasın
            PlayerCombat combat = player.GetComponent<PlayerCombat>();
            if (combat != null)
            {
                combat.ResetCombatState();
                combat.RestoreFullHealth();   // her seviye başında can fullenir (kayıt da dolu canla alınır)
            }
        }

        if (CameraFollow.Instance != null) CameraFollow.Instance.SnapToPlayer();
    }

    // Oyuncunun doğacağı nokta: önce Island.playerSpawn, yoksa adanın içinde adında "player" ve "spawn" geçen child, o da yoksa spawnOrigin.
    // X ve Y bu noktadan gelir; Z her zaman PlayerSpawnZ (-3.78) olur.
    Vector3 ResolvePlayerSpawn(Island island)
    {
        Transform point = island.playerSpawn;

        if (point == null)
        {
            foreach (Transform t in island.GetComponentsInChildren<Transform>(true))
            {
                string n = t.name.ToLowerInvariant();
                if (n.Contains("player") && n.Contains("spawn"))
                {
                    point = t;
                    break;
                }
            }

            Debug.LogWarning($"IslandManager: '{island.name}' adasında Player Spawn atanmamış. " +
                (point != null ? $"'{point.name}' objesi kullanıldı." : "spawnOrigin kullanıldı."), island);
        }

        Vector3 spawn = point != null ? point.position : spawnOrigin;
        spawn.z = PlayerSpawnZ;

        Debug.Log($"IslandManager: '{island.name}' kuruldu. Oyuncu dünya konumu {spawn} noktasına taşınıyor.");
        return spawn;
    }

    /// <summary>Verilen objenin dünya Z konumunu EnemySpawnZ yapar; X ve Y'ye dokunmaz. Sonradan doğan düşmanlar (çağrılan minion vb.) için de kullanılabilir.</summary>
    public static void ApplyEnemyZ(Transform t)
    {
        if (t == null) return;

        Vector3 p = t.position;
        if (Mathf.Approximately(p.z, EnemySpawnZ)) return;

        p.z = EnemySpawnZ;
        t.position = p;
    }

    // Sahnedeki tüm düşmanların + güncel adanın altındaki düşmanların Z'sini zorlar.
    // EnemyController kayıt listesi Start'ta doluyorsa kaçırılanlar için ada hiyerarşisi de taranır.
    void ForceEnemiesZ()
    {
        foreach (var e in EnemyController.allEnemies)
        {
            if (e == null) continue;
            ApplyEnemyZ(e.transform);
        }

        if (current != null)
        {
            foreach (EnemyController e in current.GetComponentsInChildren<EnemyController>(true))
                ApplyEnemyZ(e.transform);
        }
    }

    // Oyuncunun Z konumunu zorla PlayerSpawnZ yapar; X ve Y'ye dokunmaz.
    void ForcePlayerZ(PlayerController player)
    {
        if (player == null) return;

        Vector3 p = player.transform.position;
        if (Mathf.Approximately(p.z, PlayerSpawnZ)) return;

        p.z = PlayerSpawnZ;
        player.transform.position = p;
    }

    // ---------------- Kayıt ----------------

    void SaveProgress()
    {
        PlayerController player = PlayerController.Instance;
        if (player == null) return;   // oyuncu yoksa eski kaydın üzerine boş veri yazma
        if (testActive) return;       // test adasında gerçek kayıt ezilmesin

        var data = new IslandSaveData
        {
            level = travelCount,
            randomThemeIndex = randomThemes.IndexOf(lastTheme),
            sequentialIndex = sequentialIndex
        };
        foreach (IslandTheme t in bag) data.bag.Add(randomThemes.IndexOf(t));

        SaveSystem.CapturePlayerData(data, player, player.GetComponent<Inventory>(), player.GetComponent<SkillTree>());
        SaveSystem.Save(data);
    }

    /// <summary>Kayıtlı seviyeyi ve oyuncu verisini geri yükler. Seviye sayacı ilerlemez.</summary>
    IEnumerator LoadRoutine(IslandSaveData data)
    {
        traveling = true;   // yükleme bitmeden pusula ile geçiş yapılıp kayıt ezilmesin
        if (fade != null) fade.alpha = 1f;

        yield return null;  // oyuncu, envanter ve UI'ın Start() metotları çalışsın

        travelCount = data.level;
        fixedStepCount = (data.level + 1) / 2;
        randomStepCount = data.level / 2;
        sequentialIndex = data.sequentialIndex;

        bag.Clear();
        foreach (int i in data.bag)
            if (i >= 0 && i < randomThemes.Count) bag.Enqueue(randomThemes[i]);

        PlayerController player = PlayerController.Instance;
        if (player != null)
            SaveSystem.ApplyPlayerData(data, player, player.GetComponent<Inventory>(), player.GetComponent<SkillTree>(), allWeapons, allSkills);

        // Henüz hiçbir adaya gidilmeden alınmış kayıt: sadece oyuncu verisi yüklenir
        if (data.level <= 0)
        {
            ForcePlayerZ(player);
            yield return Fade(0f);
            traveling = false;
            if (loadFirstIslandOnStart) TravelToNext();
            yield break;
        }

        int step = data.level - 1;
        bool useFixedStep = step % 2 == 0;
        int slot = step / 2;   // kaçıncı sabit / rastgele seviye

        IslandTheme theme;
        if (useFixedStep && fixedThemes.Count > 0)
            theme = fixedThemes[Mathf.Min(slot, fixedThemes.Count - 1)];
        else if (data.randomThemeIndex >= 0 && data.randomThemeIndex < randomThemes.Count)
            theme = randomThemes[data.randomThemeIndex];
        else
            theme = randomThemes.Count > 0 ? NextRandomTheme() : null;

        if (theme != null)
        {
            BuildIsland(theme, useFixedStep ? null : PickPlanForRandomStep(slot), player);
            yield return null;
        }

        ForcePlayerZ(player);
        ForceEnemiesZ();
        yield return Fade(0f);
        traveling = false;
    }

    [ContextMenu("Kaydı Sil")]
    void DeleteSave() => SaveSystem.Delete();

#if UNITY_EDITOR
    void OnValidate()
    {
        bool changed = FillWithAssets(allWeapons);
        changed |= FillWithAssets(allSkills);
        if (changed) UnityEditor.EditorUtility.SetDirty(this);
    }

    static bool FillWithAssets<T>(List<T> list) where T : ScriptableObject
    {
        bool changed = list.RemoveAll(a => a == null) > 0;

        foreach (string guid in UnityEditor.AssetDatabase.FindAssets("t:" + typeof(T).Name))
        {
            T asset = UnityEditor.AssetDatabase.LoadAssetAtPath<T>(UnityEditor.AssetDatabase.GUIDToAssetPath(guid));
            if (asset != null && !list.Contains(asset))
            {
                list.Add(asset);
                changed = true;
            }
        }
        return changed;
    }
#endif

    // ---------------- Efekt ----------------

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