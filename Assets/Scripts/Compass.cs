using Unity.VectorGraphics;
using UnityEngine;
using UnityEngine.SceneManagement;

public class Compas : MonoBehaviour
{
    [SerializeField] UnityEngine.SceneManagement.Scene[] levels;
   
    public void SpawnIsland()
    {
        if (levels != null)
        {
            int level = Random.Range(0, levels.Length);
            SceneManager.LoadScene(level);
        }

    }
}
