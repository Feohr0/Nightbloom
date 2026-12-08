using System;
using System.Collections;
using UnityEngine;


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
        transform.position = Vector3.Lerp(transform.position, targetPosition, smoothness * Time.deltaTime);
    }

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
        if (cam != null) baseZoom = GetZoom();
    }
    private void Start()
    {
        playerTransform = PlayerController.Instance.transform;
    }
    /// <summary>
    /// Kamerayı hedefe odaklar ve zoom yapar, holdTime saniye sonra oyuncuya geri döner.
    /// zoomFactor: 0.6 = normal görüş alanının %60'ı (küçük değer daha yakın).
    /// </summary>
    public void FocusOn(Transform target, float zoomFactor = 0.6f, float holdTime = 2f)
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
    }

    /// <summary>Kamerayı anında oyuncunun üstüne taşır (ışınlanma sonrası). Alt Y sınırı da yeni konuma göre sıfırlanır.</summary>
    public void SnapToPlayer()
    {
        if (playerTransform == null) return;

        Vector3 pos = new Vector3(playerTransform.position.x + offset, playerTransform.position.y, -10f);
        transform.position = pos;
        minY = pos.y;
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
    }
}