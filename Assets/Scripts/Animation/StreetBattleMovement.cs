using UnityEngine;
using UnityEngine.EventSystems;
#if ENABLE_INPUT_SYSTEM && !ENABLE_LEGACY_INPUT_MANAGER
using UnityEngine.InputSystem;
#endif

/// <summary>Local exploration controls; queued battles retain ownership of both fighters.</summary>
[DefaultExecutionOrder(11000)]
[DisallowMultipleComponent]
public sealed class StreetBattleMovement : MonoBehaviour
{
    public GameManager battle;
    public StreetBattleStage stage;
    [Min(.1f)] public float walkSpeed = 2.8f;
    [Range(.1f, 1f)] public float depthSpeed = .65f;
    [Min(.1f)] public float turningSpeed = 14f;
    [Min(.1f)] public float minimumSeparation = .65f;
    public bool allowDepthMovement = true;

    public bool CanExplore => Application.isPlaying && battle && stage && battle.IsReadyForBattleEvents &&
        battle.IsCharacterSelectionAvailable && battle.enableLocalInputTesting && !battle.IsEventQueueBusy &&
        !battle.IsAnimationTestMode && battle.leftCombat && battle.rightCombat &&
        !battle.leftCombat.IsBusy && !battle.rightCombat.IsBusy &&
        (!WebSocketManager.Instance || !WebSocketManager.Instance.IsFrontendControlled);

    void Update()
    {
        if (!CanExplore || EditingText())
        {
            StopWalking();
            return;
        }
        Vector2 left = ReadInput(true);
        Vector2 right = ReadInput(false);
        TryMove(PlayerUI.Side.Left, left, Time.deltaTime);
        TryMove(PlayerUI.Side.Right, right, Time.deltaTime);
    }

    public bool TryMove(PlayerUI.Side side, Vector2 input, float deltaTime)
    {
        if (!CanExplore || !float.IsFinite(deltaTime) || deltaTime <= 0f)
            return false;
        var fighter = side == PlayerUI.Side.Left ? battle.leftCombat : battle.rightCombat;
        var other = side == PlayerUI.Side.Left ? battle.rightCombat : battle.leftCombat;
        if (fighter.IsDead)
            return false;
        input = Vector2.ClampMagnitude(input, 1f);
        if (!allowDepthMovement)
            input.y = 0f;
        if (input.sqrMagnitude < .001f)
        {
            SetWalking(side, false);
            return false;
        }

        Transform model = fighter.Animator.transform;
        Vector3 direction = stage.battleCamera.transform.right * input.x + Vector3.back * input.y * depthSpeed;
        direction.y = 0f;
        Vector3 destination = stage.ClampFighter(model.position + direction * walkSpeed * deltaTime);
        Vector3 separation = destination - other.Animator.transform.position;
        separation.y = 0f;
        Vector3 previousSeparation = model.position - other.Animator.transform.position;
        previousSeparation.y = 0f;
        if (separation.magnitude < minimumSeparation && separation.sqrMagnitude < previousSeparation.sqrMagnitude)
            return false;
        Vector3 travel = destination - model.position;
        if (travel.sqrMagnitude < .000001f)
        {
            SetWalking(side, false);
            return false;
        }
        model.position = destination;
        model.rotation = Quaternion.Slerp(model.rotation, Quaternion.LookRotation(direction),
            1f - Mathf.Exp(-turningSpeed * deltaTime));
        SetWalking(side, true);
        stage.Follow(model);
        return true;
    }

    void SetWalking(PlayerUI.Side side, bool walking)
    {
        var fighter = side == PlayerUI.Side.Left ? battle.leftCombat : battle.rightCombat;
        if (fighter && !fighter.IsBusy && !fighter.IsDead)
            fighter.Move(walking ? 1f : 0f);
    }

    public void StopWalking()
    {
        if (!Application.isPlaying || !battle || !battle.IsReadyForBattleEvents ||
            battle.IsEventQueueBusy || battle.IsAnimationTestMode)
            return;
        SetWalking(PlayerUI.Side.Left, false);
        SetWalking(PlayerUI.Side.Right, false);
    }

    static bool EditingText()
    {
        var selected = EventSystem.current ? EventSystem.current.currentSelectedGameObject : null;
        return selected && (selected.GetComponent<UnityEngine.UI.InputField>() ||
            selected.GetComponent<TMPro.TMP_InputField>());
    }

    static Vector2 ReadInput(bool left)
    {
#if ENABLE_INPUT_SYSTEM && !ENABLE_LEGACY_INPUT_MANAGER
        var keyboard = Keyboard.current;
        if (keyboard == null)
            return Vector2.zero;
        return left
            ? new Vector2((keyboard.dKey.isPressed ? 1 : 0) - (keyboard.aKey.isPressed ? 1 : 0),
                (keyboard.wKey.isPressed ? 1 : 0) - (keyboard.sKey.isPressed ? 1 : 0))
            : new Vector2((keyboard.rightArrowKey.isPressed ? 1 : 0) - (keyboard.leftArrowKey.isPressed ? 1 : 0),
                (keyboard.upArrowKey.isPressed ? 1 : 0) - (keyboard.downArrowKey.isPressed ? 1 : 0));
#else
        return left
            ? new Vector2((Input.GetKey(KeyCode.D) ? 1 : 0) - (Input.GetKey(KeyCode.A) ? 1 : 0),
                (Input.GetKey(KeyCode.W) ? 1 : 0) - (Input.GetKey(KeyCode.S) ? 1 : 0))
            : new Vector2((Input.GetKey(KeyCode.RightArrow) ? 1 : 0) - (Input.GetKey(KeyCode.LeftArrow) ? 1 : 0),
                (Input.GetKey(KeyCode.UpArrow) ? 1 : 0) - (Input.GetKey(KeyCode.DownArrow) ? 1 : 0));
#endif
    }

    void OnDisable()
    {
        StopWalking();
    }
}
