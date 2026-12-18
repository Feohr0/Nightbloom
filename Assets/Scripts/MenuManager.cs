using UnityEngine;
using UnityEngine.SceneManagement;

public class MenuManager : MonoBehaviour
{
   public void StartGame()
    {
        SceneManager.LoadScene("Tutorial");
    }

    public void NewGame()
    {
        PlayerPrefs.DeleteAll();
        SceneManager.LoadScene("Tutorial");
    }
    public void Settings()
    {

    }

    public void Quit()
    {
        Application.Quit();
    }
}
