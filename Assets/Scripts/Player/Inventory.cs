using System;
using System.Collections;
using UnityEngine;
using UnityEngine.UI;

public class Inventory : MonoBehaviour
{
    [SerializeField] private Weapon[] weapons = new Weapon[9];
    public InventorySlot[] slots = new InventorySlot[9];
    [SerializeField] private Button[] inventorySlots = new Button[9];
    [HideInInspector] public InventorySlot activeSlot;
    public WeaponSlot equippedWeapon;
    public Transform hand;
    public GameObject usedWeapon;
    PlayerCombat combat;
    public int gold;
    private int slcIndex = -1;
    void Start()
    {
        for (int i = 0; i < slots.Length; i++)
        {
            int index = i;
            Button slotButton = slots[i].GetComponent<Button>();
            if (slotButton != null)
            {
                slotButton.onClick.AddListener(() => OnSlotClicked(index));
            }
            slots[i].SetSelected(false);
        }
    }

    private void Awake()
    {
        combat = GetComponent<PlayerCombat>();
    }
    void OnSlotClicked(int clickedIndex)
    {
        for (int i = 0; i < slots.Length; i++)
        {
            bool isSelected = (i == clickedIndex);
            slots[i].SetSelected(isSelected);

            if (isSelected == true)
            {
                activeSlot = slots[i];
                slcIndex = i;
            }
        }
    }
    private void OnDisable()
    {
        ClearSelection();
    }
    public void ClearSelection()
    {
        for (int i = 0; i < slots.Length; i++)
        {
            slots[i].SetSelected(false);
        }
    }
    public int GetFirstEmptySlotIndex()
    {
        for (int i = 0; i < weapons.Length; i++)
        {
            if (weapons[i] == null)
            {
                return i;
            }
        }
        return -1;
    }

    public void AddItem(Weapon newWeapon)
    {
        PlaceItem(newWeapon);
    }

    // Silahı ele ya da ilk boş yuvaya koyar
    private void PlaceItem(Weapon newWeapon)
    {
        // TEŞHİS: kimin çağırdığını ve elin durumunu Console'a yazar. Sorunu bulunca sil.
        Debug.Log($"AddItem: {newWeapon.name} | elde: {(equippedWeapon.Weapon != null ? equippedWeapon.Weapon.name : "BOŞ")}\n{Environment.StackTrace}");

        if (equippedWeapon.Weapon == null)
        {
            equippedWeapon.Weapon = newWeapon;
            equippedWeapon.weaponImage.sprite = newWeapon.weaponIcon;
            equippedWeapon.weaponModel = newWeapon.weaponModel;

            if (usedWeapon != null) Destroy(usedWeapon);

            if (equippedWeapon.weaponModel == null)
            {
                Debug.LogError($"'{newWeapon.name}' Weapon asset'inde weaponModel atanmamış, elde model oluşmaz!", newWeapon);
                return;
            }
            if (hand == null)
            {
                Debug.LogError("Inventory üzerinde 'hand' atanmamış, elde model oluşmaz!", this);
                return;
            }

            usedWeapon = Instantiate(equippedWeapon.weaponModel, hand.position, equippedWeapon.weaponModel.transform.rotation);
            usedWeapon.transform.SetParent(hand);
            MakeHeldModelInert(usedWeapon);

            // TEŞHİS: model oluştu mu, nerede, görünür mü? Sorunu bulunca sil.
            Debug.Log($"[Elde Spawn] model: {usedWeapon.name} | hand: {hand.name} | dünya konumu: {usedWeapon.transform.position} | " +
                      $"lossyScale: {usedWeapon.transform.lossyScale} | renderer sayısı: {usedWeapon.GetComponentsInChildren<Renderer>(true).Length} | " +
                      $"aktif: {usedWeapon.activeInHierarchy}", usedWeapon);
            StartCoroutine(CheckHeldModel(usedWeapon));

            equippedWeapon.Timer();
            combat.CalculateRange(usedWeapon);
            return;
        }
        for (int i = 0; i < slots.Length; i++)
        {
            if (weapons[i] == null)
            {
                weapons[i] = newWeapon;
                slots[i].weapon = newWeapon;
                slots[i].slotSprite.sprite = newWeapon.weaponIcon;
                slots[i].slotSprite.gameObject.SetActive(true);
                slots[i].slotSprites.SetActive(true);
                return;
            }
        }
    }

    /// <summary>Kayıttan envanteri ve eldeki silahı geri kurar.</summary>
    public void Restore(Weapon equipped, Weapon[] slotWeapons)
    {
        for (int i = 0; i < slots.Length; i++)
        {
            Weapon w = slotWeapons != null && i < slotWeapons.Length ? slotWeapons[i] : null;
            if (i < weapons.Length) weapons[i] = w;   // AddItem boş yuvayı bu diziden buluyor

            InventorySlot slot = slots[i];
            if (slot == null) continue;

            slot.weapon = w;
            if (slot.slotSprite != null)
            {
                slot.slotSprite.sprite = w != null ? w.weaponIcon : null;
                slot.slotSprite.gameObject.SetActive(w != null);
            }
            if (slot.slotSprites != null) slot.slotSprites.SetActive(w != null);
            slot.SetSelected(false);
        }
        activeSlot = null;
        slcIndex = -1;

        if (usedWeapon != null) Destroy(usedWeapon);
        usedWeapon = null;

        if (equippedWeapon == null) return;

        equippedWeapon.Weapon = equipped;
        equippedWeapon.weaponModel = equipped != null ? equipped.weaponModel : null;
        if (equippedWeapon.weaponImage != null)
            equippedWeapon.weaponImage.sprite = equipped != null ? equipped.weaponIcon : null;

        if (equippedWeapon.weaponModel == null || hand == null) return;

        usedWeapon = Instantiate(equippedWeapon.weaponModel, hand.position, equippedWeapon.weaponModel.transform.rotation);
        usedWeapon.transform.SetParent(hand);
        MakeHeldModelInert(usedWeapon);
        equippedWeapon.Timer();
        combat.CalculateRange(usedWeapon);
    }

    // Elde duran model yerden toplanabilir bir obje (Collectible) olarak kalmasın:
    // kendini toplamasın, fizik uygulanıp elden düşmesin.
    private void MakeHeldModelInert(GameObject model)
    {
        foreach (var c in model.GetComponentsInChildren<Collectible>(true))
        {
            c.enabled = false;
        }
        foreach (var body in model.GetComponentsInChildren<Rigidbody2D>(true))
        {
            body.simulated = false;
        }
    }

    // TEŞHİS: Model oluşup sonra başka bir şey tarafından yok edildi mi?
    private IEnumerator CheckHeldModel(GameObject model)
    {
        yield return new WaitForSeconds(0.5f);
        if (model == null)
            Debug.LogWarning("[Elde Spawn] 0.5 sn sonra model YOK: oluştu ama bir şey onu yok etti.", this);
        else
            Debug.Log($"[Elde Spawn] 0.5 sn sonra model VAR | konum: {model.transform.position} | aktif: {model.activeInHierarchy}", this);
    }

    public void RemoveItem()
    {
        if (activeSlot != null && activeSlot.weapon != null)
        {
            if (slcIndex != -1)
            {
                weapons[slcIndex] = null;
            }

            activeSlot.weapon = null;
            activeSlot.slotSprite.sprite = null;
            activeSlot.slotSprite.gameObject.SetActive(false);

            activeSlot.SetSelected(false);
            activeSlot = null;
            slcIndex = -1;
            SaveSystem.SaveInventory(this);
        }
    }

    /// <summary>
    /// Equip butonu: seçili envanter yuvasındaki silahı equipped slota koyar ve eldeki silah yapar.
    /// Equipped slot doluysa eski silah seçili yuvaya geçer (takas), boşsa yuva boşalır.
    /// </summary>
    public void Equip()
    {
        if (activeSlot == null || activeSlot.weapon == null) return;
        if (slcIndex < 0 || slcIndex >= weapons.Length) return;
        if (equippedWeapon == null) return;

        Weapon incoming = activeSlot.weapon;
        Weapon outgoing = equippedWeapon.Weapon;   // elde silah yoksa null

        // 1) Yeni silah equipped slota geçer
        equippedWeapon.Weapon = incoming;
        equippedWeapon.weaponModel = incoming.weaponModel;
        if (equippedWeapon.weaponImage != null)
            equippedWeapon.weaponImage.sprite = incoming.weaponIcon;

        // 2) Envanter yuvası: eski silahı alır, eldeki yoksa boşalır
        weapons[slcIndex] = outgoing;   // AddItem boş yuvayı bu diziden buluyor
        activeSlot.weapon = outgoing;
        if (activeSlot.slotSprite != null)
        {
            activeSlot.slotSprite.sprite = outgoing != null ? outgoing.weaponIcon : null;
            activeSlot.slotSprite.gameObject.SetActive(outgoing != null);
        }
        if (activeSlot.slotSprites != null) activeSlot.slotSprites.SetActive(outgoing != null);

        activeSlot.SetSelected(false);
        activeSlot = null;
        slcIndex = -1;

        // 3) Eldeki modeli yenisiyle değiştir
        SpawnHeldModel(outgoing == null);

        SaveSystem.SaveInventory(this);
    }

    // Eski buton bağlantıları bozulmasın diye aynı işi yapar
    public void SwapItem()
    {
        Equip();
    }

    // Eldeki eski modeli kaldırıp equipped silahın modelini ele oluşturur
    private void SpawnHeldModel(bool startTimer)
    {
        if (usedWeapon != null) Destroy(usedWeapon);
        usedWeapon = null;

        if (equippedWeapon.weaponModel == null)
        {
            Debug.LogError($"'{equippedWeapon.Weapon.name}' Weapon asset'inde weaponModel atanmamış, elde model oluşmaz!", equippedWeapon.Weapon);
            return;
        }
        if (hand == null)
        {
            Debug.LogError("Inventory üzerinde 'hand' atanmamış, elde model oluşmaz!", this);
            return;
        }

        usedWeapon = Instantiate(equippedWeapon.weaponModel, hand.position, equippedWeapon.weaponModel.transform.rotation);
        usedWeapon.transform.SetParent(hand);
        MakeHeldModelInert(usedWeapon);

        if (startTimer) equippedWeapon.Timer();   // PlaceItem'daki gibi: sadece el boşken ilk kez silah geldiğinde
        combat.CalculateRange(usedWeapon);
    }
}