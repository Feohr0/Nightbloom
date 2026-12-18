using UnityEngine;

/// <summary>
/// Bir ada teması = adanın tamamı (önceden çizilmiş, tek parça prefab).
/// Project penceresinde sağ tık: Create > Island > Theme
/// </summary>
[CreateAssetMenu(fileName = "NewIslandTheme", menuName = "Island/Theme")]
public class IslandTheme : ScriptableObject
{
    public string themeName;

    [Tooltip("Ekranda çıkacak adanın tamamı. Kökünde Island bileşeni olmalı.")]
    public Island islandPrefab;
}