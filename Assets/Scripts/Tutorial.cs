using System.Collections;
using UnityEngine;
using UnityEngine.PlayerLoop;

public class Tutoraial : MonoBehaviour
{
    [SerializeField] GameObject controlPanel;
    
    void Start()
    {
        if (controlPanel != null && !controlPanel.activeSelf)
        {
            controlPanel.SetActive(true);
        }
    }

    private void Update()
    {
        StartCoroutine(ShowOff());
    }

    IEnumerator ShowOff()
    {
        yield return new WaitForSeconds(10f);
        controlPanel.SetActive(!controlPanel.activeSelf);
    }

}
