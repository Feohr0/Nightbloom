using UnityEngine;

[RequireComponent(typeof(Rigidbody2D))]
public class Collectible : MonoBehaviour
{
    [SerializeField] private GameObject ıcon;
    public Weapon weaponData;
    [SerializeField] private CircleCollider2D coll;
    [SerializeField] private BoxCollider2D groundCollider;
    [SerializeField] private Rigidbody2D rb;
    bool inRange;
    [SerializeField] Inventory inventory;
    PlayerController playerController;
    private bool isCollected = false;

    private void Start()
    {
        coll = GetComponent<CircleCollider2D>();
        groundCollider = GetComponentInChildren<BoxCollider2D>();
        rb = GetComponent<Rigidbody2D>();
        inventory = PlayerController.Instance.inv;

        if (ıcon != null && coll != null)
        {
            float boundY = coll.bounds.max.y + 0.5f;
            float boundX = coll.bounds.center.x;
            ıcon.transform.position = new Vector3(boundX, boundY, ıcon.transform.position.z);
        }
        SetIcon(false);

        if (weaponData == null)
        {
            Debug.LogError("Data is null!!", this);
        }
    }
    private void SetIcon(bool show)
    {
        if (ıcon != null) ıcon.SetActive(show);
    }

    private void OnTriggerEnter2D(Collider2D collision)
    {
        if (isCollected) return;

        if (collision.CompareTag("Player"))
        {
            playerController = collision.GetComponentInParent<PlayerController>();
            inRange = true;
            SetIcon(true);
        }
    }

    private void OnTriggerExit2D(Collider2D collision)
    {
        if (isCollected) return;

        if (collision.CompareTag("Player"))
        {
            inRange = false;
            playerController = null;
            SetIcon(false);
        }
    }

    private void OnColliderEnter2D(BoxCollider2D collision)
    {
        Destroy(rb);
        Destroy(groundCollider);
    }

    private void Update()
    {
        if (isCollected) return;

        if (inRange && playerController != null && playerController.collecting)
        {
            isCollected = true;

            SetIcon(false);
            inventory.AddItem(weaponData);
            if (coll != null) coll.enabled = false;

            Destroy(gameObject);
        }
    }
}