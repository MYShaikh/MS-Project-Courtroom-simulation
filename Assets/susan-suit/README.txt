Susan's suit for Camila
=======================

Files
- Susan_Suit.fbx        jacket, cuffs, hip hem, two trouser legs, tie (skinned to Camila's skeleton)
- Editor/AttachSuit.cs  Unity editor tool that attaches the suit to Camila in your scene
- preview_front.png / preview_side.png   how it looks in Blender (rest pose, flat colours)
- build_suit.py         the Blender script that made it (run with Blender 5.3, background mode)

Put it in Unity (Court project, CourtGame scene)
1. Stop Play mode (the tool only works in Edit mode) and save a copy of the scene first
   (File > Save As, e.g. CourtGame_backup) so you can go back.
2. Drag the whole "susan-suit" folder into the Project window under Assets.
   Wait for Unity to import and compile. There should be no red errors in the Console.
3. In the Project window, drag Assets/susan-suit/Susan_Suit.fbx into the scene (Hierarchy).
4. In the Hierarchy, click Camila, then Ctrl+click the new Susan_Suit object (two objects selected).
5. Menu: Tools > Susan > Attach Suit To Selected Character.
   It aligns the suit, re-binds it to Camila's bones, hides her skirt, and removes the temporary suit.
6. Check the Console for "[AttachSuit] Done". If it reports a mismatch, nothing was attached; send the message.
7. Hair colour: select Camila's hair material (Side_part_wavy) and set its Base Color to dark brown.

Notes
- Camila's white blouse stays; it is the shirt showing in the jacket opening.
- The suit uses plain colours (no textures), made as URP Lit materials in Assets/Susan_Suit/Generated.
- The face and body are still Camila's. Her mouth shapes are untouched.
