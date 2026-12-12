using System.Collections.Generic;
using UnityEngine;

public static class LootDropSystem
{
    public static void AwardGold(int minGold = 100, int maxGold = 170, float multiplier = 1f)
    {
        if (PlayerController.Instance == null) return;

        int rawGold = Random.Range(minGold, maxGold + 1);
        int finalGold = Mathf.Max(1, Mathf.RoundToInt(rawGold * multiplier));
        PlayerController.Instance.AddGold(finalGold);
    }

    public static void TryDropLoot(Vector3 dropPosition, float dropChance, bool isBoss = false)
    {
        float effectiveChance = Mathf.Clamp01(isBoss ? Mathf.Max(dropChance, 0.85f) : dropChance);
        if (Random.value > effectiveChance) return;

        GameObject[] lootPrefabs = Resources.LoadAll<GameObject>("Loot");
        if (lootPrefabs == null || lootPrefabs.Length == 0) return;

        var groupedByRarity = new Dictionary<Weapon.Rarity, List<(GameObject prefab, float weight)>>();
        foreach (Weapon.Rarity r in System.Enum.GetValues(typeof(Weapon.Rarity)))
            groupedByRarity[r] = new List<(GameObject, float)>();

        foreach (GameObject prefab in lootPrefabs)
        {
            if (prefab == null) continue;
            Collectible collect = prefab.GetComponent<Collectible>();
            if (collect == null || collect.weaponData == null) continue;

            float itemWeight = Mathf.Max(0.0001f, collect.weaponData.dropWeight);
            groupedByRarity[collect.weaponData.rarity].Add((prefab, itemWeight));
        }

        var availableRarities = new List<(Weapon.Rarity rarity, float chanceWeight)>();
        float totalRarityWeight = 0f;

        foreach (var kvp in groupedByRarity)
        {
            if (kvp.Value.Count == 0) continue;

            float baseRarityChance = GetBaseRarityChance(kvp.Key);
            float bossMult = GetBossRarityMultiplier(kvp.Key, isBoss);
            float w = Mathf.Max(0.0001f, baseRarityChance * bossMult);

            availableRarities.Add((kvp.Key, w));
            totalRarityWeight += w;
        }

        if (availableRarities.Count == 0 || totalRarityWeight <= 0f) return;

        Weapon.Rarity chosenRarity = PickRarity(availableRarities, totalRarityWeight);
        List<(GameObject prefab, float weight)> candidates = groupedByRarity[chosenRarity];

        float totalItemWeight = 0f;
        for (int i = 0; i < candidates.Count; i++)
            totalItemWeight += candidates[i].weight;

        float itemRoll = Random.Range(0f, totalItemWeight);
        for (int i = 0; i < candidates.Count; i++)
        {
            if (itemRoll < candidates[i].weight)
            {
                Object.Instantiate(candidates[i].prefab, dropPosition, Quaternion.identity);
                return;
            }
            itemRoll -= candidates[i].weight;
        }

        Object.Instantiate(candidates[candidates.Count - 1].prefab, dropPosition, Quaternion.identity);
    }

    static Weapon.Rarity PickRarity(List<(Weapon.Rarity rarity, float chanceWeight)> options, float totalWeight)
    {
        float roll = Random.Range(0f, totalWeight);
        for (int i = 0; i < options.Count; i++)
        {
            if (roll < options[i].chanceWeight)
                return options[i].rarity;
            roll -= options[i].chanceWeight;
        }
        return options[options.Count - 1].rarity;
    }

    static float GetBaseRarityChance(Weapon.Rarity rarity)
    {
        switch (rarity)
        {
            case Weapon.Rarity.Common: return 60f;
            case Weapon.Rarity.Rare: return 25f;
            case Weapon.Rarity.Epic: return 11f;
            case Weapon.Rarity.Legendary: return 4f;
            default: return 10f;
        }
    }

    static float GetBossRarityMultiplier(Weapon.Rarity rarity, bool isBoss)
    {
        if (!isBoss) return 1f;

        switch (rarity)
        {
            case Weapon.Rarity.Common: return 0.35f;
            case Weapon.Rarity.Rare: return 1.25f;
            case Weapon.Rarity.Epic: return 2.5f;
            case Weapon.Rarity.Legendary: return 4.5f;
            default: return 1f;
        }
    }
}