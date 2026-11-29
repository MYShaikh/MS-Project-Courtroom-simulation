using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem.Controls;
using UnityEngine.InputSystem.XR;

// Controller buttons that work on every headset (Steam Frame, Meta Quest / Oculus Touch, Valve Index, HTC Vive).
// Each button is found by what it is FOR (its "usage"), because each controller names its buttons differently, and it is
// read from BOTH Unity input paths: the Input System and the XR system (UnityEngine.XR). With SteamVR the Input System
// copy of the controllers can stay empty, while the XR system has the real values.
//   Usages: "PrimaryButton" (A / X), "SecondaryButton" (B / Y), "MenuButton" (Vive menu, Quest left menu),
//   "TriggerButton" (trigger), "GripButton", "Primary2DAxis" (thumbstick / trackpad).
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
    public enum Hand { Left, Right }

    public static bool InVR => UnityEngine.XR.XRSettings.isDeviceActive;

    public static Hand Left => Hand.Left;
    public static Hand Right => Hand.Right;

    private static XRController InputSystemController(Hand hand) => hand == Hand.Left ? XRController.leftHand : XRController.rightHand;

    // True if any of these buttons (by usage) was pressed this frame on that controller.
    public static bool Pressed(Hand hand, params string[] usages)
    {
        foreach (var usage in usages)
        {
            var c = InputSystemController(hand);
            var button = c != null ? c.TryGetChildControl<ButtonControl>("{" + usage + "}") : null;
            if (button != null && button.wasPressedThisFrame) return true;
            if (LegacyPressedThisFrame(hand, usage)) return true;
        }
        return false;
    }

    // True if this button was pressed this frame on EITHER controller.
    public static bool PressedEither(params string[] usages) => Pressed(Hand.Left, usages) || Pressed(Hand.Right, usages);

    // The thumbstick (Quest, Index, Frame) or trackpad (Vive) of that controller.
    public static Vector2 Stick(Hand hand)
    {
        var c = InputSystemController(hand);
        var stick = c != null ? c.TryGetChildControl<Vector2Control>("{Primary2DAxis}") : null;
        Vector2 v = stick != null ? stick.ReadValue() : Vector2.zero;
        if (v.sqrMagnitude > 0.0001f) return v;
        var d = LegacyDevice(hand);
        if (d.isValid && d.TryGetFeatureValue(UnityEngine.XR.CommonUsages.primary2DAxis, out Vector2 lv)) return lv;
        return Vector2.zero;
    }

    // ---- XR system (UnityEngine.XR) path ------------------------------------------------------------------------------

    private static readonly List<UnityEngine.XR.InputDevice> _found = new List<UnityEngine.XR.InputDevice>();
    private static readonly Dictionary<string, bool> _prev = new Dictionary<string, bool>();
    private static readonly Dictionary<string, bool> _now = new Dictionary<string, bool>();
    private static readonly Dictionary<string, int> _frame = new Dictionary<string, int>();

    private static UnityEngine.XR.InputDevice LegacyDevice(Hand hand)
    {
        var want = UnityEngine.XR.InputDeviceCharacteristics.Controller |
                   (hand == Hand.Left ? UnityEngine.XR.InputDeviceCharacteristics.Left : UnityEngine.XR.InputDeviceCharacteristics.Right);
        UnityEngine.XR.InputDevices.GetDevicesWithCharacteristics(want, _found);
        return _found.Count > 0 ? _found[0] : default;
    }

    private static UnityEngine.XR.InputFeatureUsage<bool>? LegacyUsage(string usage)
    {
        switch (usage)
        {
            case "PrimaryButton": return UnityEngine.XR.CommonUsages.primaryButton;
            case "SecondaryButton": return UnityEngine.XR.CommonUsages.secondaryButton;
            case "MenuButton": return UnityEngine.XR.CommonUsages.menuButton;
            case "TriggerButton": return UnityEngine.XR.CommonUsages.triggerButton;
            case "GripButton": return UnityEngine.XR.CommonUsages.gripButton;
            default: return null;
        }
    }

    // Edge detection: "down now, up last frame". Safe to call many times in one frame.
    private static bool LegacyPressedThisFrame(Hand hand, string usage)
    {
        var u = LegacyUsage(usage);
        if (u == null) return false;
        string key = hand + "/" + usage;
        int f = Time.frameCount;
        if (!_frame.TryGetValue(key, out int last) || last != f)
        {
            bool before = _now.TryGetValue(key, out bool n) && n;
            // only treat it as "previous frame" if we read it last frame; otherwise start fresh (no false press)
            _prev[key] = (_frame.TryGetValue(key, out int lf) && lf == f - 1) ? before : true;
            var d = LegacyDevice(hand);
            bool down = d.isValid && d.TryGetFeatureValue(u.Value, out bool v) && v;
            _now[key] = down;
            _frame[key] = f;
        }
        return _now[key] && !_prev[key];
    }
}
