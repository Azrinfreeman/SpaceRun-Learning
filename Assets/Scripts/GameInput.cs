using UnityEngine.InputSystem;

/// <summary>
/// Single entry point for gameplay input (Unity Input System package).
///
/// Replaces the two legacy call sites:
///   PlayerController:  Input.GetKeyDown(KeyCode.Space) || Input.GetMouseButtonDown(0)
///   InstructionPanel:  Input.GetMouseButtonDown(0) || Input.touchCount > 0
///
/// Pointer.current unifies mouse + touch (+ pen), so one check covers both.
/// Null-guards: devices may be absent (e.g. headless/editor without focus).
/// </summary>
public static class GameInput
{
    /// <summary>Space key or pointer (mouse/touch) pressed this frame.</summary>
    public static bool JumpPressedThisFrame =>
        (Keyboard.current != null && Keyboard.current.spaceKey.wasPressedThisFrame)
        || PointerPressedThisFrame;

    /// <summary>Pointer (mouse/touch) pressed this frame.</summary>
    public static bool PointerPressedThisFrame =>
        Pointer.current != null && Pointer.current.press.wasPressedThisFrame;
}
