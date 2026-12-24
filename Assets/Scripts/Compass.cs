using Unity.VectorGraphics;
using UnityEngine;
using UnityEngine.SceneManagement;

public class Compas : MonoBehaviour
{
    [SerializeField] UnityEngine.SceneManagement.Scene[] levels;

    public bool SpawnIsland()
    {
        return IslandManager.Instance.TravelToNext();
    }
}
