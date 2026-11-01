using FrankRetarget;
using UnityEngine;

public static partial class BattleImageSceneSetup
{
    static void CheckStreetExploration(GameManager game, StreetBattleStage stage,
        StreetBattleMovement movement, FrankCinematicCamera director)
    {
        var camera = stage.battleCamera;
        Transform left = game.leftCombat.Animator.transform;
        Transform right = game.rightCombat.Animator.transform;
        Vector3 leftOrigin = left.position;
        Vector3 rightOrigin = right.position;
        Quaternion leftRotation = left.rotation;
        Quaternion rightRotation = right.rotation;
        Capture(camera, "Street_Center.png", 1280, 720, StreetOutput);
        Vector3 cameraOrigin = camera.transform.position;
        for (int index = 0; index < 150; index++)
            movement.TryMove(PlayerUI.Side.Left, Vector2.left, 1f / 60f);
        director.Apply(0, true);
        Require(Vector3.Distance(left.position, leftOrigin) > 5f &&
            Mathf.Abs(camera.transform.position.x - cameraOrigin.x) > 2f, "The street did not scroll past the camera.");
        for (int index = 0; index < 200; index++)
            movement.TryMove(PlayerUI.Side.Left, Vector2.up, 1f / 60f);
        director.Apply(0, true);
        float farHeight = ReferenceHeight(camera, left.position);
        Capture(camera, "Street_Far.png", 1280, 720, StreetOutput);
        for (int index = 0; index < 240; index++)
            movement.TryMove(PlayerUI.Side.Left, Vector2.down, 1f / 60f);
        director.Apply(0, true);
        float nearHeight = ReferenceHeight(camera, left.position);
        Require(nearHeight > farHeight * 1.12f, "Moving in depth did not produce perspective size changes.");
        Capture(camera, "Street_Near.png", 1280, 720, StreetOutput);
        for (int index = 0; index < 240; index++)
            movement.TryMove(PlayerUI.Side.Left, Vector2.up, 1f / 60f);
        for (int end = 0; end < 2; end++)
        {
            Vector2 input = end == 0 ? Vector2.left : Vector2.right;
            for (int index = 0; index < 900; index++)
                movement.TryMove(PlayerUI.Side.Left, input, .04f);
            director.Apply(0, true);
            float limit = end == 0 ? stage.horizontalLimits.y : stage.horizontalLimits.x;
            Require(Mathf.Abs(left.position.x - limit) < .01f, "A fighter exceeded the end of the street.");
            VerifyStreetCoverage(camera, stage);
            Capture(camera, end == 0 ? "Street_LeftEnd.png" : "Street_RightEnd.png", 1280, 720, StreetOutput);
        }
        movement.StopWalking();
        left.SetPositionAndRotation(leftOrigin, leftRotation);
        right.SetPositionAndRotation(rightOrigin, rightRotation);
        stage.Follow(left);
        director.ResetView();
        director.Apply(0, true);
        Capture(camera, "Street_4x3.png", 960, 720, StreetOutput);
    }

    static float ReferenceHeight(Camera camera, Vector3 position)
    {
        return Mathf.Abs(camera.WorldToViewportPoint(position + Vector3.up * 1.5f).y -
            camera.WorldToViewportPoint(position).y);
    }
}
