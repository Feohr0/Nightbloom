using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;

/// <summary>
/// Sadece tutorial için. Tüm görseller (E yazısı, konuşma balonu, eşya sprite'ı) çalışma anında
/// kodla oluşturulur ve bu NPC'nin sahnesine bağlanır. Sahne kapanınca kendiliğinden silinir.
/// Canvas ve singleton UI'a hiç dokunmaz, sahnede UI kurman gerekmez.
///
/// Akış: alana gir -> [E] yazısı -> E: balon + eşya -> E: altın düşer, script aktif olur.
/// Alandan çıkınca her şey kapanır.
/// </summary>
[RequireComponent(typeof(Collider2D))]
public class TutorialItemOffer : MonoBehaviour
{
    private enum State { Idle, Prompt, Offering, Done }

    [Header("Konum")]
    [SerializeField] private Transform targetObject;     // Üstünde şeyler çıkacak NPC (boşsa bu obje)
    [SerializeField] private float promptHeight = 1f;    // [E] ve balonun alt kenarı: üst sınırın üstü
    [SerializeField] private float itemGap = 0.3f;       // Eşyanın alt kenarı ile balonun üst kenarı arasındaki boşluk

    [Header("Eşya")]
    [SerializeField] private Sprite itemSprite;          // Inspector'dan atanacak eşya görseli
    [SerializeField] private float itemScale = 1f;
    [SerializeField] private float bobAmplitude = 0.1f;  // 0 yaparsan eşya sabit durur
    [SerializeField] private float bobSpeed = 2f;

    [Header("Konuşma Balonu - Arka Plan")]
    [SerializeField] private Sprite bubbleSprite;
    [SerializeField] private Color bubbleColor = Color.white;
    [SerializeField] private bool useSliced = true;
    [Tooltip("Yazı ile balon kenarı arasındaki boşluk (X: sağ-sol, Y: üst-alt)")]
    [SerializeField] private Vector2 bubblePadding = new Vector2(0.4f, 0.3f);
    [SerializeField] private float maxTextWidth = 6f;

    [Header("Yazı Ayarları")]
    [SerializeField, TextArea] private string dialogueMessage = "I will sell you this for {0} gold.\n[{1}] Satın al";
    [SerializeField] private TMP_FontAsset font;
    [SerializeField] private float fontSize = 4f;
    [SerializeField] private FontStyles fontStyle = FontStyles.Normal;
    [SerializeField] private Color textColor = Color.black;
    [SerializeField] private TextAlignmentOptions alignment = TextAlignmentOptions.Center;
    [SerializeField] private float lineSpacing = 0f;

    [Header("Etkileşim İkonu (E tuşu)")]
    [SerializeField] private Sprite promptSprite;
    [SerializeField] private float promptScale = 1f;

    [Header("Sıralama")]
    [SerializeField] private int sortingOrder = 50;

    [Header("Etkileşim")]
    [SerializeField] private int goldCost = 100;
    [SerializeField] private Key interactKey = Key.E;
    [SerializeField] private string scriptTypeName;

    private State state = State.Idle;
    private int playerContacts;

    private GameObject root;
    private Transform promptIcon;
    private GameObject bubbleRoot;
    private SpriteRenderer bubbleBg;
    private TextMeshPro dialogueText;
    private Transform item;
    private SpriteRenderer itemRenderer;
    private Vector3 itemBasePos;

    private void Awake()
    {
        GetComponent<Collider2D>().isTrigger = true;
        if (targetObject == null) targetObject = transform;
        BuildVisuals();
    }

    private void OnDestroy()
    {
        if (root != null) Destroy(root);
    }
    private void BuildVisuals()
    {
        root = new GameObject("TutorialOfferVisuals");
        SceneManager.MoveGameObjectToScene(root, gameObject.scene);
        if (promptSprite != null)
        {
            var go = new GameObject("PromptIcon");
            go.transform.SetParent(root.transform, false);
            go.transform.localScale = Vector3.one * promptScale;

            var sr = go.AddComponent<SpriteRenderer>();
            sr.sprite = promptSprite;
            sr.sortingOrder = sortingOrder + 1;
            promptIcon = go.transform;
        }

        bubbleRoot = new GameObject("Bubble");
        bubbleRoot.transform.SetParent(root.transform, false);

        if (bubbleSprite != null)
        {
            var bg = new GameObject("Background");
            bg.transform.SetParent(bubbleRoot.transform, false);
            bubbleBg = bg.AddComponent<SpriteRenderer>();
            bubbleBg.sprite = bubbleSprite;
            bubbleBg.color = bubbleColor;
            bubbleBg.sortingOrder = sortingOrder;
            if (useSliced) bubbleBg.drawMode = SpriteDrawMode.Sliced;
        }

        dialogueText = CreateText("Dialogue", bubbleRoot.transform,
            string.Format(dialogueMessage, goldCost, interactKey),
            fontSize, textColor, alignment, sortingOrder + 1);
        dialogueText.fontStyle = fontStyle;
        dialogueText.lineSpacing = lineSpacing;
        if (itemSprite != null)
        {
            var go = new GameObject("Item");
            go.transform.SetParent(root.transform, false);
            go.transform.localScale = Vector3.one * itemScale;

            var sr = go.AddComponent<SpriteRenderer>();
            sr.sprite = itemSprite;
            sr.sortingOrder = sortingOrder + 1;
            item = go.transform;
            itemRenderer = sr;
        }

        HideAll();
    }

    private TextMeshPro CreateText(string objName, Transform parent, string content, float size, Color color, TextAlignmentOptions align, int order)
    {
        var go = new GameObject(objName);
        go.transform.SetParent(parent, false);

        var t = go.AddComponent<TextMeshPro>();
        if (font != null) t.font = font;
        t.text = content;
        t.fontSize = size;
        t.color = color;
        t.alignment = align;
        t.sortingOrder = order;
        t.rectTransform.sizeDelta = new Vector2(maxTextWidth, 2f);
        return t;
    }
    private float LayoutBubble()
    {
        dialogueText.rectTransform.sizeDelta = new Vector2(maxTextWidth, 20f);
        dialogueText.ForceMeshUpdate();

        Vector2 textSize = dialogueText.GetRenderedValues(false);
        Vector2 bubbleSize = textSize + bubblePadding * 2f;

        dialogueText.rectTransform.sizeDelta = new Vector2(maxTextWidth, textSize.y);
        dialogueText.transform.localPosition = new Vector3(0f, bubbleSize.y * 0.5f, 0f);

        if (bubbleBg != null)
        {
            Vector3 bgPos = new Vector3(0f, bubbleSize.y * 0.5f, 0f);

            if (useSliced)
            {
                bubbleBg.size = bubbleSize;
            }
            else
            {
                Vector2 spriteSize = bubbleBg.sprite.bounds.size;
                bubbleBg.transform.localScale = new Vector3(bubbleSize.x / spriteSize.x, bubbleSize.y / spriteSize.y, 1f);
                bgPos -= Vector3.Scale(bubbleBg.sprite.bounds.center, bubbleBg.transform.localScale);
            }
            bubbleBg.transform.localPosition = bgPos;
        }

        return bubbleSize.y;
    }

    private void Update()
    {
        if (state == State.Offering && item != null && bobAmplitude > 0f)
        {
            item.position = itemBasePos + Vector3.up * (Mathf.Sin(Time.time * bobSpeed) * bobAmplitude);
        }

        if (Keyboard.current == null || !Keyboard.current[interactKey].wasPressedThisFrame) return;

        if (state == State.Prompt) ShowOffer();
        else if (state == State.Offering) Buy();
    }

    private void ShowPrompt()
    {
        HideAll();
        state = State.Prompt;
        if (promptIcon != null)
        {
            promptIcon.position = AnchorPos(promptHeight);
            promptIcon.gameObject.SetActive(true);
        }
    }

    private void ShowOffer()
    {
        state = State.Offering;
        if (promptIcon != null) promptIcon.gameObject.SetActive(false);

        Vector3 bubblePos = AnchorPos(promptHeight);
        bubbleRoot.transform.position = bubblePos;
        bubbleRoot.SetActive(true);
        float bubbleHeight = LayoutBubble();

        if (item != null)
        {
            item.gameObject.SetActive(true);
            item.position = new Vector3(bubblePos.x, bubblePos.y, bubblePos.z);
            float bubbleTop = bubbleBg != null ? bubbleBg.bounds.max.y : bubblePos.y + bubbleHeight;
            float bottomOffset = itemRenderer.bounds.min.y - item.position.y;
            float targetY = bubbleTop + itemGap + bobAmplitude - bottomOffset;

            item.position = new Vector3(bubblePos.x, targetY, bubblePos.z);
            itemBasePos = item.position;
        }
    }

    private void Buy()
    {
        PlayerController.Instance.inv.gold -= goldCost;
        ActivateScript();

        HideAll();
        state = State.Done;
    }

    private void ActivateScript()
    {
        if (string.IsNullOrEmpty(scriptTypeName)) return;

        foreach (var b in PlayerController.Instance.GetComponentsInChildren<Behaviour>(true))
        {
            if (b.GetType().Name == scriptTypeName)
            {
                b.enabled = true;
                return;
            }
        }
    }
    private void OnTriggerEnter2D(Collider2D other)
    {
        if (other.GetComponentInParent<PlayerController>() == null) return;

        playerContacts++;
        if (state == State.Idle) ShowPrompt();
    }

    private void OnTriggerExit2D(Collider2D other)
    {
        if (other.GetComponentInParent<PlayerController>() == null) return;

        playerContacts = Mathf.Max(0, playerContacts - 1);
        if (playerContacts > 0) return;

        if (state == State.Prompt || state == State.Offering)
        {
            HideAll();
            state = State.Idle;
        }
    }
    private void HideAll()
    {
        if (promptIcon != null) promptIcon.gameObject.SetActive(false);
        if (bubbleRoot != null) bubbleRoot.SetActive(false);
        if (item != null) item.gameObject.SetActive(false);
    }
    private Vector3 AnchorPos(float height)
    {
        float topY;
        if (targetObject.TryGetComponent(out Collider2D c)) topY = c.bounds.max.y;
        else if (targetObject.TryGetComponent(out Renderer r)) topY = r.bounds.max.y;
        else topY = targetObject.position.y;

        return new Vector3(targetObject.position.x, topY + height, targetObject.position.z);
    }
}