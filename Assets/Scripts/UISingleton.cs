using UnityEngine;

public class UISingleton : MonoBehaviour
{
   public static UISingleton Instance;
    private void Awake()
    {
        if (Instance !=null &&Instance!= this)
        {
            Destroy(gameObject);
            Instance = this;
        }
    }
}
