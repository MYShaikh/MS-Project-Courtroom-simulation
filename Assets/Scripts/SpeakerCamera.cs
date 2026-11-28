using Convai.Modules.LipSync;
using Convai.Runtime.Components;
using UnityEngine;
#if UNITY_EDITOR
using UnityEditor;
#endif

// Put this on the same object as the Convai Character (Samantha).
// While she is speaking, a camera in front of her face is switched on and shows her close up. A moment after she
// stops, the camera is switched off again and the normal view comes back.
// The camera's priority is its "depth": the camera with the higher depth is drawn on top. The VR / player camera
// uses 0 by default, so 100 wins.
public class SpeakerCamera : MonoBehaviour
{
    [SerializeField] private float cameraDistance = 0.6f;  // metres in front of her face
    [SerializeField] private float faceHeightAboveHead = 0.04f;  // metres above the head bone (middle of the face)
    [SerializeField] private float fieldOfView = 30f;     // smaller = closer
    [SerializeField] private int priority = 100;          // camera depth, higher than the VR camera
    [SerializeField] private float holdSeconds = 0.6f;    // keeps the camera on through short pauses between sentences

    private ConvaiCharacter _character;
    private ConvaiLipSyncComponent _lipSync;
    private Transform _head;
    private AudioSource _audio;
    private Camera _cam;
    private float _lastSpeaking = -999f;

    private void Awake()
    {
        _character = GetComponent<ConvaiCharacter>();
        _lipSync = GetComponent<ConvaiLipSyncComponent>();
        _audio = GetComponent<AudioSource>();

        var animator = GetComponentInChildren<Animator>(true);
        if (animator != null && animator.isHuman) _head = animator.GetBoneTransform(HumanBodyBones.Head);
        if (_head == null)
        {
            foreach (var t in GetComponentsInChildren<Transform>(true))
                if (t.name == "CC_Base_Head" || t.name == "Head") { _head = t; break; }
        }
        if (_head == null) _head = transform;

        var go = new GameObject("SpeakerCamera (" + name + ")");
        go.transform.SetParent(transform, false);
        _cam = go.AddComponent<Camera>();
        _cam.fieldOfView = fieldOfView;
        _cam.nearClipPlane = 0.05f;
        _cam.depth = priority;
        _cam.stereoTargetEye = StereoTargetEyeMask.None;   // never takes over the headset's own eyes
        _cam.enabled = false;
        Debug.Log("[SpeakerCamera] " + name + ": ready (head: " + _head.name + ", priority " + priority + ").");
    }

    private void LateUpdate()
    {
        if (_cam == null) return;

        bool speaking = (_character != null && _character.IsSpeaking) || (_lipSync != null && _lipSync.IsTalking) ||
                        (_audio != null && _audio.isPlaying);
        if (speaking) _lastSpeaking = Time.time;
        bool on = Time.time - _lastSpeaking < holdSeconds;

        if (on)
        {
            Vector3 face = _head.position + Vector3.up * faceHeightAboveHead;
            Vector3 forward = transform.forward; forward.y = 0f; forward.Normalize();
            _cam.transform.position = face + forward * cameraDistance;
            _cam.transform.rotation = Quaternion.LookRotation(face - _cam.transform.position, Vector3.up);
        }

        if (_cam.enabled != on)
        {
            _cam.enabled = on;
            Debug.Log("[SpeakerCamera] " + name + (on ? ": camera ON." : ": camera OFF."));
        }
    }

#if UNITY_EDITOR
    [MenuItem("Tools/Susan/Add Speaker Camera To Selected")]
    private static void AddToSelected()
    {
        int added = 0;
        foreach (var go in Selection.gameObjects)
        {
            if (go.GetComponent<ConvaiCharacter>() == null) continue;
            if (go.GetComponent<SpeakerCamera>() == null)
            {
                Undo.AddComponent<SpeakerCamera>(go);
                added++;
            }
        }
        if (added == 0)
            EditorUtility.DisplayDialog("Speaker Camera",
                "Select the character (Samantha) in the Hierarchy first. Nothing was added.", "OK");
        else
            Debug.Log("[SpeakerCamera] Added to " + added + " character(s).");
    }
#endif
}
