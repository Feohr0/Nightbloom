using UnityEngine;

public class CameraAutoFit : MonoBehaviour
{
    public SpriteRenderer backgroundSprite; // Sahnedeki arka plan SpriteRenderer'ı
    private Camera cam;

    void Start()
    {
        cam = GetComponent<Camera>();
        AdjustCameraSize();
    }

    void AdjustCameraSize()
    {
        if (backgroundSprite == null) return;

        float screenRatio = (float)Screen.width / (float)Screen.height;
        float bgSpriteRatio = backgroundSprite.bounds.size.x / backgroundSprite.bounds.size.y;

        // Ekran oranına göre kameranın dikey boyutunu (orthographicSize) ayarla
        if (screenRatio >= bgSpriteRatio)
        {
            cam.orthographicSize = backgroundSprite.bounds.size.x / screenRatio / 2f;
        }
        else
        {
            cam.orthographicSize = backgroundSprite.bounds.size.y / 2f;
        }
    }
}