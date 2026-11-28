using System.Collections.Generic;
using UnityEngine;
#if UNITY_EDITOR
using UnityEditor;
#endif

// Makes the character look at the player all the time: the eyes and head follow you, and when you walk far enough to
// the side she also turns her body towards you. Put it on the character's root object (it is added to the starting
// Convai character automatically by the Convai Target Setter).
public class LookAtPlayer : MonoBehaviour
{
    [SerializeField] private float maxHeadYaw = 70f;           // how far the head + neck may turn sideways (degrees)
    [SerializeField] private float maxHeadPitch = 35f;         // how far they may tilt up / down
    [SerializeField] private float maxEyeAngle = 25f;          // how far the eyes may move beyond the head direction
    [SerializeField] private float bodyTurnThreshold = 45f;    // beyond this angle she turns her whole body
    [SerializeField] private float maxBodyTurn = 110f;         // she never turns more than this from her starting direction
    [SerializeField] private float bodyTurnSpeed = 2.5f;       // how quickly the body follows
    [SerializeField] private float headSpeed = 6f;             // how quickly head and eyes follow
    [SerializeField] [Range(0f, 1f)] private float neckShare = 0.35f;   // share of the turn taken by the neck, the rest by the head

    private Animator _anim;
    private bool _hasController;
    private Transform _neck, _head, _eyeL, _eyeR;
    private readonly Dictionary<Transform, Quaternion> _baseLocal = new Dictionary<Transform, Quaternion>();
    private Quaternion _delta = Quaternion.identity;
    private Quaternion _eyeDelta = Quaternion.identity;
    private float _startYaw;
    private Transform _target;
    private float _nextSearch;

    private void Awake()
    {
        _anim = GetComponentInChildren<Animator>(true);
        _hasController = _anim != null && _anim.runtimeAnimatorController != null;

        if (_anim != null && _anim.isHuman)
        {
            _neck = _anim.GetBoneTransform(HumanBodyBones.Neck);
            _head = _anim.GetBoneTransform(HumanBodyBones.Head);
            _eyeL = _anim.GetBoneTransform(HumanBodyBones.LeftEye);
            _eyeR = _anim.GetBoneTransform(HumanBodyBones.RightEye);
        }
        foreach (var t in GetComponentsInChildren<Transform>(true))
        {
            if (_head == null && t.name == "CC_Base_Head") _head = t;
            if (_eyeL == null && t.name == "CC_Base_L_Eye") _eyeL = t;
            if (_eyeR == null && t.name == "CC_Base_R_Eye") _eyeR = t;
        }
        foreach (var t in new[] { _neck, _head, _eyeL, _eyeR })
            if (t != null) _baseLocal[t] = t.localRotation;

        _startYaw = transform.eulerAngles.y;
        Debug.Log("[LookAtPlayer] " + name + ": ready (head " + (_head != null) + ", neck " + (_neck != null) +
                  ", eyes " + (_eyeL != null && _eyeR != null) + ", animation " + _hasController + ").");
    }

    private Transform FindTarget()
    {
        if (_target != null && _target.gameObject.activeInHierarchy) return _target;
        if (Time.time < _nextSearch) return null;
        _nextSearch = Time.time + 1f;

        var main = Camera.main;
        if (main != null) { _target = main.transform; return _target; }
        // The VR camera is not always tagged "MainCamera": take the camera that renders to the headset.
        foreach (var c in FindObjectsByType<Camera>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
            if (c.enabled && c.stereoTargetEye != StereoTargetEyeMask.None) { _target = c.transform; return _target; }
        return null;
    }

    // The pose of a bone as the animation (or the original pose) wants it this frame, before we turn it.
    private Quaternion Baseline(Transform bone)
    {
        if (_hasController) return bone.rotation;
        return bone.parent.rotation * _baseLocal[bone];
    }

    private static float Wrap(float angle)
    {
        while (angle > 180f) angle -= 360f;
        while (angle < -180f) angle += 360f;
        return angle;
    }

    private void LateUpdate()
    {
        if (_head == null) return;
        var target = FindTarget();
        if (target == null) return;

        float dt = Time.deltaTime;
        Vector3 eyePos = _head.position + Vector3.up * 0.07f;
        Vector3 toTarget = target.position - eyePos;
        if (toTarget.sqrMagnitude < 0.0001f) return;
        Vector3 dir = toTarget.normalized;

        // 1) Body: turn when you are far to the side, but never beyond maxBodyTurn from where she started.
        Vector3 flat = Vector3.ProjectOnPlane(dir, Vector3.up);
        if (flat.sqrMagnitude > 0.0001f)
        {
            float bodyYaw = Vector3.SignedAngle(transform.forward, flat, Vector3.up);
            if (Mathf.Abs(bodyYaw) > bodyTurnThreshold)
            {
                float excess = bodyYaw - Mathf.Sign(bodyYaw) * bodyTurnThreshold * 0.6f;
                float step = excess * (1f - Mathf.Exp(-bodyTurnSpeed * dt));
                float yaw = transform.eulerAngles.y + step;
                float offset = Mathf.Clamp(Wrap(yaw - _startYaw), -maxBodyTurn, maxBodyTurn);
                transform.rotation = Quaternion.Euler(0f, _startYaw + offset, 0f);
            }
        }

        // 2) Head and neck: look at you, within a comfortable range.
        Vector3 forwardFlat = Vector3.ProjectOnPlane(transform.forward, Vector3.up).normalized;
        Quaternion bodyFrame = Quaternion.LookRotation(forwardFlat, Vector3.up);
        Vector3 local = Quaternion.Inverse(bodyFrame) * dir;
        float yawAngle = Mathf.Clamp(Mathf.Atan2(local.x, local.z) * Mathf.Rad2Deg, -maxHeadYaw, maxHeadYaw);
        float pitchAngle = Mathf.Clamp(Mathf.Asin(Mathf.Clamp(local.y, -1f, 1f)) * Mathf.Rad2Deg, -maxHeadPitch, maxHeadPitch);
        Vector3 headDir = bodyFrame * (Quaternion.Euler(-pitchAngle, yawAngle, 0f) * Vector3.forward);

        Quaternion wanted = Quaternion.FromToRotation(forwardFlat, headDir);
        _delta = Quaternion.Slerp(_delta, wanted, 1f - Mathf.Exp(-headSpeed * dt));

        if (_neck != null && _neck != _head)
            _neck.rotation = Quaternion.Slerp(Quaternion.identity, _delta, neckShare) * Baseline(_neck);
        float headShare = _neck != null && _neck != _head ? 1f - neckShare : 1f;
        _head.rotation = Quaternion.Slerp(Quaternion.identity, _delta, headShare) * Baseline(_head);

        // 3) Eyes: cover what the head could not.
        Vector3 headForward = _delta * forwardFlat;
        Quaternion residual = Quaternion.FromToRotation(headForward, dir);
        residual = Quaternion.RotateTowards(Quaternion.identity, residual, maxEyeAngle);
        _eyeDelta = Quaternion.Slerp(_eyeDelta, residual, 1f - Mathf.Exp(-headSpeed * 1.5f * dt));
        if (_eyeL != null) _eyeL.rotation = _eyeDelta * Baseline(_eyeL);
        if (_eyeR != null) _eyeR.rotation = _eyeDelta * Baseline(_eyeR);
    }

#if UNITY_EDITOR
    [MenuItem("Tools/Susan/Add Look At Player To Selected")]
    private static void AddToSelected()
    {
        var go = Selection.activeGameObject;
        if (go == null)
        {
            EditorUtility.DisplayDialog("Look At Player", "Select the character (Susan) in the Hierarchy first. Nothing was added.", "OK");
            return;
        }
        if (go.GetComponent<LookAtPlayer>() == null) Undo.AddComponent<LookAtPlayer>(go);
        Debug.Log("[LookAtPlayer] Added to " + go.name + ".");
    }
#endif
}
