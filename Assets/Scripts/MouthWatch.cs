using UnityEngine;
#if UNITY_EDITOR
using UnityEditor;
#endif

// Debug helper. While the game runs it checks Camila's face mesh once a second and writes a line to the Console
// ONLY when some face shape is above zero, naming the strongest one. No lines while she talks = nothing is moving.
public class MouthWatch : MonoBehaviour
{
    private SkinnedMeshRenderer _body;
    private float _timer;
    private float _peak;
    private string _peakName = "";

    private void Start()
    {
        foreach (var r in GetComponentsInChildren<SkinnedMeshRenderer>(true))
            if (r.name == "CC_Base_Body") _body = r;
        Debug.Log("[MouthWatch] Watching " + name + (_body != null ? " (face mesh found)." : " - face mesh NOT found."));
    }

    private void Update()
    {
        if (_body == null || _body.sharedMesh == null) return;

        var mesh = _body.sharedMesh;
        for (int i = 0; i < mesh.blendShapeCount; i++)
        {
            float w = _body.GetBlendShapeWeight(i);
            if (w > _peak)
            {
                _peak = w;
                _peakName = mesh.GetBlendShapeName(i);
            }
        }

        _timer += Time.deltaTime;
        if (_timer < 1f) return;
        _timer = 0f;
        if (_peak > 0.01f)
            Debug.Log("[MouthWatch] " + name + ": face is moving. Strongest shape " + _peakName + " = " + _peak.ToString("F1"));
        _peak = 0f;
    }

#if UNITY_EDITOR
    [MenuItem("Tools/Susan/Add Mouth Watch To Selected")]
    private static void AddToSelected()
    {
        var go = Selection.activeGameObject;
        if (go == null)
        {
            EditorUtility.DisplayDialog("Mouth Watch", "Select the character (Susan) in the Hierarchy first.", "OK");
            return;
        }
        if (go.GetComponent<MouthWatch>() == null) Undo.AddComponent<MouthWatch>(go);
        Debug.Log("[MouthWatch] Added to " + go.name + ".");
    }
#endif
}
