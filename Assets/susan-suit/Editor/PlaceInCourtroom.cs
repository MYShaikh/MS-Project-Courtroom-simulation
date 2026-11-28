using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

// Tools > Susan > Place Selected At ...
// Moves the selected object (for example Camila) to a spot in the courtroom and turns it to face the judge's bench.
//
// Courtroom layout (world coordinates, floor height 3.10):
//   judge's bench ........ north end, z about 21 (the room is to the south, +z)
//   centre podium ........ x 1534.87, z 26.54
//   jury box ............. east side, x about 1545 to 1547, z 26.5 to 32.5
//   defence table ........ west of the aisle, chairs at x 1528.87 and 1531.87, z 30.54
//   prosecution table .... east of the aisle, next to the jury, chairs at x 1537.87 and 1540.87, z 30.54
public static class PlaceInCourtroom
{
    [MenuItem("Tools/Susan/Place Selected At Prosecution Table")]
    static void Prosecution()
    {
        // Between the two prosecution chairs, just behind the table, facing the judge (north, -z).
        Place("the prosecution table", new Vector3(1539.37f, 3.133f, 30.75f), 180f);
    }

    [MenuItem("Tools/Susan/Place Selected At Centre Podium")]
    static void Podium()
    {
        // Behind the lectern in the middle of the well, facing the judge.
        Place("the centre podium", new Vector3(1534.87f, 3.133f, 27.25f), 180f);
    }

    static void Place(string where, Vector3 position, float facingDegrees)
    {
        var t = Selection.activeTransform;
        if (t == null)
        {
            EditorUtility.DisplayDialog("Place In Courtroom", "Select the character (Camila) in the Hierarchy first.", "OK");
            return;
        }
        Undo.RecordObject(t, "Place in courtroom");
        t.position = position;
        t.rotation = Quaternion.Euler(0f, facingDegrees, 0f);
        EditorSceneManager.MarkSceneDirty(t.gameObject.scene);
        Debug.Log("[PlaceInCourtroom] Moved " + t.name + " to " + where + " " + position + ", facing the judge.");
    }
}
