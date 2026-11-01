using System.Collections.Generic;
using UnityEngine;

/// <summary>Fixed world geometry and walkable limits for the street panorama.</summary>
[DisallowMultipleComponent]
public sealed class StreetBattleStage : MonoBehaviour
{
    public GameManager battle;
    public Camera battleCamera;
    public MeshFilter panorama;
    public Texture2D texture;
    public Vector3 referenceCameraPosition;
    public Vector3 referenceFocus;
    public float streetWidth;
    public float backWallZ;
    public float frontZ;
    public Vector2 horizontalLimits;
    public Vector2 depthLimits;
    [Min(1f)] public float pairFramingDistance = 5f;
    Transform focusedFighter;

    public Transform FocusedFighter => focusedFighter;

    public Vector3 ClampFighter(Vector3 position)
    {
        position.x = Mathf.Clamp(position.x, horizontalLimits.x, horizontalLimits.y);
        position.z = Mathf.Clamp(position.z, depthLimits.x, depthLimits.y);
        position.y = referenceFocus.y;
        return position;
    }

    public void Follow(Transform fighter)
    {
        focusedFighter = fighter;
    }

    public void PrepareFraming(ref Vector3 midpoint, List<Vector3> points, List<Renderer> owners)
    {
        midpoint.z = referenceFocus.z;
        if (!battle || !battle.leftCombat || !battle.rightCombat)
            return;
        Transform left = battle.leftCombat.Animator.transform;
        Transform right = battle.rightCombat.Animator.transform;
        if (!focusedFighter)
            focusedFighter = left;
        if (Mathf.Abs(left.position.x - right.position.x) <= pairFramingDistance)
            return;

        // Exploring the long street can leave the other fighter off screen.
        // Once they meet, both return to the original combat framing and choreography.
        midpoint.x = focusedFighter.position.x;
        for (int index = points.Count - 1; index >= 0; index--)
        {
            Renderer owner = index < owners.Count ? owners[index] : null;
            if (owner && owner.transform.IsChildOf(focusedFighter))
                continue;
            points.RemoveAt(index);
            if (index < owners.Count)
                owners.RemoveAt(index);
        }
    }

    public Vector3 ClampCamera(Vector3 position)
    {
        // A panorama has a fixed vertical field. Keep its perspective stable while panning along X.
        position.y = referenceCameraPosition.y;
        position.z = referenceCameraPosition.z;
        float depth = Mathf.Max(1f, position.z - backWallZ);
        float halfWidth = depth / Mathf.Max(.5f, Mathf.Abs(battleCamera.transform.forward.z)) *
            Mathf.Tan(battleCamera.fieldOfView * .5f * Mathf.Deg2Rad) * battleCamera.aspect;
        float allowed = Mathf.Max(0f, streetWidth * .5f - halfWidth - .3f);
        position.x = Mathf.Clamp(position.x, referenceFocus.x - allowed, referenceFocus.x + allowed);
        return position;
    }
}
