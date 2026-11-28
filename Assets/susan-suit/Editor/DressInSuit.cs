using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

// Tools > Susan > Dress Selected Character In Dark Suit
// Select the character (Camila) in the Hierarchy, then run it.
//   - removes any leftover suit pieces and the loose Susan_Suit object from the earlier attempt
//   - shows the skirt again
//   - makes dark COPIES of the blouse, skirt, shoe and hair materials and assigns them
// The original sample materials are never changed. "Restore original outfit" puts them back.
public static class DressInSuit
{
    const string OutDir = "Assets/Susan_Suit/Generated";

    static readonly Color Jacket = new Color(0.13f, 0.14f, 0.18f, 1f);   // dark charcoal-navy
    static readonly Color Skirt = new Color(0.06f, 0.06f, 0.08f, 1f);    // near black
    static readonly Color Shoes = new Color(0.05f, 0.05f, 0.05f, 1f);
    static readonly Color Hair = new Color(0.20f, 0.14f, 0.10f, 1f);     // dark brown

    [MenuItem("Tools/Susan/Dress Selected Character In Dark Suit")]
    static void Dress()
    {
        var character = Selection.activeGameObject;
        if (character == null)
        {
            Fail("Select the character (Camila) in the Hierarchy first.");
            return;
        }

        // Leftovers from the earlier suit attempt.
        var leftovers = new List<GameObject>();
        foreach (var t in character.GetComponentsInChildren<Transform>(true))
            if (t.name.StartsWith("Suit_") && t.gameObject != character) leftovers.Add(t.gameObject);
        foreach (var root in character.scene.GetRootGameObjects())
            if (root != character && root.name.StartsWith("Susan_Suit")) leftovers.Add(root);
        foreach (var go in leftovers)
            if (go != null) Object.DestroyImmediate(go);

        Directory.CreateDirectory(OutDir);
        int changed = 0;
        foreach (var smr in character.GetComponentsInChildren<SkinnedMeshRenderer>(true))
        {
            switch (smr.name)
            {
                case "Rolled_sleeves_shirt":
                    changed += Tint(smr, Jacket);
                    break;
                case "Knee_length_skirt":
                    smr.gameObject.SetActive(true);
                    changed += Tint(smr, Skirt);
                    break;
                case "High_Heels":
                    changed += Tint(smr, Shoes);
                    break;
                case "Side_part_wavy":
                    changed += Tint(smr, Hair);
                    break;
            }
        }

        EditorSceneManager.MarkSceneDirty(character.scene);
        AssetDatabase.SaveAssets();
        Debug.Log("[DressInSuit] Done. Changed " + changed + " materials on " + character.name + ".");
    }

    [MenuItem("Tools/Susan/Restore Original Outfit")]
    static void Restore()
    {
        var character = Selection.activeGameObject;
        if (character == null)
        {
            Fail("Select the character (Camila) in the Hierarchy first.");
            return;
        }
        foreach (var smr in character.GetComponentsInChildren<SkinnedMeshRenderer>(true))
        {
            var src = PrefabUtility.GetCorrespondingObjectFromSource(smr);
            if (src == null) continue;
            Undo.RecordObject(smr, "Restore outfit");
            smr.sharedMaterials = src.sharedMaterials;
        }
        EditorSceneManager.MarkSceneDirty(character.scene);
        Debug.Log("[DressInSuit] Restored the original materials on " + character.name + ".");
    }

    // Replaces every material of the renderer with a tinted copy. Returns how many were changed.
    static int Tint(SkinnedMeshRenderer smr, Color color)
    {
        var original = PrefabUtility.GetCorrespondingObjectFromSource(smr);
        var source = original != null ? original.sharedMaterials : smr.sharedMaterials;   // always start from the originals
        var result = new Material[source.Length];
        int n = 0;
        for (int i = 0; i < source.Length; i++)
        {
            var m = source[i];
            if (m == null) { result[i] = null; continue; }

            var copy = new Material(m) { name = m.name + "_Dark" };
            bool set = false;
            foreach (var prop in new[] { "_BaseColor", "_Color", "_DiffuseColor" })
            {
                if (copy.HasProperty(prop))
                {
                    copy.SetColor(prop, color);
                    set = true;
                }
            }
            if (!set) { result[i] = m; continue; }

            string path = OutDir + "/" + copy.name + ".mat";
            AssetDatabase.CreateAsset(copy, path);
            result[i] = AssetDatabase.LoadAssetAtPath<Material>(path);
            n++;
        }
        Undo.RecordObject(smr, "Dress outfit");
        smr.sharedMaterials = result;
        return n;
    }

    static void Fail(string message)
    {
        Debug.LogError("[DressInSuit] " + message);
        EditorUtility.DisplayDialog("Dress In Suit", message, "OK");
    }
}
