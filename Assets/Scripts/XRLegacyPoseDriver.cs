using System.Collections.Generic;
using UnityEngine;
using UnityEngine.XR;

// Moves this object (the VR camera, or a controller) to where the real headset / controller is, read straight from
// Unity's XR system (UnityEngine.XR.InputDevices).
//
// Why: with SteamVR (Steam Frame) the Input System's copy of the headset never received any tracking data, so the
// camera's normal Tracked Pose Driver left the view frozen (the courtroom moved with your head instead of around it).
// The XR system itself does get the data, so this reads it from there. Added automatically by VRRigSetup.
public class XRLegacyPoseDriver : MonoBehaviour
{
    public enum Source { Head, LeftHand, RightHand }
    public Source source = Source.Head;

    private readonly List<InputDevice> _devices = new List<InputDevice>();
    private InputDevice _device;

    private void OnEnable() { Application.onBeforeRender += Apply; }
    private void OnDisable() { Application.onBeforeRender -= Apply; }
    private void Update() { Apply(); }

    private bool Find()
    {
        if (_device.isValid) return true;
        InputDeviceCharacteristics want = source == Source.Head ? InputDeviceCharacteristics.HeadMounted
            : (InputDeviceCharacteristics.Controller | (source == Source.LeftHand ? InputDeviceCharacteristics.Left : InputDeviceCharacteristics.Right));
        InputDevices.GetDevicesWithCharacteristics(want, _devices);
        if (_devices.Count == 0) return false;
        _device = _devices[0];
        return true;
    }

    private void Apply()
    {
        if (!Find()) return;
        Vector3 p; Quaternion r;
        bool hasP, hasR;
        if (source == Source.Head)
        {
            hasP = _device.TryGetFeatureValue(CommonUsages.centerEyePosition, out p) || _device.TryGetFeatureValue(CommonUsages.devicePosition, out p);
            hasR = _device.TryGetFeatureValue(CommonUsages.centerEyeRotation, out r) || _device.TryGetFeatureValue(CommonUsages.deviceRotation, out r);
        }
        else
        {
            hasP = _device.TryGetFeatureValue(CommonUsages.devicePosition, out p);
            hasR = _device.TryGetFeatureValue(CommonUsages.deviceRotation, out r);
        }
        if (hasP) transform.localPosition = p;
        if (hasR && (r.x != 0f || r.y != 0f || r.z != 0f || r.w != 0f)) transform.localRotation = r;
    }
}
