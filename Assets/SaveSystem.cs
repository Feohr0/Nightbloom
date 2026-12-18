using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Kaydedilen ilerleme. Şimdilik sadece seviye bilgisi tutulur; ileride oyuncu verisi
/// (can, envanter vb.) eklemek için bu sınıfa alan eklemen yeterli.
/// </summary>
[Serializable]
public class IslandSaveData
{
    public int version = 1;

    [Tooltip("Bulunulan seviye (1 = manager'ın kurduğu ilk ada).")]
    public int level;

    [Tooltip("Rastgele seviyede kullanılan adanın, Random Themes listesindeki sırası. Sabit seviyede -1.")]
    public int randomThemeIndex = -1;

    [Tooltip("Rastgele havuz sırayla ilerliyorsa (karıştırma kapalı) bir sonraki sıra.")]
    public int sequentialIndex;

    [Tooltip("Karıştırma açıkken torbada kalan adaların Random Themes sırası.")]
    public List<int> bag = new List<int>();

    // Envanter verileri
    public int gold;
    public string equippedWeaponName;
    public List<string> slotWeaponNames = new List<string>();

    // SkillTree verileri
    public int skillPoints;
    public List<string> unlockedSkillNames = new List<string>();
}

/// <summary>
/// Kayıt okuma/yazma. PlayerPrefs içinde JSON olarak tutulur, tüm platformlarda çalışır.
/// Kaydı silmek için: SaveSystem.Delete()  (Editor'da: Edit > Clear All PlayerPrefs)
/// </summary>
public static class SaveSystem
{
    const string Key = "island_save_v1";

    public static bool HasSave => PlayerPrefs.HasKey(Key);

    public static void Save(IslandSaveData data)
    {
        if (data == null) return;

        PlayerPrefs.SetString(Key, JsonUtility.ToJson(data));
        PlayerPrefs.Save();
    }

    public static bool TryLoad(out IslandSaveData data)
    {
        data = null;
        if (!PlayerPrefs.HasKey(Key)) return false;

        try
        {
            data = JsonUtility.FromJson<IslandSaveData>(PlayerPrefs.GetString(Key));
        }
        catch (Exception e)
        {
            Debug.LogWarning("SaveSystem: Kayıt okunamadı, yok sayılıyor. " + e.Message);
            data = null;
        }

        if (data == null || data.bag == null) return false;
        data.slotWeaponNames ??= new List<string>();
        data.unlockedSkillNames ??= new List<string>();
        return true;
    }

    public static void Delete()
    {
        PlayerPrefs.DeleteKey(Key);
        PlayerPrefs.Save();
    }

    /// <summary>
    /// Envanter her değiştiğinde çağrılır (ada geçişi beklenmez). Kayıttaki seviye bilgisine dokunmaz.
    /// Henüz kayıt yoksa level = 0 olan yeni bir kayıt açar.
    /// </summary>
    public static void SaveInventory(Inventory inventory)
    {
        PlayerController player = PlayerController.Instance;
        SkillTree skillTree = player != null ? player.GetComponent<SkillTree>() : null;

        if (!TryLoad(out IslandSaveData data)) data = new IslandSaveData();

        CapturePlayerData(data, player, inventory, skillTree);
        Save(data);
    }

    public static void CapturePlayerData(IslandSaveData data, PlayerController player, Inventory inventory, SkillTree skillTree)
    {
        if (data == null) return;

        // Altın PlayerController'da tutuluyor (AddGold oraya yazıyor)
        if (player != null) data.gold = player.gold;
        else if (inventory != null) data.gold = inventory.gold;

        if (inventory != null)
        {
            data.equippedWeaponName = inventory.equippedWeapon != null && inventory.equippedWeapon.Weapon != null
                ? inventory.equippedWeapon.Weapon.name
                : string.Empty;

            data.slotWeaponNames.Clear();
            if (inventory.slots != null)
            {
                for (int i = 0; i < inventory.slots.Length; i++)
                {
                    Weapon w = inventory.slots[i] != null ? inventory.slots[i].weapon : null;
                    data.slotWeaponNames.Add(w != null ? w.name : string.Empty);
                }
            }
        }

        if (skillTree != null)
        {
            data.skillPoints = skillTree.skillPoints;
            data.unlockedSkillNames.Clear();

            foreach (Skills skill in skillTree.unlocked)
                if (skill != null) data.unlockedSkillNames.Add(skill.name);
        }
    }

    public static void ApplyPlayerData(
        IslandSaveData data,
        PlayerController player,
        Inventory inventory,
        SkillTree skillTree,
        IEnumerable<Weapon> allWeapons,
        IEnumerable<Skills> allSkills)
    {
        if (data == null) return;

        Dictionary<string, Weapon> weaponLookup = new Dictionary<string, Weapon>();
        if (allWeapons != null)
        {
            foreach (Weapon w in allWeapons)
            {
                if (w != null && !weaponLookup.ContainsKey(w.name))
                    weaponLookup.Add(w.name, w);
            }
        }

        if (player != null) player.gold = data.gold;

        if (inventory != null)
        {
            inventory.gold = data.gold;

            Weapon Find(string weaponName)
            {
                if (string.IsNullOrEmpty(weaponName)) return null;
                if (weaponLookup.TryGetValue(weaponName, out Weapon found)) return found;
                Debug.LogWarning($"SaveSystem: '{weaponName}' silahı All Weapons listesinde yok, yüklenemedi.");
                return null;
            }

            Weapon[] slotWeapons = new Weapon[data.slotWeaponNames.Count];
            for (int i = 0; i < slotWeapons.Length; i++)
                slotWeapons[i] = Find(data.slotWeaponNames[i]);

            inventory.Restore(Find(data.equippedWeaponName), slotWeapons);
        }

        if (skillTree != null)
        {
            skillTree.skillPoints = data.skillPoints;
            skillTree.unlocked.Clear();

            HashSet<string> unlockedSet = data.unlockedSkillNames != null
                ? new HashSet<string>(data.unlockedSkillNames)
                : new HashSet<string>();

            if (allSkills != null)
            {
                foreach (Skills sk in allSkills)
                {
                    if (sk != null && unlockedSet.Contains(sk.name))
                        skillTree.unlocked.Add(sk);
                }
            }

            if (skillTree.entries != null)
            {
                for (int i = 0; i < skillTree.entries.Count; i++)
                {
                    SkillEntry entry = skillTree.entries[i];
                    if (entry != null && entry.skill != null && (entry.startUnlocked || unlockedSet.Contains(entry.skill.name)))
                        skillTree.unlocked.Add(entry.skill);
                }
            }

            skillTree.NotifyChanged();
        }
    }
}