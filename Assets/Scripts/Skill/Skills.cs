using UnityEngine;

/// <summary>
/// Skill verisi (ScriptableObject). Her skill bu sınıftan türer ve Execute'u kendi yazar,
/// bu yüzden skill'ler birbirinden tamamen bağımsızdır.
/// Cooldown ve kilit durumu burada tutulmaz, oyuncudaki SkillTree tutar
/// (ScriptableObject'te tutulursa tüm kullanıcılar için ortak olur ve play modda sıfırlanmaz).
/// </summary>
[CreateAssetMenu(fileName = "NewSkill", menuName = "SkillTree/Skill")]
public class Skills : ScriptableObject
{
    public string skillName;
    public Sprite skillIcon;            // Image değil Sprite: ScriptableObject sahnedeki UI Image'ını tutamaz
    public int unluckCost;
    public float coolDown;
    public GameObject skillVFX;         // kullanım anında oynar
    public AudioClip skillSFX;
    public string animTrigger;          // opsiyonel, boşsa tetiklenmez
    public SkillType skillType;

    public enum SkillType
    {
        Passive,
        Attack,
        Utility
    }

    /// <summary>
    /// Skill'in etkisi. Kullanıldıysa true döndür (cooldown başlar).
    /// Pasif skill'lerde bir şey yapmaz.
    /// </summary>
    public virtual bool Execute(PlayerController player)
    {
        return false;
    }

    /// <summary>Oyuncunun baktığı yöne göre offset uygular (offset.x yönle çarpılır).</summary>
    protected Vector3 GetSpawnPosition(PlayerController player, Vector2 offset)
    {
        Vector2 dir = player.FacingDirection;
        return player.transform.position + new Vector3(offset.x * dir.x, offset.y, 0f);
    }

    protected void PlayFeedback(Vector3 position)
    {
        VFXManager.Play(skillVFX, position);
        if (skillSFX != null) AudioSource.PlayClipAtPoint(skillSFX, position);
    }
}