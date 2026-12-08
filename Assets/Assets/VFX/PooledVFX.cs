using UnityEngine;

/// <summary>
/// VFXManager'ın havuzladığı efekt objesine otomatik eklenir, elle eklemene gerek yok.
/// Süre dolunca efekti havuza geri gönderir.
/// </summary>
public class PooledVFX : MonoBehaviour
{
    public GameObject SourcePrefab { get; private set; }
    public Vector3 BaseScale { get; private set; }

    VFXManager owner;
    ParticleSystem[] systems;
    TrailRenderer[] trails;
    float autoLifetime;
    float timer;
    bool active;

    internal void Init(GameObject prefab, VFXManager manager, float fallbackLifetime)
    {
        SourcePrefab = prefab;
        owner = manager;
        BaseScale = transform.localScale;

        systems = GetComponentsInChildren<ParticleSystem>(true);
        trails = GetComponentsInChildren<TrailRenderer>(true);

        autoLifetime = fallbackLifetime;

        // Particle System varsa süre otomatik hesaplanır: duration + en uzun parçacık ömrü
        if (systems.Length > 0)
        {
            float max = 0f;
            foreach (ParticleSystem ps in systems)
            {
                var main = ps.main;
                max = Mathf.Max(max, main.duration + main.startLifetime.constantMax);
            }
            autoLifetime = max;
        }
    }

    internal void Begin(float lifetime)
    {
        timer = lifetime > 0f ? lifetime : autoLifetime;
        active = true;

        foreach (ParticleSystem ps in systems)
        {
            ps.Clear(true);
            ps.Play(true);
        }
        foreach (TrailRenderer tr in trails) tr.Clear();
    }

    void Update()
    {
        if (!active) return;

        timer -= Time.deltaTime;
        if (timer <= 0f) Release();
    }

    /// <summary>Efekti süresi dolmadan havuza geri gönderir.</summary>
    public void Release()
    {
        if (!active) return;
        active = false;

        if (owner != null) owner.Return(this);
        else Destroy(gameObject);
    }
}
