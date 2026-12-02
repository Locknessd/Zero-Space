using UnityEngine;

/// <summary>The stamp, impression and sheet share one cycle so the ink appears on contact.</summary>
public sealed class BureauStampPress : MonoBehaviour
{
    [SerializeField] Transform plunger;
    [SerializeField] Transform sheet;
    [SerializeField] Renderer impression;
    [SerializeField, Min(1f)] float period = 5.8f;
    const float Stroke = .78f;
    Vector3 raised;
    Vector3 onDesk;
    float elapsed;

    void Awake()
    {
        raised = plunger.localPosition;
        onDesk = sheet.localPosition;
    }

    void Update()
    {
        elapsed = Mathf.Repeat(elapsed + Time.deltaTime, period);
        float phase = elapsed / period;
        float fall = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(.36f, .43f, phase));
        float lift = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(.49f, .68f, phase));
        plunger.localPosition = raised + Vector3.down * (Stroke * (fall - lift));
        float feed = phase < .84f
            ? Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(.72f, .84f, phase))
            : Mathf.SmoothStep(1f, 0f, Mathf.InverseLerp(.84f, .97f, phase));
        sheet.localPosition = onDesk + Vector3.left * (.66f * feed);
        impression.enabled = phase >= .43f && phase < .84f;
    }
}
