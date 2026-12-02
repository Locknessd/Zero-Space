using UnityEngine;

[DisallowMultipleComponent]
public sealed class TidalImpeller : MonoBehaviour
{
    [SerializeField] float degreesPerSecond = 9f;

    void Update()
    {
        transform.Rotate(0f, 0f, degreesPerSecond * Time.deltaTime, Space.Self);
    }
}
