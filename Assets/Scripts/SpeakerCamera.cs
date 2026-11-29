using System.Collections;
using Unity.XR.CoreUtils;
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
        bool vr = UnityEngine.XR.XRSettings.isDeviceActive;
        // In VR only the judge gets the close-up (a flat camera can never take over the headset's eyes, so the close-up is
        // shown on a screen in the room instead, and you are turned to face her).
        if (vr && !_isJudge) on = false;

        Vector3 face = _head.position + Vector3.up * faceHeightAboveHead;
        if (on)
        {
            Vector3 forward = transform.forward; forward.y = 0f; forward.Normalize();
            _cam.transform.position = face + forward * cameraDistance;
            _cam.transform.rotation = Quaternion.LookRotation(face - _cam.transform.position, Vector3.up);
        }

        if (vr)
        {
            EnsureVrScreen();
            if (_cam.targetTexture != _rt) _cam.targetTexture = _rt;
            if (on && !_wasOn)
            {
                StartCoroutine(TurnPlayerTowards(face));     // look at her (once, when she starts speaking)
                _placeScreenAt = Time.time + turnSeconds;      // then put the close-up screen beside her
            }
            if (on && _placeScreenAt > 0f && Time.time >= _placeScreenAt) { PlaceScreen(face); _placeScreenAt = 0f; }
            if (_screen != null && _screen.activeSelf != (on && _placeScreenAt == 0f)) _screen.SetActive(on && _placeScreenAt == 0f);
        }
        else
        {
            if (_cam.targetTexture != null) _cam.targetTexture = null;
            if (_screen != null && _screen.activeSelf) _screen.SetActive(false);
        }
        _wasOn = on;

        if (_cam.enabled != on)
        {
            _cam.enabled = on;
            Debug.Log("[SpeakerCamera] " + name + (on ? ": camera ON." : ": camera OFF."));
        }
    }

    // ---- VR: turn to the judge and show her face on a screen ------------------------------------------------------------

    [SerializeField] private float turnSeconds = 0.35f;     // how long the turn towards her takes
    [SerializeField] private float screenDistance = 1.4f;   // metres in front of you
    [SerializeField] private float screenSideAngle = 30f;   // degrees to the right of her, so the screen never hides her
    private bool _isJudge, _wasOn;
    private float _placeScreenAt;
    private RenderTexture _rt;
    private GameObject _screen;

    private void Start() { _isJudge = GetComponent<JudgeDirector>() != null; }

    private IEnumerator TurnPlayerTowards(Vector3 target)
    {
        var origin = FindFirstObjectByType<XROrigin>();
        if (origin == null || origin.Camera == null) yield break;
        Vector3 look = origin.Camera.transform.forward; look.y = 0f;
        Vector3 to = target - origin.Camera.transform.position; to.y = 0f;
        float angle = Vector3.SignedAngle(look, to, Vector3.up);
        if (Mathf.Abs(angle) < 12f) yield break;              // already looking at her
        float done = 0f, t = 0f;
        while (t < turnSeconds)
        {
            t += Time.deltaTime;
            float want = angle * Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(t / turnSeconds));
            origin.RotateAroundCameraUsingOriginUp(want - done);
            done = want;
            yield return null;
        }
    }

    // The screen stays still in the room (it does not follow your head) until she stops speaking.
    private void PlaceScreen(Vector3 face)
    {
        var origin = FindFirstObjectByType<XROrigin>();
        Transform eye = origin != null && origin.Camera != null ? origin.Camera.transform : (Camera.main != null ? Camera.main.transform : null);
        if (eye == null || _screen == null) return;
        Vector3 to = face - eye.position; to.y = 0f;
        if (to.sqrMagnitude < 0.01f) { to = eye.forward; to.y = 0f; }
        Vector3 dir = Quaternion.AngleAxis(screenSideAngle, Vector3.up) * to.normalized;
        Vector3 pos = eye.position + dir * screenDistance;
        pos.y = eye.position.y - 0.05f;
        _screen.transform.position = pos;
        _screen.transform.rotation = Quaternion.LookRotation(pos - eye.position, Vector3.up);
    }

    private void EnsureVrScreen()
    {
        if (_screen != null) return;
        _rt = new RenderTexture(768, 512, 24) { name = "SpeakerCloseUp" };
        _screen = new GameObject("Close-up Screen (" + name + ")");
        var canvas = _screen.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.WorldSpace;
        var rt = _screen.GetComponent<RectTransform>();
        rt.sizeDelta = new Vector2(640f, 470f);
        rt.localScale = Vector3.one * 0.001f;                  // 0.64 m wide

        var frame = new GameObject("Frame", typeof(RectTransform)).AddComponent<UnityEngine.UI.Image>();
        frame.rectTransform.SetParent(_screen.transform, false);
        frame.rectTransform.anchorMin = Vector2.zero; frame.rectTransform.anchorMax = Vector2.one;
        frame.rectTransform.offsetMin = frame.rectTransform.offsetMax = Vector2.zero;
        frame.color = new Color(0.05f, 0.05f, 0.07f, 0.95f);

        var img = new GameObject("CloseUp", typeof(RectTransform)).AddComponent<UnityEngine.UI.RawImage>();
        img.rectTransform.SetParent(_screen.transform, false);
        img.rectTransform.anchorMin = Vector2.zero; img.rectTransform.anchorMax = Vector2.one;
        img.rectTransform.offsetMin = new Vector2(10f, 50f); img.rectTransform.offsetMax = new Vector2(-10f, -10f);
        img.texture = _rt;

        var label = new GameObject("Label", typeof(RectTransform)).AddComponent<UnityEngine.UI.Text>();
        label.rectTransform.SetParent(_screen.transform, false);
        label.rectTransform.anchorMin = new Vector2(0f, 0f); label.rectTransform.anchorMax = new Vector2(1f, 0f);
        label.rectTransform.pivot = new Vector2(0.5f, 0f);
        label.rectTransform.sizeDelta = new Vector2(0f, 46f);
        label.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        label.fontSize = 30; label.fontStyle = FontStyle.Bold; label.alignment = TextAnchor.MiddleCenter;
        label.color = new Color(1f, 0.84f, 0.31f);
        label.text = (_isJudge ? "JUDGE " : "") + name.ToUpperInvariant() + "  -  speaking";
        _screen.SetActive(false);
    }

    private void OnDestroy()
    {
        if (_screen != null) Destroy(_screen);
        if (_rt != null) { _rt.Release(); Destroy(_rt); }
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
