using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

// Tools > Susan > Slim Selected Clothing
// Select a clothing object in the Hierarchy (for example Rolled_sleeves_shirt under Camila), then pick an amount.
// The clothing's own mesh is copied and every point is pulled inward along its surface normal.
// Bones, bind poses and weights are copied unchanged, so the clothing keeps following the skeleton.
// "Restore original" puts the original mesh back. Each slim always starts from the original, so they do not stack.
public static class SlimClothing
{
    const string OutDir = "Assets/Susan_Suit/Generated";

    [MenuItem("Tools/Susan/Slim Selected Clothing/1 cm")]
    static void Slim1() { Slim(0.01f); }

    [MenuItem("Tools/Susan/Slim Selected Clothing/2 cm")]
    static void Slim2() { Slim(0.02f); }

    [MenuItem("Tools/Susan/Slim Selected Clothing/3 cm")]
    static void Slim3() { Slim(0.03f); }

    [MenuItem("Tools/Susan/Slim Selected Clothing/4 cm")]
    static void Slim4() { Slim(0.04f); }

    [MenuItem("Tools/Susan/Slim Selected Clothing/Restore original")]
    static void Restore()
    {
        var smr = Selected();
        if (smr == null) return;
        Mesh original = Original(smr);
        Undo.RecordObject(smr, "Restore clothing");
        smr.sharedMesh = original;
        Done(smr, "Restored the original mesh on " + smr.name + ".");
    }

    static void Slim(float meters)
    {
        var smr = Selected();
        if (smr == null) return;

        Mesh original = Original(smr);
        if (original == null)
        {
            Fail("This object has no mesh.");
            return;
        }

        Vector3 s = smr.transform.lossyScale;
        float scale = (Mathf.Abs(s.x) + Mathf.Abs(s.y) + Mathf.Abs(s.z)) / 3f;
        if (scale < 1e-6f) scale = 1f;
        float local = meters / scale;   // the mesh is in the object's own units

        var verts = original.vertices;
        var normals = original.normals;
        if (normals == null || normals.Length != verts.Length)
        {
            Fail("The mesh has no normals to slim along.");
            return;
        }
        for (int i = 0; i < verts.Length; i++)
            verts[i] -= normals[i] * local;

        var mesh = Object.Instantiate(original);
        mesh.name = original.name + "_slim" + Mathf.RoundToInt(meters * 100f) + "cm";
        mesh.vertices = verts;
        mesh.RecalculateBounds();

        Directory.CreateDirectory(OutDir);
        AssetDatabase.CreateAsset(mesh, OutDir + "/" + mesh.name + ".asset");

        Undo.RecordObject(smr, "Slim clothing");
        smr.sharedMesh = mesh;
        Done(smr, "Slimmed " + smr.name + " by " + Mathf.RoundToInt(meters * 100f) + " cm.");
    }

    static SkinnedMeshRenderer Selected()
    {
        var go = Selection.activeGameObject;
        var smr = go != null ? go.GetComponent<SkinnedMeshRenderer>() : null;
        if (smr == null)
            Fail("Select a clothing object in the Hierarchy first (for example Rolled_sleeves_shirt under Camila).");
        return smr;
    }

    // The mesh the object had originally, so repeated slimming never stacks.
    static Mesh Original(SkinnedMeshRenderer smr)
    {
        var src = PrefabUtility.GetCorrespondingObjectFromSource(smr);
        if (src != null && src.sharedMesh != null) return src.sharedMesh;
        return smr.sharedMesh;
    }

    static void Done(SkinnedMeshRenderer smr, string message)
    {
        EditorUtility.SetDirty(smr);
        EditorSceneManager.MarkSceneDirty(smr.gameObject.scene);
        AssetDatabase.SaveAssets();
        Debug.Log("[SlimClothing] " + message);
    }

    static void Fail(string message)
    {
        Debug.LogError("[SlimClothing] " + message);
        EditorUtility.DisplayDialog("Slim Clothing", message, "OK");
    }
}
