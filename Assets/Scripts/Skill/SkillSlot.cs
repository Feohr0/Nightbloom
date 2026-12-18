using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Skill ağacındaki bir UI butonu. Tıklayınca skill'i açar, kilitliyse soluk gösterir,
/// opsiyonel overlay ile cooldown'u gösterir.
/// </summary>
public class SkillSlot : MonoBehaviour
{
    public Skills skill;

    [Header("Görünüm")]
    [SerializeField] Color lockedColor = new Color(0.4f, 0.4f, 0.4f, 1f);
    [SerializeField] Image cooldownOverlay;     // opsiyonel: Image Type = Filled olan bir çocuk

    Button skillButton;
    SkillTree tree;

    private void Awake()
    {
        skillButton = GetComponent<Button>();

        // Sprite bir component değil, GetComponent<Sprite>() hep null döner.
        // İkon artık Skills ScriptableObject'inden geliyor.
        if (skill != null && skill.skillIcon != null)
            skillButton.image.sprite = skill.skillIcon;
    }

    private void OnEnable()
    {
        skillButton.onClick.AddListener(OnClick);
        Bind();
    }

    private void Start()
    {
        Bind(); // OnEnable'da oyuncu henüz oluşmadıysa tekrar dene
    }

    private void OnDisable()
    {
        skillButton.onClick.RemoveListener(OnClick);

        if (tree != null)
        {
            tree.OnChanged -= Refresh;
            tree = null;
        }
    }

    void Bind()
    {
        if (tree != null) return;

        if (PlayerController.Instance != null)
            tree = PlayerController.Instance.GetComponent<SkillTree>();

        if (tree != null)
        {
            tree.OnChanged += Refresh;
            Refresh();
        }
    }

    void OnClick()
    {
        if (tree != null && skill != null)
            tree.TryUnlock(skill);
    }

    void Refresh()
    {
        if (tree == null || skill == null) return;
        skillButton.image.color = tree.IsUnlocked(skill) ? Color.white : lockedColor;
    }

    private void Update()
    {
        if (cooldownOverlay == null || tree == null || skill == null) return;

        cooldownOverlay.fillAmount = (tree.IsUnlocked(skill) && skill.coolDown > 0f)
            ? tree.CooldownRemaining(skill) / skill.coolDown
            : 0f;
    }
}
