using UnityEngine;
using UnityEngine.InputSystem.Controls;
using UnityEngine.InputSystem.XR;

// Controller buttons that work on every headset (Meta Quest / Oculus Touch, Valve Index, HTC Vive), found by what the
// button is FOR (its "usage") instead of its name, because each controller names its buttons differently.
//   Usages: "PrimaryButton" (A / X, Index A), "SecondaryButton" (B / Y, Index B), "MenuButton" (Vive menu, Quest left
//   menu), "TriggerButton" (trigger), "GripButton".
//
// Court controls in a headset:
//   Choose a case / start the trial:      point at it and pull the TRIGGER
//   Go back from the brief:               B (right controller)
//   Case details during the trial:        A (right controller), or the right MENU button on Vive
//   Conversation log:                     Y (left controller), or the left MENU button on Vive
//   Scroll the log:                       right thumbstick / trackpad up and down
//   Close the WINNER / LOSER banner:      TRIGGER
public static class XRButtons
{
    public static bool InVR => UnityEngine.XR.XRSettings.isDeviceActive;

    public static XRController Left => XRController.leftHand;
    public static XRController Right => XRController.rightHand;

    // True if any of these buttons (by usage) was pressed this frame on that controller.
    public static bool Pressed(XRController hand, params string[] usages)
    {
        if (hand == null) return false;
        foreach (var usage in usages)
        {
            var button = hand.TryGetChildControl<ButtonControl>("{" + usage + "}");
            if (button != null && button.wasPressedThisFrame) return true;
        }
        return false;
    }

    // True if this button was pressed this frame on EITHER controller.
    public static bool PressedEither(params string[] usages) => Pressed(Left, usages) || Pressed(Right, usages);

    // The thumbstick (Quest, Index) or trackpad (Vive) of that controller.
    public static Vector2 Stick(XRController hand)
    {
        if (hand == null) return Vector2.zero;
        var stick = hand.TryGetChildControl<Vector2Control>("{Primary2DAxis}");
        return stick != null ? stick.ReadValue() : Vector2.zero;
    }
}
