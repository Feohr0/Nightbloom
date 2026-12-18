using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using UnityEngine.UI;

public class Trader : MonoBehaviour
{
    [SerializeField] GameObject shopUI;
    PlayerController playerController;
    Inventory inv;
    private int slcIndex = -1;
    [SerializeField] GameObject sellUI;
    [SerializeField] GameObject buyUI;
    [SerializeField] private Weapon[] weapons = new Weapon[9];
    public InventorySlot[] sslots = new InventorySlot[9];
    public InventorySlot[] selots = new InventorySlot[9];
    [SerializeField] private Button[] shopSlots = new Button[9];
    [SerializeField] private Button[] sellSlots = new Button[9];
    [HideInInspector] public InventorySlot activeSlot;

    public List<GameObject> currentShopItems = new List<GameObject>();
    public int shopSlotCount = 9;

    private void Start()
    {
        shopUI.SetActive(false);
        playerController = PlayerController.Instance;
        inv = playerController.inv;

        RestockShop();
        for (int i = 0; i < sslots.Length; i++)
        {
            int index = i;
            Button slotButton = sslots[i].GetComponent<Button>();
            if (slotButton != null)
            {
                slotButton.onClick.AddListener(() => OnSlotClicked(index));
            }
            sslots[i].SetSelected(false);
        }
    }

    private void OnDisable()
    {
        ClearSelection();
    }

    public void ClearSelection()
    {
        for (int i = 0; i < sslots.Length; i++)
        {
            sslots[i].SetSelected(false);
        }
    }

    void OnSlotClicked(int clickedIndex)
    {
        for (int i = 0; i < sslots.Length; i++)
        {
            bool isSelected = (i == clickedIndex);
            sslots[i].SetSelected(isSelected);

            if (isSelected == true)
            {
                activeSlot = sslots[i];
                slcIndex = i;
            }
        }
    }

    public void RestockShop()
    {
        currentShopItems.Clear();
        for (int i = 0; i < weapons.Length; i++)
        {
            weapons[i] = null;
        }

        GameObject[] allLoot = Resources.LoadAll<GameObject>("Loot");
        if (allLoot.Length == 0) return;

        Dictionary<GameObject, float> lootPool = new Dictionary<GameObject, float>();
        float totalWeight = 0f;

        foreach (GameObject lootPrefab in allLoot)
        {
            Collectible collect = lootPrefab.GetComponent<Collectible>();
            if (collect != null && collect.weaponData != null)
            {
                float weight = collect.weaponData.dropWeight;
                lootPool.Add(lootPrefab, weight);
                totalWeight += weight;
            }
            else
            {
                Debug.LogWarning(lootPrefab.name + " objesinde Weapon Data eksik!");
            }
        }

        if (totalWeight <= 0) return;
        int maxSlotsToFill = Mathf.Min(shopSlotCount, weapons.Length);

        for (int i = 0; i < maxSlotsToFill; i++)
        {
            float randomValue = UnityEngine.Random.Range(0, totalWeight);

            foreach (KeyValuePair<GameObject, float> item in lootPool)
            {
                if (randomValue < item.Value)
                {
                    currentShopItems.Add(item.Key);
                    Collectible selectedCollect = item.Key.GetComponent<Collectible>();
                    if (selectedCollect != null)
                    {
                        weapons[i] = selectedCollect.weaponData;
                        // sslots[i].AddItem(weapons[i]); 
                    }
                    lootPool.Remove(item.Key);
                    totalWeight -= item.Value;
                    break;
                }
                randomValue -= item.Value;
            }
            if (totalWeight <= 0) break;
        }

        Debug.Log($"Mağaza yenilendi! Slotlara {currentShopItems.Count} adet silah yerleştirildi.");
    }
  public void UIMode()
    {
        if (sellUI.activeSelf && !buyUI.activeSelf)
        {
            buyUI.SetActive(true);
            sellUI.SetActive(false);
        }
        if (buyUI.activeSelf && !sellUI.activeSelf)
        {
            sellUI.SetActive(true);
            buyUI.SetActive(false);
        }
    }
 
    public void BuyItem()
    {
        if (activeSlot == null || activeSlot.weapon == null) return;

        int cost = activeSlot.weapon.buyCost;

        int emptySlot = playerController.inv.GetFirstEmptySlotIndex();
        if (playerController.inv.gold >= activeSlot.weapon.buyCost && emptySlot >=0)
        {
            playerController.inv.gold -= cost;
            playerController.inv.AddItem(activeSlot.weapon);
            activeSlot=null;
            weapons[slcIndex] = null;
        }
    }

    public void SellItem()
    {
        if (activeSlot == null || activeSlot.weapon == null) return;

        int sellPrice = activeSlot.weapon.sellCost;
        playerController.inv.gold += sellPrice;
        playerController.inv.slots[slcIndex] = null;
        ClearSelection();
    }
    private void OnTriggerEnter2D(Collider2D collision)
    {
        if (collision == null) return;
        if (collision.CompareTag("Player"))
        {
            SellSlotSetter();
        }
    }
    void SellSlotSetter()
    {
        for (int i = 0; i < selots.Length;i++)
        {
            selots[i] = playerController.inv.slots[i];
        }
        return;
    }
}