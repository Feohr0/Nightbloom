using Unity.VectorGraphics;
using UnityEngine;
using UnityEngine.SceneManagement;

public class Compas : MonoBehaviour
{
    [SerializeField] UnityEngine.SceneManagement.Scene[] levels;
   
    public void SpawnIsland()
    {
        IslandManager.Instance.TravelToNext();

    }
}
