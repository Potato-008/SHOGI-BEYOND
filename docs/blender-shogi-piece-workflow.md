# Blender Shogi Piece Workflow

## Goal

Create the first reusable 3D shogi piece model for Unity.

The current production direction is:

- Board, pieces, battle presentation, gacha effects, merge effects: 3D.
- Menus, labels, form inputs, room-code entry, friend list, readable UI: 2D uGUI/Canvas.

## Generated Asset

Script:

```text
tools/create_shogi_piece_model.py
```

Outputs:

```text
Assets/Models/ShogiPiece/shogi_piece_base.blend
Assets/Models/ShogiPiece/shogi_piece_base.glb
Assets/Models/ShogiPiece/shogi_piece_base.fbx
```

The generated model is a reusable shogi-piece base. It intentionally does not include a fixed piece character such as Pawn or King. Unity should place a TextMeshPro label above the same model and change the text per piece.

## Current Piece Shape Requirements

- Pentagonal footprint.
- Root side is wide and thick.
- Tip side is narrow in the pentagonal silhouette.
- Thickness tapers toward the tip.
- Tip thickness stays around half of the root thickness.
- Top glow/inlay follows the sloped top face.
- Top and bottom use the same 2D footprint area. The wedge is created by changing top-face height, not by shrinking the top footprint.

## Run In Blender

1. Open Blender.
2. Select the `Scripting` tab.
3. Click `Open`.
4. Open:

```text
C:\Users\potat\git\SHOGI BEYOND\tools\create_shogi_piece_model.py
```

5. Click `Run Script`.
6. Wait until the console prints:

```text
SHOGI BEYOND piece model generated
```

7. Confirm that these files were created:

```text
C:\Users\potat\git\SHOGI BEYOND\Assets\Models\ShogiPiece\shogi_piece_base.blend
C:\Users\potat\git\SHOGI BEYOND\Assets\Models\ShogiPiece\shogi_piece_base.glb
C:\Users\potat\git\SHOGI BEYOND\Assets\Models\ShogiPiece\shogi_piece_base.fbx
```

## Run From Command Line

If Blender is registered in PATH:

```powershell
blender --background --python "C:\Users\potat\git\SHOGI BEYOND\tools\create_shogi_piece_model.py"
```

If it is not registered in PATH, use the full Blender path. Example:

```powershell
& "C:\Program Files\Blender Foundation\Blender 4.3\blender.exe" --background --python "C:\Users\potat\git\SHOGI BEYOND\tools\create_shogi_piece_model.py"
```

Adjust the Blender version folder if needed.

## Import Into Unity

1. Open Unity.
2. Wait for Unity to import the new files under:

```text
Assets/Models/ShogiPiece/
```

3. Drag `shogi_piece_base.fbx` into a test scene.
   - Use `shogi_piece_base.fbx` first. Unity supports FBX by default.
   - Use `shogi_piece_base.glb` only if the project has a glTF/GLB importer package.

## Generate Unity Prefabs

Generate the current 3D board/piece prefabs from the Unity menu:

```text
SHOGI BEYOND > 3D > Create Board And Piece Prefabs
```

This creates:

```text
Assets/Prefabs/Board3D/GeneratedShogiPieceBody.asset

Assets/Materials/Board3D/Piece_Sente_Cyan.mat
Assets/Materials/Board3D/Piece_Gote_Pink.mat
Assets/Materials/Board3D/Piece_Body_Black.mat
Assets/Materials/Board3D/Board_DarkNavy.mat
Assets/Materials/Board3D/Board_Grid_Cyan.mat
Assets/Materials/Board3D/Board_Cell_Highlight.mat

Assets/Prefabs/Board3D/Piece3D_fu.prefab
Assets/Prefabs/Board3D/Piece3D_kyosha.prefab
Assets/Prefabs/Board3D/Piece3D_keima.prefab
Assets/Prefabs/Board3D/Piece3D_ginsho.prefab
Assets/Prefabs/Board3D/Piece3D_kinsho.prefab
Assets/Prefabs/Board3D/Piece3D_kakugyo.prefab
Assets/Prefabs/Board3D/Piece3D_hisha.prefab
Assets/Prefabs/Board3D/Piece3D_ousho.prefab
Assets/Prefabs/Board3D/Board3D.prefab
Assets/Prefabs/Board3D/Board3D_StandardSetupPreview.prefab
```

The current piece prefabs are generated directly in Unity. The body is an opaque black mesh, the visible skeleton is neon, and the labels are Unity `TextMesh` objects placed vertically on the top face.

The materials are:

- Sente: cyan / blue neon.
- Gote: pink / red neon.
- Board: dark navy.
- Grid: cyan emission.

To preview:

1. Open `Assets/Prefabs/Board3D`.
2. Drag `Board3D_StandardSetupPreview.prefab` into a scene.
3. The preview contains the board and a standard initial setup.
4. If it is not visible, select it in the Hierarchy and press `F`.

Individual prefabs can also be checked:

1. Drag `Board3D.prefab` into a scene.
2. Drag one of the `Piece3D_*` prefabs above the board.
3. Confirm the black body blocks hidden back-side skeleton lines.
4. Confirm the visible skeleton and label color switch between sente/gote in play.

## Notes

- Keep one shared base mesh at first. Do not create separate meshes for every piece.
- Use material variants for sente/gote:
  - Sente: cyan / blue glow.
  - Gote: pink / red glow.
- Real engraved/texture labels can be added later if `TextMesh` does not look good enough.
