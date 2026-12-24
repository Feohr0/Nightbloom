using System.Collections;
using UnityEngine;

public class Tutorial : MonoBehaviour
{
    [SerializeField] GameObject controlPanel;
    [SerializeField] float showTime = 10f;

    void Start()
    {
        if (controlPanel == null) return;

        controlPanel.SetActive(true);
        StartCoroutine(ShowOff());
    }

    IEnumerator ShowOff()
    {
        yield return new WaitForSeconds(showTime);
        controlPanel.SetActive(false);
    }

    /// <summary>IslandManager ilk adadan sonra çağırır.</summary>
    public void Remove()
    {
        if (controlPanel != null) controlPanel.SetActive(false);
        Destroy(this);
    }
}