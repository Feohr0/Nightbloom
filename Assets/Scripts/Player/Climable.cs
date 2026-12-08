using UnityEngine;

public enum ClimbSide { Left, Right }

[RequireComponent(typeof(Collider2D))]
public class Climable : MonoBehaviour
{
    [Tooltip("Tırmanırken karakterin baktığı yön")]
    public ClimbSide side = ClimbSide.Right;

    [Tooltip("Tırmanmaya başlarken karakteri trigger'ın ortasına hizala (merdiven için kullanışlı)")]
    public bool snapToCenter = false;

    [Header("Direk / Platform")]
    [Tooltip("Tırmanırken oyuncunun içinden geçeceği solid collider'lar (örn. direğin polygon collider'ı). Tırmanma bitince çarpışma geri açılır.")]
    public Collider2D[] ignoreWhileClimbing;

    [Tooltip("Tepeye çıkınca oyuncunun yerleştirileceği nokta (platformun üstü). Boşsa küçük bir sıçrayışla çıkar.")]
    public Transform topExitPoint;

    Collider2D col;

    public bool FacesRight => side == ClimbSide.Right;
    public float CenterX => col.bounds.center.x;

    void Awake() => col = GetComponent<Collider2D>();

    void Reset()
    {
        GetComponent<Collider2D>().isTrigger = true;
    }

    void OnValidate()
    {
        var c = GetComponent<Collider2D>();
        if (c != null && !c.isTrigger) c.isTrigger = true;
    }

    void OnDrawGizmos()
    {
        var c = GetComponent<Collider2D>();
        if (c == null) return;

        Vector3 center = c.bounds.center;
        Vector3 dir = (FacesRight ? Vector3.right : Vector3.left) * 0.6f;

        Gizmos.color = Color.cyan;
        Gizmos.DrawLine(center, center + dir);
        Gizmos.DrawLine(center + dir, center + dir * 0.6f + Vector3.up * 0.15f);
        Gizmos.DrawLine(center + dir, center + dir * 0.6f + Vector3.down * 0.15f);
    }
}