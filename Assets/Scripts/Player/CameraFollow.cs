using JetBrains.Annotations;
using System;
using UnityEngine;
using UnityEngine.UIElements;


public class CameraFollow : MonoBehaviour
{
    public Transform Cam;
    [SerializeField]Transform playerTransform;
    [SerializeField] private float offsety;
    [SerializeField] private float offset;
    [SerializeField] private float smoothness;
    public static CameraFollow Instance { get; private set; }
    private void FixedUpdate()
    {
        Vector3 targetPosition = new Vector3(playerTransform.position.x + offset,Cam.position.y, -10f);
        transform.position = Vector3.Lerp(transform.position, targetPosition, smoothness * Time.deltaTime);
    }

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }
        Instance = this;
    }
    private void Start()
    {
        playerTransform = PlayerController.Instance.transform;
    }
    public void CameraShake()
    {
        float xValue = 0.2f;
        float yValue = 0.2f;
        Cam.position = new Vector3(Cam.position.x + xValue, Cam.position.y + yValue, Cam.position.z);
    }
}
