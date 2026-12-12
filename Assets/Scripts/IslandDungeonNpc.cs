using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;

[RequireComponent(typeof(Collider2D))]
public class IslandDungeonNpc : MonoBehaviour
{
    private enum State { Idle, Nearby, Speaking }

    [Header("Konum ve Tuş")]
    [SerializeField] private Transform anchor;
    [SerializeField] private float heightOffset = 1f;
    [SerializeField] private Key interactKey = Key.E;

    [Header("Zindan Diyaloğu")]
    [SerializeField, TextArea(3, 6)]
    private string dungeonTalk =
        "Adanın derinliklerindeki zindan uzun zamandır mühürlü. İçeri gireceksen tedbirli ol.";

    [Header("Metin Kutusu Görünümü")]
    [SerializeField] private Sprite panelSprite;
    [SerializeField] private Color panelColor = Color.white;
    [SerializeField] private bool sliced = true;
    [SerializeField] private Vector2 padding = new Vector2(0.35f, 0.25f);
    [SerializeField] private float maxWidth = 6.5f;

    [Header("Yazı Ayarları")]
    [SerializeField] private TMP_FontAsset fontAsset;
    [SerializeField] private float fontSize = 3.8f;
    [SerializeField] private FontStyles fontStyle = FontStyles.Normal;
    [SerializeField] private Color textColor = Color.black;
    [SerializeField] private TextAlignmentOptions alignment = TextAlignmentOptions.Center;
    [SerializeField] private float lineSpacing = 0f;
    [SerializeField] private int sortingOrder = 50;

    private State state = State.Idle;
    private int contactCount;

    private GameObject visualRoot;
    private GameObject boxRoot;
    private SpriteRenderer panelRenderer;
    private TextMeshPro messageText;

    private void Awake()
    {
        GetComponent<Collider2D>().isTrigger = true;
        if (anchor == null) anchor = transform;
        CreateVisuals();
    }

    private void OnDestroy()
    {
        if (visualRoot != null) Destroy(visualRoot);
    }

    private void CreateVisuals()
    {
        visualRoot = new GameObject("IslandDungeonNpcVisuals");
        SceneManager.MoveGameObjectToScene(visualRoot, gameObject.scene);

        boxRoot = new GameObject("DungeonDialogueBox");
        boxRoot.transform.SetParent(visualRoot.transform, false);

        if (panelSprite != null)
        {
            var bgGo = new GameObject("Panel");
            bgGo.transform.SetParent(boxRoot.transform, false);
            panelRenderer = bgGo.AddComponent<SpriteRenderer>();
            panelRenderer.sprite = panelSprite;
            panelRenderer.color = panelColor;
            panelRenderer.sortingOrder = sortingOrder;
            if (sliced) panelRenderer.drawMode = SpriteDrawMode.Sliced;
        }

        var textGo = new GameObject("Message");
        textGo.transform.SetParent(boxRoot.transform, false);
        messageText = textGo.AddComponent<TextMeshPro>();
        if (fontAsset != null) messageText.font = fontAsset;
        messageText.text = dungeonTalk;
        messageText.fontSize = fontSize;
        messageText.fontStyle = fontStyle;
        messageText.color = textColor;
        messageText.alignment = alignment;
        messageText.lineSpacing = lineSpacing;
        messageText.sortingOrder = sortingOrder + 1;

        boxRoot.SetActive(false);
    }

    private void ResizeBox()
    {
        if (messageText == null) return;

        messageText.rectTransform.sizeDelta = new Vector2(maxWidth, 20f);
        messageText.ForceMeshUpdate();

        Vector2 textSize = messageText.GetRenderedValues(false);
        Vector2 boxSize = textSize + padding * 2f;

        messageText.rectTransform.sizeDelta = new Vector2(maxWidth, textSize.y);
        messageText.transform.localPosition = new Vector3(0f, boxSize.y * 0.5f, 0f);

        if (panelRenderer == null) return;

        Vector3 bgPos = new Vector3(0f, boxSize.y * 0.5f, 0f);
        if (sliced)
        {
            panelRenderer.size = boxSize;
        }
        else
        {
            Vector2 spriteSize = panelRenderer.sprite.bounds.size;
            panelRenderer.transform.localScale = new Vector3(boxSize.x / spriteSize.x, boxSize.y / spriteSize.y, 1f);
            bgPos -= Vector3.Scale(panelRenderer.sprite.bounds.center, panelRenderer.transform.localScale);
        }

        panelRenderer.transform.localPosition = bgPos;
    }

    private void Update()
    {
        if (state != State.Nearby) return;
        if (Keyboard.current == null || !Keyboard.current[interactKey].wasPressedThisFrame) return;

        state = State.Speaking;
        messageText.text = dungeonTalk;
        boxRoot.transform.position = GetAnchorPos();
        boxRoot.SetActive(true);
        ResizeBox();
    }

    private void OnTriggerEnter2D(Collider2D other)
    {
        if (other.GetComponentInParent<PlayerController>() == null) return;

        contactCount++;
        if (state == State.Idle) state = State.Nearby;
    }

    private void OnTriggerExit2D(Collider2D other)
    {
        if (other.GetComponentInParent<PlayerController>() == null) return;

        contactCount = Mathf.Max(0, contactCount - 1);
        if (contactCount > 0) return;

        boxRoot.SetActive(false);
        state = State.Idle;
    }

    private Vector3 GetAnchorPos()
    {
        float topY;
        if (anchor.TryGetComponent(out Collider2D col)) topY = col.bounds.max.y;
        else if (anchor.TryGetComponent(out Renderer rend)) topY = rend.bounds.max.y;
        else topY = anchor.position.y;

        return new Vector3(anchor.position.x, topY + heightOffset, anchor.position.z);
    }
}