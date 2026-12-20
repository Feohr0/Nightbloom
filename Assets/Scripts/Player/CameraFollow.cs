using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;


public class CameraFollow : MonoBehaviour
{
    public Transform Cam;
    [SerializeField] Transform playerTransform;
    bool shaked = false;
    [SerializeField] private float offsety;
    [SerializeField] private float offset;
    [SerializeField] private float smoothness;

    float minY; // kameranın sahne yüklendiğindeki Y seviyesi, bunun altına inmez

    [Header("Focus (boss zoom)")]
    [SerializeField] float focusZoomTime = 0.6f;   // zoom yapma ve geri dönme süresi (her biri)
    Transform focusTarget;
    Camera cam;
    float baseZoom;
    Coroutine focusRoutine;

    public float FocusZoomTime => focusZoomTime;

    [Header("Sınır (arka plan)")]
    [Tooltip("Arka plan objesinin Layer ya da Sorting Layer adı.")]
    [SerializeField] string backgroundLayer = "Background";

    [Header("Bulunanlar (oyun sırasında dolar, elle doldurma)")]
    [SerializeField] List<Renderer> backgrounds = new List<Renderer>();
    [SerializeField] Vector2 cameraMin;   // kameranın gidebileceği en küçük X ve Y
    [SerializeField] Vector2 cameraMax;   // kameranın gidebileceği en büyük X ve Y

    Bounds bounds;       // listedeki tüm arka planları kapsayan alan
    bool hasBounds;
    bool needsSearch = true;
    Vector3 camOffset;    // kameranın bu objeye göre duruşu (sarsıntı hariç)
    float shakeMargin;    // sarsıntı sırasında kenardan bırakılan pay

    public static CameraFollow Instance { get; private set; }
    private void FixedUpdate()
    {
        // Odak varsa (boss zoom) onu, yoksa oyuncuyu takip eder
        Transform followTarget = focusTarget != null ? focusTarget : playerTransform;
        if (followTarget == null) return;

        // Y'yi takip eder ama başlangıç seviyesinin altına düşmez
        float targetY = Mathf.Max(followTarget.position.y, minY);
        float targetX = followTarget.position.x + (focusTarget != null ? 0f : offset);

        Vector3 targetPosition = new Vector3(targetX, targetY, -10f);
        // Hedef de sınırlanır ki kamera kenara yumuşak yaklaşsın
        targetPosition = ClampToBackground(targetPosition);
        transform.position = ClampToBackground(Vector3.Lerp(transform.position, targetPosition, smoothness * Time.deltaTime));
    }

    private void LateUpdate()
    {
        if (needsSearch) FindBackground(false);   // ada henüz kurulmamış olabilir, uyarı verme

        // Zoom (boss odağı) ya da ekran oranı değişince de sınır içinde kalsın
        transform.position = ClampToBackground(transform.position);
    }

    private void OnEnable() => SceneManager.sceneLoaded += OnSceneLoaded;
    private void OnDisable() => SceneManager.sceneLoaded -= OnSceneLoaded;
    void OnSceneLoaded(Scene scene, LoadSceneMode mode) => needsSearch = true;

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }
        Instance = this;

        minY = transform.position.y;

        cam = Cam != null ? Cam.GetComponent<Camera>() : null;
        if (cam == null) cam = GetComponentInChildren<Camera>();
        if (cam == null) cam = Camera.main;
        if (cam != null)
        {
            //baseZoom = GetZoom();
            camOffset = cam.transform.position - transform.position;
        }
    }
    private void Start()
    {
        playerTransform = PlayerController.Instance.transform;
    }
    /// <summary>
    /// Kamerayı hedefe odaklar ve zoom yapar, holdTime saniye sonra oyuncuya geri döner.
    /// zoomFactor: 0.6 = normal görüş alanının %60'ı (küçük değer daha yakın).
    /// </summary>
    /*public void FocusOn(Transform target, float zoomFactor = 0.6f, float holdTime = 2f)
    {
        if (target == null || cam == null) return;

        if (focusRoutine != null) StopCoroutine(focusRoutine);
        focusRoutine = StartCoroutine(FocusRoutine(target, zoomFactor, holdTime));
    }

    IEnumerator FocusRoutine(Transform target, float zoomFactor, float holdTime)
    {
        focusTarget = target;

        yield return ZoomTo(baseZoom * Mathf.Clamp(zoomFactor, 0.2f, 1f), focusZoomTime);
        yield return new WaitForSecondsRealtime(holdTime);

        focusTarget = null;   // takip oyuncuya geri döner
        yield return ZoomTo(baseZoom, focusZoomTime);

        focusRoutine = null;
    }

    IEnumerator ZoomTo(float targetZoom, float time)
    {
        float startZoom = GetZoom();
        float t = 0f;

        while (t < time)
        {
            t += Time.unscaledDeltaTime;
            SetZoom(Mathf.Lerp(startZoom, targetZoom, Mathf.SmoothStep(0f, 1f, t / time)));
            yield return null;
        }

        SetZoom(targetZoom);
    }

    float GetZoom() { return cam.orthographic ? cam.orthographicSize : cam.fieldOfView; }

    void SetZoom(float value)
    {
        if (cam.orthographic) cam.orthographicSize = value;
        else cam.fieldOfView = value;
    }*/

    /// <summary>Kamerayı anında oyuncunun üstüne taşır (ışınlanma sonrası). Alt Y sınırı da yeni konuma göre sıfırlanır.</summary>
    public void SnapToPlayer()
    {
        FindBackground();   // yeni ada kuruldu, sınırlar değişti
        if (playerTransform == null) return;

        Vector3 pos = new Vector3(playerTransform.position.x + offset, playerTransform.position.y, -10f);
        transform.position = ClampToBackground(pos);
        minY = pos.y;
    }

    // ---------------- Arka plan sınırı ----------------

    // Layer'daki tüm arka planları listeye toplar ve kapsadıkları toplam alanı hesaplar
    void FindBackground(bool warn = true)
    {
        needsSearch = false;
        backgrounds.Clear();

        // Güncel adada arka plan varsa onlar, yoksa sahnedekilerin hepsi
        Island island = IslandManager.Instance != null ? IslandManager.Instance.CurrentIsland : null;
        if (island != null)
            AddBackgrounds(island.GetComponentsInChildren<Renderer>());

        if (backgrounds.Count == 0)
            AddBackgrounds(FindObjectsByType<Renderer>(FindObjectsSortMode.None));

        hasBounds = backgrounds.Count > 0;
        if (!hasBounds)
        {
            if (warn) Debug.LogWarning($"CameraFollow: '{backgroundLayer}' layer'ında arka plan bulunamadı, sınır uygulanmıyor.", this);
            return;
        }

        bounds = backgrounds[0].bounds;
        for (int i = 1; i < backgrounds.Count; i++)
            bounds.Encapsulate(backgrounds[i].bounds);

        ReportSize();
    }

    void AddBackgrounds(Renderer[] renderers)
    {
        foreach (Renderer r in renderers)
        {
            if (r.enabled && !(r is ParticleSystemRenderer) && IsBackground(r))
                backgrounds.Add(r);
        }
    }

    bool IsBackground(Renderer r)
    {
        if (string.Equals(r.sortingLayerName, backgroundLayer, StringComparison.OrdinalIgnoreCase)) return true;

        // Layer görselin kendisinde ya da üst objelerinden birinde olabilir
        for (Transform t = r.transform; t != null; t = t.parent)
            if (string.Equals(LayerMask.LayerToName(t.gameObject.layer), backgroundLayer, StringComparison.OrdinalIgnoreCase))
                return true;

        return false;
    }

    // Kamera merkezinin gidebileceği min ve max değerler. Kamera boyutuna dokunmaz.
    void UpdateLimits()
    {
        float halfHeight = cam.orthographicSize + shakeMargin;
        float halfWidth = cam.orthographicSize * cam.aspect + shakeMargin;

        AxisLimits(bounds.min.x, bounds.max.x, halfWidth, out cameraMin.x, out cameraMax.x);
        AxisLimits(bounds.min.y, bounds.max.y, halfHeight, out cameraMin.y, out cameraMax.y);
    }

    static void AxisLimits(float boundsMin, float boundsMax, float half, out float min, out float max)
    {
        min = boundsMin + half;
        max = boundsMax - half;
        if (min > max) min = max = (boundsMin + boundsMax) / 2f;   // arka plan görüntüden küçük: ortala
    }

    Vector3 ClampToBackground(Vector3 position)
    {
        if (!hasBounds || cam == null || !cam.orthographic) return position;

        UpdateLimits();
        position.x = Mathf.Clamp(position.x + camOffset.x, cameraMin.x, cameraMax.x) - camOffset.x;
        position.y = Mathf.Clamp(position.y + camOffset.y, cameraMin.y, cameraMax.y) - camOffset.y;
        return position;
    }

    // Teşhis: arka plan ile kamera görüntüsünün ölçülerini karşılaştırır
    void ReportSize()
    {
        if (cam == null || !cam.orthographic) return;

        float viewHeight = cam.orthographicSize * 2f;
        float viewWidth = viewHeight * cam.aspect;
        UpdateLimits();
        string info = $"CameraFollow: {backgrounds.Count} arka plan, toplam X={bounds.size.x:0.##} Y={bounds.size.y:0.##} | kamera X: {cameraMin.x:0.##}..{cameraMax.x:0.##} Y: {cameraMin.y:0.##}..{cameraMax.y:0.##} | kamera görüntüsü X={viewWidth:0.##} Y={viewHeight:0.##}";

        if (bounds.size.x < viewWidth || bounds.size.y < viewHeight)
            Debug.LogWarning(info + " | arka plan görüntüden küçük, o yönde dışarısı görünür.", this);
        else
            Debug.Log(info, this);
    }

    // Scene penceresinde kameranın kullandığı sınırı sarı kutu olarak gösterir
    void OnDrawGizmos()
    {
        if (!hasBounds) return;
        Gizmos.color = Color.yellow;
        Gizmos.DrawWireCube(bounds.center, bounds.size);
    }

    public void CameraShake()
    {
        if (!shaked)
        {
            StartCoroutine(CameraShaker());
        }
    }

    public IEnumerator CameraShaker(float duration = 0.8f, float magnitude = 0.25f,
                                 float frequency = 4f, float rollAmount = 1f)
    {
        shaked = true;
        shakeMargin = magnitude;
        Vector3 originalPos = Cam.localPosition;
        Quaternion originalRot = Cam.localRotation;
        float elapsed = 0f;
        float seedX = UnityEngine.Random.value * 100f;
        float seedY = UnityEngine.Random.value * 100f;
        float seedR = UnityEngine.Random.value * 100f;

        while (elapsed < duration)
        {
            float t = elapsed / duration;
            float strength = Mathf.SmoothStep(1f, 0f, t);   // yumuşak sönümlenme

            float x = (Mathf.PerlinNoise(seedX, elapsed * frequency) - 0.5f) * 2f;
            float y = (Mathf.PerlinNoise(seedY, elapsed * frequency) - 0.5f) * 2f;
            float r = (Mathf.PerlinNoise(seedR, elapsed * frequency) - 0.5f) * 2f;

            Cam.localPosition = originalPos + new Vector3(x, y, 0f) * (magnitude * strength);
            // Cam.localRotation = originalRot * Quaternion.Euler(0f, 0f, r * rollAmount * strength);

            elapsed += Time.unscaledDeltaTime;
            yield return null;
        }

        Cam.localPosition = originalPos;
        Cam.localRotation = originalRot;
        shaked = false;
        shakeMargin = 0f;
    }
}