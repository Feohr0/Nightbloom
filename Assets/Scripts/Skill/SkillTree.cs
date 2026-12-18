using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>Bir skill'i bir tuşa bağlayan kayıt. Önkoşul yok, tüm skill'ler bağımsız.</summary>
[Serializable]
public class SkillEntry
{
    public Skills skill;
    public bool startUnlocked = false;
    public InputAction input = new InputAction("Skill", InputActionType.Button);

    Action<InputAction.CallbackContext> handler;

    public void Enable(Action<SkillEntry> onPressed, string defaultBinding)
    {
        if (handler != null) return;

        // Inspector'dan tuş atanmadıysa varsayılanı kullan
        if (input.bindings.Count == 0 && !string.IsNullOrEmpty(defaultBinding))
            input.AddBinding(defaultBinding);

        handler = _ => onPressed(this);
        input.performed += handler;
        input.Enable();
    }

    public void Disable()
    {
        if (handler == null) return;
        input.performed -= handler;
        input.Disable();
        handler = null;
    }
}

/// <summary>
/// Oyuncunun üzerine eklenir. Skill puanını, hangi skill'in açık olduğunu ve cooldown'ları tutar.
/// Skills ScriptableObject'leri sadece veri ve davranış içerir, çalışma zamanı durumu burada saklanır.
/// </summary>
[RequireComponent(typeof(PlayerController))]
public class SkillTree : MonoBehaviour
{
    [SerializeField] public int skillPoints = 0;
    [SerializeField] public List<SkillEntry> entries = new List<SkillEntry>();

    public readonly HashSet<Skills> unlocked = new HashSet<Skills>();
    readonly Dictionary<Skills, float> nextUseTime = new Dictionary<Skills, float>();
    PlayerController player;

    public event Action OnChanged;   // UI güncellemek için

    public int SkillPoints => skillPoints;

    void Awake()
    {
        player = GetComponent<PlayerController>();

        foreach (var e in entries)
            if (e.skill != null && e.startUnlocked)
                unlocked.Add(e.skill);
    }

    void OnEnable()
    {
        // Varsayılan tuşlar: 1, 2, 3 ... (Inspector'dan değiştirilebilir)
        for (int i = 0; i < entries.Count; i++)
            entries[i].Enable(OnEntryPressed, "<Keyboard>/" + (i + 1));
    }

    void OnDisable()
    {
        foreach (var e in entries) e.Disable();
    }

    void OnEntryPressed(SkillEntry entry)
    {
        TryUse(entry.skill);
    }

    public void AddPoints(int amount)
    {
        skillPoints += amount;
        OnChanged?.Invoke();
    }

    public bool IsUnlocked(Skills skill)
    {
        return skill != null && unlocked.Contains(skill);
    }

    public float CooldownRemaining(Skills skill)
    {
        if (skill == null || !nextUseTime.TryGetValue(skill, out float next)) return 0f;
        return Mathf.Max(0f, next - Time.time);
    }

    public bool CanUnlock(Skills skill)
    {
        return skill != null && !IsUnlocked(skill) && skillPoints >= skill.unluckCost;
    }

    /// <summary>Skill'i unluckCost kadar puanla açar.</summary>
    public bool TryUnlock(Skills skill)
    {
        if (!CanUnlock(skill)) return false;

        skillPoints -= skill.unluckCost;
        unlocked.Add(skill);
        OnChanged?.Invoke();
        return true;
    }

    /// <summary>Skill açıksa ve cooldown'da değilse çalıştırır.</summary>
    public bool TryUse(Skills skill)
    {
        if (!IsUnlocked(skill)) return false;
        if (CooldownRemaining(skill) > 0f) return false;
        if (!player.CanAct) return false;
        if (!skill.Execute(player)) return false;

        nextUseTime[skill] = Time.time + skill.coolDown;

        if (!string.IsNullOrEmpty(skill.animTrigger) && player.anim != null)
            player.anim.SetTrigger(skill.animTrigger);

        return true;
    }

    public void NotifyChanged()
    {
        OnChanged?.Invoke();
    }
}