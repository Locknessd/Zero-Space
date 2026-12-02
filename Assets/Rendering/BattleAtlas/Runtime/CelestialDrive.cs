using UnityEngine;

public sealed class CelestialDrive : MonoBehaviour
{
    public Vector3 localAxis = Vector3.forward;
    public float degreesPerSecond = 4f;
    void Update() => transform.Rotate(localAxis, degreesPerSecond * Time.deltaTime, Space.Self);
}
