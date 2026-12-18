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
    Animator[] animators;
    Renderer[] renderers;
    int[] baseOrders;
    int minBaseOrder;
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
        animators = GetComponentsInChildren<Animator>(true);

        // Sorting'i sonradan ayarlayabilmek için prefab'daki orijinal order değerleri saklanır
        renderers = GetComponentsInChildren<Renderer>(true);
        baseOrders = new int[renderers.Length];
        minBaseOrder = renderers.Length > 0 ? int.MaxValue : 0;
        for (int i = 0; i < renderers.Length; i++)
        {
            baseOrders[i] = renderers[i].sortingOrder;
            minBaseOrder = Mathf.Min(minBaseOrder, baseOrders[i]);
        }

        autoLifetime = fallbackLifetime;

        // Particle System varsa süre otomatik hesaplanır: duration + başlangıç gecikmesi + en uzun parçacık ömrü
        if (systems.Length > 0)
        {
            float max = 0f;
            foreach (ParticleSystem ps in systems)
            {
                var main = ps.main;
                max = Mathf.Max(max, main.duration + MaxOf(main.startDelay) + MaxOf(main.startLifetime));
            }
            autoLifetime = max;
        }
        else
        {
            // Sprite animasyon klibi olan efektlerde süre, Animator'daki en uzun klibin süresidir
            float clipMax = 0f;
            foreach (Animator anim in animators)
            {
                if (anim.runtimeAnimatorController == null) continue;

                float speed = Mathf.Max(0.01f, anim.speed);
                foreach (AnimationClip clip in anim.runtimeAnimatorController.animationClips)
                    clipMax = Mathf.Max(clipMax, clip.length / speed);
            }
            if (clipMax > 0f) autoLifetime = clipMax;
        }
    }

    // Curve / Random Between Two Curves modlarında constantMax güvenilir değildir
    static float MaxOf(ParticleSystem.MinMaxCurve c)
    {
        switch (c.mode)
        {
            case ParticleSystemCurveMode.Constant: return c.constant;
            case ParticleSystemCurveMode.TwoConstants: return c.constantMax;
            default: return c.curveMultiplier;
        }
    }

    /// <summary>
    /// Efektin tüm renderer'larını verilen sorting layer'a taşır ve order'ı verilen değerin üzerine koyar.
    /// Efekt içindeki parçaların birbirine göre sırası korunur.
    /// </summary>
    public void SetSorting(int sortingLayerId, int sortingOrder)
    {
        for (int i = 0; i < renderers.Length; i++)
        {
            if (renderers[i] == null) continue;
            renderers[i].sortingLayerID = sortingLayerId;
            renderers[i].sortingOrder = sortingOrder + (baseOrders[i] - minBaseOrder);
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

        // Havuzdan tekrar çıkan sprite animasyonu her seferinde ilk kareden başlasın
        foreach (Animator a in animators)
        {
            if (a.runtimeAnimatorController == null) continue;
            a.Rebind();
            a.Update(0f);
        }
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