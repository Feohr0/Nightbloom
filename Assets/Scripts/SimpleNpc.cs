using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;

[RequireComponent(typeof(Collider2D))]
public class SimpleNpc : MonoBehaviour
{
    private enum Phase { Hidden, Ready, Open }

    [Header("Hedef ve Konum")]
    [SerializeField] private Transform anchor;
    [SerializeField] private float heightOffset = 1f;
    [SerializeField] private Key triggerKey = Key.E;

    [Header("Metin Kutusu")]
    [SerializeField] private Sprite boxSprite;
    [SerializeField] private Color boxColor = Color.white;
    [SerializeField] private bool slicedBackground = true;
    [SerializeField] private Vector2 padding = new Vector2(0.35f, 0.25f);
    [SerializeField] private float maxWidth = 6f;

    [Header("Metin")]
    [SerializeField, TextArea] private string textContent = "Merhaba!";
    [SerializeField] private TMP_FontAsset fontAsset;
    [SerializeField] private float textSize = 3.8f;
    [SerializeField] private FontStyles textStyle = FontStyles.Normal;
    [SerializeField] private Color textColor = Color.black;
    [SerializeField] private TextAlignmentOptions textAlign = TextAlignmentOptions.Center;
    [SerializeField] private float lineGap = 0f;
    [SerializeField] private int baseOrder = 50;

    private Phase phase = Phase.Hidden;
    private int insideCount;

    private GameObject container;
    private GameObject boxObject;
    private SpriteRenderer boxRenderer;
    private TextMeshPro tmpLabel;

    private void Awake()
    {
        GetComponent<Collider2D>().isTrigger = true;
        if (anchor == null) anchor = transform;
        SetupBox();
    }

    private void OnDestroy()
    {
        if (container != null) Destroy(container);
    }

    private void SetupBox()
    {
        container = new GameObject("NpcTextBoxRoot");
        SceneManager.MoveGameObjectToScene(container, gameObject.scene);

        boxObject = new GameObject("TextBox");
        boxObject.transform.SetParent(container.transform, false);

        if (boxSprite != null)
        {
            var bg = new GameObject("Panel");
            bg.transform.SetParent(boxObject.transform, false);
            boxRenderer = bg.AddComponent<SpriteRenderer>();
            boxRenderer.sprite = boxSprite;
            boxRenderer.color = boxColor;
            boxRenderer.sortingOrder = baseOrder;
            if (slicedBackground) boxRenderer.drawMode = SpriteDrawMode.Sliced;
        }

        var textGo = new GameObject("Content");
        textGo.transform.SetParent(boxObject.transform, false);
        tmpLabel = textGo.AddComponent<TextMeshPro>();
        if (fontAsset != null) tmpLabel.font = fontAsset;
        tmpLabel.text = textContent;
        tmpLabel.fontSize = textSize;
        tmpLabel.fontStyle = textStyle;
        tmpLabel.color = textColor;
        tmpLabel.alignment = textAlign;
        tmpLabel.lineSpacing = lineGap;
        tmpLabel.sortingOrder = baseOrder + 1;

        boxObject.SetActive(false);
    }

    private void FitBox()
    {
        if (tmpLabel == null) return;

        tmpLabel.rectTransform.sizeDelta = new Vector2(maxWidth, 20f);
        tmpLabel.ForceMeshUpdate();

        Vector2 rendered = tmpLabel.GetRenderedValues(false);
        Vector2 totalSize = rendered + padding * 2f;

        tmpLabel.rectTransform.sizeDelta = new Vector2(maxWidth, rendered.y);
        tmpLabel.transform.localPosition = new Vector3(0f, totalSize.y * 0.5f, 0f);

        if (boxRenderer == null) return;

        Vector3 panelPos = new Vector3(0f, totalSize.y * 0.5f, 0f);
        if (slicedBackground)
        {
            boxRenderer.size = totalSize;
        }
        else
        {
            Vector2 rawSize = boxRenderer.sprite.bounds.size;
            boxRenderer.transform.localScale = new Vector3(totalSize.x / rawSize.x, totalSize.y / rawSize.y, 1f);
            panelPos -= Vector3.Scale(boxRenderer.sprite.bounds.center, boxRenderer.transform.localScale);
        }

        boxRenderer.transform.localPosition = panelPos;
    }

    private void Update()
    {
        if (phase != Phase.Ready) return;
        if (Keyboard.current == null || !Keyboard.current[triggerKey].wasPressedThisFrame) return;

        phase = Phase.Open;
        tmpLabel.text = textContent;
        boxObject.transform.position = GetAnchorPoint();
        boxObject.SetActive(true);
        FitBox();
    }

    private void OnTriggerEnter2D(Collider2D other)
    {
        if (other.GetComponentInParent<PlayerController>() == null) return;

        insideCount++;
        if (phase == Phase.Hidden) phase = Phase.Ready;
    }

    private void OnTriggerExit2D(Collider2D other)
    {
        if (other.GetComponentInParent<PlayerController>() == null) return;

        insideCount = Mathf.Max(0, insideCount - 1);
        if (insideCount > 0) return;

        boxObject.SetActive(false);
        phase = Phase.Hidden;
    }

    private Vector3 GetAnchorPoint()
    {
        float topY;
        if (anchor.TryGetComponent(out Collider2D col)) topY = col.bounds.max.y;
        else if (anchor.TryGetComponent(out Renderer rend)) topY = rend.bounds.max.y;
        else topY = anchor.position.y;

        return new Vector3(anchor.position.x, topY + heightOffset, anchor.position.z);
    }
}