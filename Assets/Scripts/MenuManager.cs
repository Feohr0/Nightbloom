using UnityEngine;
using UnityEngine.SceneManagement;

public class MenuManager : MonoBehaviour
{
   public void StartGame()
    {
        SceneManager.GetSceneByBuildIndex(1);
    }

    public void Settings()
    {

    }

    public void Quit()
    {
        Application.Quit();
    }
}
