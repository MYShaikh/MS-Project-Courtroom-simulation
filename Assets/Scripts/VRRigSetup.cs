using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;
using UnityEngine.InputSystem.XR;
using Unity.XR.CoreUtils;

// Added automatically by CaseSelector. In a real VR headset it:
//  1. puts the player on the courtroom floor and switches gravity off. The courtroom has no floor collider where the
//     player stands, so with gravity on the player fell through the floor and saw the room from far below.
//  2. logs every controller button press and, every few seconds, where the head is looking, so problems with
//     A / B / X / Y or head tracking show up in the Console (lines start with [VR]).
public class VRRigSetup : MonoBehaviour
{
    [SerializeField] private bool logInput = true;

    private bool _placed;
    private float _nextHeadLog;

    private XROrigin _origin;
    private float _floor = float.NaN;

    // ---- Microphone: the headset's mic in VR, a normal mic on the PC ----------------------------------------------
    // Convai listens to one microphone. Left alone it used the Windows default (the webcam mic), so in the headset your
    // voice was not heard. In VR this picks the headset's mic ("Steam Streaming Microphone"); without a headset it picks a
    // real PC mic (never the silent Steam one or a virtual cable).
    private bool _micChosen;
    private float _startTime = -1f;

    private void ChooseMicrophone()
    {
        if (_micChosen) return;
        if (_startTime < 0f) _startTime = Time.unscaledTime;
        if (Time.unscaledTime - _startTime < 2f) return;        // give VR a moment to start first
        var manager = Convai.Runtime.Components.ConvaiManager.ActiveManager;
        if (manager == null || !manager.TryGetRuntimeSettingsService(out var settings) || settings == null) return;
        _micChosen = true;

        bool vr = XRButtons.InVR;
        string pick = null;
        foreach (var d in Microphone.devices)
        {
            bool steam = d.IndexOf("Steam Streaming", System.StringComparison.OrdinalIgnoreCase) >= 0;
            bool virtualCable = d.IndexOf("CABLE", System.StringComparison.OrdinalIgnoreCase) >= 0;
            if (vr && steam) { pick = d; break; }
            if (!vr && !steam && !virtualCable && pick == null) pick = d;
        }
        if (pick == null) { Debug.Log("[VR] Microphone: no better choice found, keeping the current one."); return; }
        settings.Apply(new Convai.Shared.Types.ConvaiRuntimeSettingsPatch { PreferredMicrophoneDeviceId = pick });
        Debug.Log("[VR] Microphone for talking to the court: " + pick + (vr ? " (headset)" : " (PC)"));
    }

    private void Update()
    {
        ChooseMicrophone();
        if (!XRButtons.InVR) return;
        if (!_placed) PlaceRig();
        if (logInput) LogInput();
    }

    // Stay on the courtroom floor whatever happens (nothing can lift you up or drop you through it).
    private void LateUpdate()
    {
        if (_origin == null || float.IsNaN(_floor)) return;
        var p = _origin.transform.position;
        if (Mathf.Abs(p.y - _floor) > 0.001f) _origin.transform.position = new Vector3(p.x, _floor, p.z);
    }

    private void PlaceRig()
    {
        var origin = FindFirstObjectByType<XROrigin>();
        if (origin == null) return;
        _placed = true;

        // No falling and no flying: switch off gravity, jumping, climbing, teleporting and grab-moving. (With gravity off, a
        // jump - the A button - lifted you up and you never came down.) Walking with the thumbstick and turning stay on.
        string[] off = { "Gravity", "JumpProvider", "ClimbProvider", "ClimbTeleportInteractor", "TeleportationProvider", "GrabMoveProvider" };
        foreach (var b in origin.GetComponentsInChildren<MonoBehaviour>(true))
        {
            if (b == null) continue;
            string type = b.GetType().Name;
            foreach (var o in off)
                if (type.Contains(o)) { b.enabled = false; Debug.Log("[VR] Switched off " + type + " on " + b.name + "."); break; }
        }
        _origin = origin;

        // Find the floor under the player: a collider if there is one, otherwise the feet of the characters (they stand on it).
        Vector3 p = origin.transform.position;
        float floor = float.NaN;
        if (Physics.Raycast(p + Vector3.up * 3f, Vector3.down, out RaycastHit hit, 12f, ~0, QueryTriggerInteraction.Ignore)
            && hit.collider.GetComponentInParent<XROrigin>() == null)
            floor = hit.point.y;
        if (float.IsNaN(floor))
        {
            var susan = GameObject.Find("Susan");
            if (susan != null) floor = susan.transform.position.y;
        }
        if (float.IsNaN(floor)) floor = p.y;

        var cc = origin.GetComponent<CharacterController>();
        if (cc != null) cc.enabled = false;               // nothing to collide with here and no gravity: leave it off
        origin.transform.position = new Vector3(p.x, floor, p.z);
        _floor = floor;

        Debug.Log("[VR] Player placed on the courtroom floor at height " + floor.ToString("0.00") +
                  " (tracking origin: " + origin.CurrentTrackingOriginMode + ").");

        // Head and hands follow the real headset / controllers, read from the XR system (see XRLegacyPoseDriver).
        var cam = origin.Camera != null ? origin.Camera : Camera.main;
        if (cam != null) UseXRSystemPose(cam.gameObject, XRLegacyPoseDriver.Source.Head);
        foreach (var t in origin.GetComponentsInChildren<Transform>(true))
        {
            if (t.name == "Left Controller") UseXRSystemPose(t.gameObject, XRLegacyPoseDriver.Source.LeftHand);
            else if (t.name == "Right Controller") UseXRSystemPose(t.gameObject, XRLegacyPoseDriver.Source.RightHand);
        }
    }

    private static void UseXRSystemPose(GameObject go, XRLegacyPoseDriver.Source source)
    {
        // The Input System's Tracked Pose Driver gets no data with SteamVR here and would hold the object still: turn it off.
        foreach (var b in go.GetComponents<Behaviour>())
            if (b != null && b.GetType().Name == "TrackedPoseDriver") b.enabled = false;
        var driver = go.GetComponent<XRLegacyPoseDriver>();
        if (driver == null) driver = go.AddComponent<XRLegacyPoseDriver>();
        driver.source = source;
        driver.enabled = true;
        Debug.Log("[VR] " + go.name + " now follows the real " + source + ".");
    }

    private void LogInput()
    {
        LogButtons(XRController.leftHand, "LEFT");
        LogButtons(XRController.rightHand, "RIGHT");

        if (Time.unscaledTime >= _nextHeadLog)
        {
            _nextHeadLog = Time.unscaledTime + 3f;
            var cam = Camera.main;
            string hmd = "none";
            foreach (var d in InputSystem.devices) if (d is XRHMD) { hmd = d.name; break; }
            if (cam != null)
                Debug.Log("[VR] head: device=" + hmd + "  local position " + cam.transform.localPosition.ToString("0.00") +
                          "  looking " + cam.transform.localEulerAngles.ToString("0") + "  world height " + cam.transform.position.y.ToString("0.00"));
        }
    }

    private static void LogButtons(XRController hand, string label)
    {
        if (hand == null) return;
        foreach (var c in hand.allControls)
        {
            if (c is ButtonControl b && b.wasPressedThisFrame && !c.synthetic)
                Debug.Log("[VR] " + label + " controller (" + hand.layout + "): '" + c.name + "' pressed" +
                          (c.usages.Count > 0 ? "  usages " + string.Join("/", c.usages) : ""));
        }
    }
}
