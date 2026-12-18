using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

public interface IHealthBarTarget
{
    bool IsTargetingPlayer { get; }
    float Health01 { get; }
    string BarName { get; }
    int BarPriority { get; }   // büyük olan önce gösterilir (boss > elite > diğerleri)
}

// Ekranın üst ortasındaki düşman can barı. Sahneye eklemeye gerek yok, prefabı kendisi oluşturur.
// Prefab: kökte Canvas (Screen Space - Overlay), altında "Fill" (Image) ve "Name" (Text/TMP).
// Prefabdaki boyutlara ve anchor'lara dokunulmaz, tüm parçalar birlikte ShiftY kadar yukarı kaydırılır.
public class EnemyHealthBar : MonoBehaviour
{
    static readonly List<MonoBehaviour> targets = new List<MonoBehaviour>();
    static EnemyHealthBar instance;

    // Prefab şurada olmalı: Assets/Resources/EnemyHealthBar.prefab
    const string PrefabPath = "EnemyHealthBar";

    // Bar parçalarının hepsi bu kadar yukarı kaydırılır (Canvas birimi, + yukarı, - aşağı).
    // Fill görseli 1920x1080 ve bar çizimi görselin ortasındaysa üst kenara yaklaştırmak için ~480 civarı verilir.
    // Bar hâlâ çok aşağıdaysa artır, çok yukarıdaysa azalt.
    const float ShiftY = 480f;

    GameObject view;
    Image fill;
    Text label;
    TMP_Text tmpLabel;

    public static void Register(MonoBehaviour target)
    {
        if (!targets.Contains(target)) targets.Add(target);

        if (instance == null)
        {
            var go = new GameObject("EnemyHealthBar");
            DontDestroyOnLoad(go);
            instance = go.AddComponent<EnemyHealthBar>();
        }
    }

    public static void Unregister(MonoBehaviour target)
    {
        targets.Remove(target);
    }

    void Awake()
    {
        GameObject prefab = Resources.Load<GameObject>(PrefabPath);
        if (prefab == null)
        {
            Debug.LogWarning("EnemyHealthBar: Assets/Resources/" + PrefabPath + ".prefab bulunamadı, düşman can barı görünmeyecek.");
            return;
        }

        view = Instantiate(prefab, transform);

        if (view.GetComponent<Canvas>() == null)
            Debug.LogWarning("EnemyHealthBar: prefabın kök objesinde Canvas yok, bar görünmeyebilir.");

        // Prefab içindeki objeler isimlerine göre bulunur
        foreach (Transform t in view.GetComponentsInChildren<Transform>(true))
        {
            if (t.name == "Fill") fill = t.GetComponent<Image>();
            else if (t.name == "Name")
            {
                label = t.GetComponent<Text>();
                tmpLabel = t.GetComponent<TMP_Text>();
            }
        }

        if (fill == null)
            Debug.LogWarning("EnemyHealthBar: prefabda 'Fill' adında bir Image yok, bar azalmayacak.");
        else
        {
            fill.type = Image.Type.Filled;
            fill.fillMethod = Image.FillMethod.Horizontal;
            fill.fillOrigin = (int)Image.OriginHorizontal.Left;
        }

        ShiftUp();

        view.SetActive(false);
    }

    // Kökün altındaki tüm parçaları (arka plan, dolgu, isim...) aynı miktarda kaydırır,
    // böylece birbirine göre konumları bozulmaz.
    void ShiftUp()
    {
        if (Mathf.Approximately(ShiftY, 0f)) return;

        foreach (Transform child in view.transform)
        {
            RectTransform rt = child as RectTransform;
            if (rt != null) rt.anchoredPosition += new Vector2(0f, ShiftY);
        }
    }

    void LateUpdate()
    {
        if (view == null) return;

        IHealthBarTarget best = FindTarget();
        view.SetActive(best != null);
        if (best == null) return;

        if (fill != null) fill.fillAmount = Mathf.Clamp01(best.Health01);
        if (label != null) label.text = best.BarName;
        if (tmpLabel != null) tmpLabel.text = best.BarName;
    }

    // Oyuncuyu hedefleyenler arasından önce önceliğe, sonra yakınlığa göre seçer
    static IHealthBarTarget FindTarget()
    {
        PlayerController player = PlayerController.Instance;
        if (player == null || player.playerHp <= 0f) return null;

        IHealthBarTarget best = null;
        float bestDistance = float.MaxValue;

        foreach (MonoBehaviour m in targets)
        {
            if (m == null || !m.isActiveAndEnabled) continue;
            if (!(m is IHealthBarTarget t) || !t.IsTargetingPlayer) continue;

            float distance = Vector2.Distance(m.transform.position, player.transform.position);
            if (best == null || t.BarPriority > best.BarPriority ||
                (t.BarPriority == best.BarPriority && distance < bestDistance))
            {
                best = t;
                bestDistance = distance;
            }
        }

        return best;
    }
}