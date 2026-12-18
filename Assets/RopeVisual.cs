using UnityEngine;

[RequireComponent(typeof(LineRenderer))]
public class RopeVisual : MonoBehaviour
{
    [SerializeField] Rope rope;
    [SerializeField, Range(6, 40)] int points = 18;
    [Tooltip("İpin çizilen uzunluğu, gerçek uzunluğun kaç katı. 1 = gergin/düz, 1.02-1.06 = esnek ve sarkık.")]
    [SerializeField, Range(1f, 1.2f)] float slack = 1.02f;
    [SerializeField] float gravity = 20f;
    [Tooltip("1'e yakın = uzun süre sallanır, düşük = çabuk durur.")]
    [SerializeField, Range(0.9f, 1f)] float damping = 0.985f;
    [SerializeField, Range(5, 40)] int iterations = 20;
    [Tooltip("Boştayken ipe verilen hafif yan sallanma. 0 = kapalı.")]
    [SerializeField] float wind = 0.8f;

    LineRenderer lr;
    Vector2[] pos, prev;
    bool initialized;

    void Awake()
    {
        lr = GetComponent<LineRenderer>();
        lr.useWorldSpace = true;
        lr.positionCount = points;
        pos = new Vector2[points];
        prev = new Vector2[points];
    }

    void OnEnable() { initialized = false; }

    void LateUpdate()
    {
        if (rope == null) return;

        Vector2 pivot = rope.PivotPoint;
        Vector2 tip = rope.TipPoint;
        float ropeLen = Vector2.Distance(pivot, tip);
        if (ropeLen < 0.01f) return;

        int n = points;
        float seg = ropeLen * slack / (n - 1);

        if (!initialized)
        {
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)(n - 1);
                pos[i] = prev[i] = Vector2.Lerp(pivot, tip, t) + Vector2.right * (0.01f * Mathf.Sin(i));
            }
            initialized = true;
        }

        // Tutunulmuşsa el, ipin tuttuğu noktaya sabitlenir; altı serbest sallanır. Değilse uç, ip ucuna sabitlenir.
        int pinIndex = n - 1;
        Vector2 pinPos = tip;
        if (rope.IsAttached)
        {
            float frac = Mathf.Clamp01(rope.GripLength / ropeLen);
            pinIndex = Mathf.Clamp(Mathf.RoundToInt(frac * (n - 1)), 1, n - 1);
            pinPos = rope.GripPoint;
        }

        float dt = Mathf.Min(Time.deltaTime, 1f / 30f);
        float time = Time.time;

        // Verlet adımı
        for (int i = 1; i < n; i++)
        {
            if (i == pinIndex) continue;
            Vector2 vel = (pos[i] - prev[i]) * damping;
            prev[i] = pos[i];
            Vector2 acc = new Vector2(Mathf.Sin(time * 1.3f + i * 0.45f) * wind, -gravity);
            pos[i] += vel + acc * dt * dt;
        }

        // Mesafe kısıtları
        for (int it = 0; it < iterations; it++)
        {
            pos[0] = pivot;
            pos[pinIndex] = pinPos;

            for (int i = 0; i < n - 1; i++)
            {
                Vector2 d = pos[i + 1] - pos[i];
                float dist = d.magnitude;
                if (dist < 0.0001f) continue;
                Vector2 corr = d * ((dist - seg) / dist) * 0.5f;

                bool aPinned = i == 0 || i == pinIndex;
                bool bPinned = i + 1 == pinIndex;

                if (aPinned && bPinned) continue;
                if (aPinned) pos[i + 1] -= corr * 2f;
                else if (bPinned) pos[i] += corr * 2f;
                else { pos[i] += corr; pos[i + 1] -= corr; }
            }
        }

        pos[0] = pivot;
        pos[pinIndex] = pinPos;
        prev[0] = pos[0];
        prev[pinIndex] = pos[pinIndex];   // sabit noktalar bir sonraki karede hız fırlatmasın

        for (int i = 0; i < n; i++)
            lr.SetPosition(i, pos[i]);
    }
}