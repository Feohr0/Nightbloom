using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Efekt prefab'larını havuzdan çekip oynatan yönetici.
///
/// Kullanım:
///   VFXManager.Play(slashVfx, pos);                       // prefab ile
///   VFXManager.Play(slashVfx, pos, facingSign);           // yöne göre X'te çevirir (+1 sağ, -1 sol)
///   VFXManager.Play(trailVfx, pos, 0f, transform);        // parent'ı takip eder
///   VFXManager.Play("SlashHit", pos);                     // library'deki id ile
///
/// Sahneye eklemek zorunda değilsin (ilk çağrıda kendini oluşturur) ama library ve prewarm
/// kullanacaksan sahnenin kök objesine ekle.
/// </summary>
public class VFXManager : MonoBehaviour
{
    [System.Serializable]
    public class VFXEntry
    {
        public string id;
        public GameObject prefab;
        [Min(0)] public int prewarm = 0;   // oyun başında önceden hazırlanacak adet
    }

    [Header("Library (opsiyonel, id ile çağırmak için)")]
    [SerializeField] List<VFXEntry> library = new List<VFXEntry>();

    [Header("Havuz")]
    [SerializeField] int maxPerPrefab = 32;          // havuzda bundan fazlası geri dönünce yok edilir
    [SerializeField] float fallbackLifetime = 2f;    // Particle System olmayan efektlerin süresi

    static VFXManager instance;
    static bool quitting;

    readonly Dictionary<string, GameObject> byId = new Dictionary<string, GameObject>();
    readonly Dictionary<GameObject, Queue<PooledVFX>> pools = new Dictionary<GameObject, Queue<PooledVFX>>();
    Transform poolRoot;

    public static VFXManager Instance
    {
        get
        {
            if (instance == null && !quitting)
            {
                instance = FindFirstObjectByType<VFXManager>();
                if (instance == null)
                    instance = new GameObject("VFXManager").AddComponent<VFXManager>();
            }
            return instance;
        }
    }

    void Awake()
    {
        if (instance != null && instance != this)
        {
            Destroy(gameObject);
            return;
        }

        instance = this;
        DontDestroyOnLoad(gameObject);

        poolRoot = new GameObject("VFX Pool").transform;
        poolRoot.SetParent(transform, false);

        foreach (VFXEntry e in library)
        {
            if (e.prefab == null || string.IsNullOrEmpty(e.id)) continue;

            byId[e.id] = e.prefab;
            if (e.prewarm > 0) Prewarm(e.prefab, e.prewarm);
        }
    }

    void OnApplicationQuit()
    {
        quitting = true;
    }

    // ---------------- Static API ----------------

    /// <summary>directionX: +1 sağ, -1 sol, 0 ise prefab'ın kendi yönü korunur.</summary>
    public static PooledVFX Play(GameObject prefab, Vector3 position, float directionX = 0f,
                                 Transform parent = null, float lifetime = -1f)
    {
        return Spawn(prefab, position, Quaternion.identity, directionX, parent, lifetime);
    }

    public static PooledVFX Play(GameObject prefab, Vector3 position, Quaternion rotation,
                                 Transform parent = null, float lifetime = -1f)
    {
        return Spawn(prefab, position, rotation, 0f, parent, lifetime);
    }

    public static PooledVFX Play(string id, Vector3 position, float directionX = 0f,
                                 Transform parent = null, float lifetime = -1f)
    {
        VFXManager m = Instance;
        if (m == null) return null;

        if (!m.byId.TryGetValue(id, out GameObject prefab))
        {
            Debug.LogWarning($"VFXManager: '{id}' id'li efekt library'de yok.");
            return null;
        }

        return Spawn(prefab, position, Quaternion.identity, directionX, parent, lifetime);
    }

    static PooledVFX Spawn(GameObject prefab, Vector3 position, Quaternion rotation,
                           float directionX, Transform parent, float lifetime)
    {
        if (prefab == null) return null;

        VFXManager m = Instance;
        if (m == null) return null;

        return m.SpawnInternal(prefab, position, rotation, directionX, parent, lifetime);
    }

    // ---------------- Havuz ----------------

    PooledVFX SpawnInternal(GameObject prefab, Vector3 position, Quaternion rotation,
                            float directionX, Transform parent, float lifetime)
    {
        PooledVFX vfx = Get(prefab);
        Transform t = vfx.transform;

        t.SetParent(parent, false);
        t.SetPositionAndRotation(position, rotation);

        // Havuzdan geri gelen objenin ölçeği sıfırlanır, sonra yöne göre çevrilir
        Vector3 scale = vfx.BaseScale;
        if (directionX != 0f) scale.x = Mathf.Abs(scale.x) * Mathf.Sign(directionX);
        t.localScale = scale;

        vfx.gameObject.SetActive(true);
        vfx.Begin(lifetime);
        return vfx;
    }

    PooledVFX Get(GameObject prefab)
    {
        if (!pools.TryGetValue(prefab, out Queue<PooledVFX> queue))
        {
            queue = new Queue<PooledVFX>();
            pools[prefab] = queue;
        }

        // Sahne değişiminde ya da parent ile yok edilmiş objeleri atla
        while (queue.Count > 0)
        {
            PooledVFX pooled = queue.Dequeue();
            if (pooled != null) return pooled;
        }

        return CreateNew(prefab);
    }

    PooledVFX CreateNew(GameObject prefab)
    {
        GameObject go = Instantiate(prefab, poolRoot);
        go.SetActive(false);

        PooledVFX pooled = go.GetComponent<PooledVFX>();
        if (pooled == null) pooled = go.AddComponent<PooledVFX>();

        pooled.Init(prefab, this, fallbackLifetime);
        return pooled;
    }

    internal void Return(PooledVFX vfx)
    {
        if (vfx == null) return;

        vfx.gameObject.SetActive(false);

        if (!pools.TryGetValue(vfx.SourcePrefab, out Queue<PooledVFX> queue))
        {
            queue = new Queue<PooledVFX>();
            pools[vfx.SourcePrefab] = queue;
        }

        if (queue.Count >= maxPerPrefab)
        {
            Destroy(vfx.gameObject);
            return;
        }

        vfx.transform.SetParent(poolRoot, false);
        queue.Enqueue(vfx);
    }

    /// <summary>Prefab'dan önceden count adet hazırlar (ilk kullanımda takılma olmasın diye).</summary>
    public void Prewarm(GameObject prefab, int count)
    {
        if (prefab == null) return;

        for (int i = 0; i < count; i++)
            Return(CreateNew(prefab));
    }
}
