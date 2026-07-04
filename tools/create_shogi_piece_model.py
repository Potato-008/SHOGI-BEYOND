"""
Create a reusable neon-cyber shogi piece base model for Unity.

How to run in Blender:
1. Open Blender.
2. Scripting tab > New.
3. Paste this file, or open it from Text > Open.
4. Press Run Script.

Optional command line:
blender --background --python tools/create_shogi_piece_model.py

Outputs:
- Assets/Models/ShogiPiece/shogi_piece_base.blend
- Assets/Models/ShogiPiece/shogi_piece_base.glb
- Assets/Models/ShogiPiece/shogi_piece_base.fbx

The model intentionally has no piece character engraved. In Unity, place a
TextMeshPro label above the same base prefab and change the label per piece.
"""

from __future__ import annotations

import math
from pathlib import Path

import bpy
from mathutils import Vector


PROJECT_ROOT = Path(__file__).resolve().parents[1]
OUTPUT_DIR = PROJECT_ROOT / "Assets" / "Models" / "ShogiPiece"
BLEND_PATH = OUTPUT_DIR / "shogi_piece_base.blend"
GLB_PATH = OUTPUT_DIR / "shogi_piece_base.glb"
FBX_PATH = OUTPUT_DIR / "shogi_piece_base.fbx"


def clear_scene() -> None:
    bpy.ops.object.select_all(action="SELECT")
    bpy.ops.object.delete()


def make_material(name: str, color, emission_color=None, emission_strength: float = 0.0):
    material = bpy.data.materials.new(name)
    material.use_nodes = True
    nodes = material.node_tree.nodes
    bsdf = nodes.get("Principled BSDF")
    if bsdf is None:
        return material

    bsdf.inputs["Base Color"].default_value = color
    bsdf.inputs["Roughness"].default_value = 0.42
    bsdf.inputs["Metallic"].default_value = 0.12

    # Blender 4.x has separate emission inputs on Principled BSDF.
    if emission_color is not None:
        if "Emission Color" in bsdf.inputs:
            bsdf.inputs["Emission Color"].default_value = emission_color
        if "Emission Strength" in bsdf.inputs:
            bsdf.inputs["Emission Strength"].default_value = emission_strength

    return material


def create_piece_mesh():
    # Unit is meters. This is intentionally small enough for Unity board cells.
    # Shape is a real shogi-piece-inspired wedge:
    # - pentagonal footprint
    # - same XY footprint for top and bottom surfaces
    # - wide root side and pointed tip in the pentagon silhouette
    # - thickness tapers from root to tip
    # - tip keeps about half of the root thickness
    #
    # Important: the top face and bottom face use the same 2D area. Only the
    # top Z changes along the length, producing the wedge thickness.
    footprint = [
        (-0.39, -0.56),
        (0.39, -0.56),
        (0.31, 0.25),
        (0.00, 0.61),
        (-0.31, 0.25),
    ]
    top_points = [
        (footprint[0][0], footprint[0][1], 0.180),
        (footprint[1][0], footprint[1][1], 0.180),
        (footprint[2][0], footprint[2][1], 0.132),
        (footprint[3][0], footprint[3][1], 0.090),
        (footprint[4][0], footprint[4][1], 0.132),
    ]
    bottom_points = [
        (footprint[0][0], footprint[0][1], 0.000),
        (footprint[1][0], footprint[1][1], 0.000),
        (footprint[2][0], footprint[2][1], 0.000),
        (footprint[3][0], footprint[3][1], 0.000),
        (footprint[4][0], footprint[4][1], 0.000),
    ]

    top_center = (0.0, -0.02, 0.145)
    bottom_center = (0.0, -0.02, 0.000)
    vertices = bottom_points + top_points + [top_center, bottom_center]
    faces = [
        (0, 5, 6, 1),
        (1, 6, 7, 2),
        (2, 7, 8, 3),
        (3, 8, 9, 4),
        (4, 9, 5, 0),
        (10, 5, 6),
        (10, 6, 7),
        (10, 7, 8),
        (10, 8, 9),
        (10, 9, 5),
        (11, 1, 0),
        (11, 2, 1),
        (11, 3, 2),
        (11, 4, 3),
        (11, 0, 4),
    ]

    mesh = bpy.data.meshes.new("ShogiPieceBaseMesh")
    mesh.from_pydata(vertices, [], faces)
    mesh.update()

    piece = bpy.data.objects.new("ShogiPiece_Base", mesh)
    bpy.context.collection.objects.link(piece)
    bpy.context.view_layer.objects.active = piece
    piece.select_set(True)

    body_mat = make_material(
        "CyberPiece_Body_DarkNavy",
        (0.015, 0.045, 0.12, 1.0),
        (0.0, 0.35, 0.9, 1.0),
        0.18,
    )
    piece.data.materials.append(body_mat)

    bevel = piece.modifiers.new("Soft bevels for mobile-safe highlight", "BEVEL")
    bevel.width = 0.012
    bevel.segments = 2
    bevel.affect = "EDGES"

    weighted_normals = piece.modifiers.new("Weighted normals", "WEIGHTED_NORMAL")
    weighted_normals.keep_sharp = True

    return piece


def create_top_inlay(parent):
    # Thin cyan top outline/inlay. This is separate so Unity can swap material.
    points = [
        (-0.255, -0.375, 0.190),
        (0.255, -0.375, 0.190),
        (0.215, 0.145, 0.143),
        (0.000, 0.395, 0.102),
        (-0.215, 0.145, 0.143),
    ]
    mesh = bpy.data.meshes.new("ShogiPieceTopInlayMesh")
    mesh.from_pydata(points, [], [(4, 3, 2, 1, 0)])
    mesh.update()

    inlay = bpy.data.objects.new("ShogiPiece_TopInlay_LabelPlate", mesh)
    bpy.context.collection.objects.link(inlay)
    inlay.parent = parent
    inlay.data.materials.append(
        make_material(
            "CyberPiece_TopInlay_CyanEmission",
            (0.02, 0.45, 0.78, 1.0),
            (0.0, 0.9, 1.0, 1.0),
            1.2,
        )
    )
    return inlay


def create_edge_glow(parent):
    glow_mat = make_material(
        "CyberPiece_EdgeGlow_Cyan",
        (0.0, 0.75, 1.0, 1.0),
        (0.0, 0.9, 1.0, 1.0),
        2.4,
    )

    points = [
        Vector((-0.39, -0.56, 0.194)),
        Vector((0.39, -0.56, 0.194)),
        Vector((0.31, 0.25, 0.146)),
        Vector((0.00, 0.61, 0.104)),
        Vector((-0.31, 0.25, 0.146)),
    ]

    for i, start in enumerate(points):
        end = points[(i + 1) % len(points)]
        curve = bpy.data.curves.new(f"ShogiPiece_EdgeGlow_{i}", "CURVE")
        curve.dimensions = "3D"
        curve.resolution_u = 1
        curve.bevel_depth = 0.006
        curve.bevel_resolution = 2
        spline = curve.splines.new("POLY")
        spline.points.add(1)
        spline.points[0].co = (start.x, start.y, start.z, 1.0)
        spline.points[1].co = (end.x, end.y, end.z, 1.0)
        obj = bpy.data.objects.new(curve.name, curve)
        bpy.context.collection.objects.link(obj)
        obj.parent = parent
        obj.data.materials.append(glow_mat)


def create_unity_label_guide(parent):
    # Non-rendering plane that marks where the TextMeshPro label should sit.
    mesh = bpy.data.meshes.new("UnityLabelGuideMesh")
    verts = [
        (-0.235, -0.300, 0.198),
        (0.235, -0.300, 0.198),
        (0.180, 0.110, 0.151),
        (0.000, 0.320, 0.113),
        (-0.180, 0.110, 0.151),
    ]
    mesh.from_pydata(verts, [], [(0, 1, 2, 3, 4)])
    mesh.update()
    guide = bpy.data.objects.new("Unity_Label_Guide_DoNotRender", mesh)
    bpy.context.collection.objects.link(guide)
    guide.parent = parent
    guide.hide_render = True
    guide.display_type = "WIRE"
    return guide


def add_lights_and_camera():
    bpy.ops.object.light_add(type="AREA", location=(0, -2.4, 2.5))
    key = bpy.context.object
    key.name = "Preview_Key_AreaLight"
    key.data.energy = 360
    key.data.size = 3.0

    bpy.ops.object.light_add(type="POINT", location=(-1.4, 0.2, 0.8))
    cyan = bpy.context.object
    cyan.name = "Preview_Cyan_RimLight"
    cyan.data.color = (0.0, 0.85, 1.0)
    cyan.data.energy = 90

    bpy.ops.object.camera_add(location=(0, -2.2, 1.35), rotation=(math.radians(60), 0, 0))
    camera = bpy.context.object
    bpy.context.scene.camera = camera


def set_origin_and_units(piece):
    bpy.ops.object.select_all(action="DESELECT")
    bpy.context.view_layer.objects.active = piece
    piece.select_set(True)
    bpy.ops.object.origin_set(type="ORIGIN_GEOMETRY", center="BOUNDS")
    piece.location = (0, 0, 0)

    bpy.context.scene.unit_settings.system = "METRIC"
    engines = {item.identifier for item in bpy.context.scene.render.bl_rna.properties["engine"].enum_items}
    bpy.context.scene.render.engine = "BLENDER_EEVEE_NEXT" if "BLENDER_EEVEE_NEXT" in engines else "BLENDER_EEVEE"
    if hasattr(bpy.context.scene, "eevee"):
        bpy.context.scene.eevee.taa_render_samples = 64


def export_files():
    OUTPUT_DIR.mkdir(parents=True, exist_ok=True)
    bpy.ops.wm.save_as_mainfile(filepath=str(BLEND_PATH))

    # GLB is Unity-friendly and preserves hierarchy/materials well.
    bpy.ops.export_scene.gltf(
        filepath=str(GLB_PATH),
        export_format="GLB",
        export_apply=True,
        export_yup=True,
    )

    # FBX is the safest default for Unity projects without a glTF importer.
    bpy.ops.export_scene.fbx(
        filepath=str(FBX_PATH),
        use_selection=False,
        apply_unit_scale=True,
        bake_space_transform=False,
        object_types={"MESH", "LIGHT", "CAMERA", "EMPTY"},
        mesh_smooth_type="FACE",
        add_leaf_bones=False,
        primary_bone_axis="Y",
        secondary_bone_axis="X",
        axis_forward="-Z",
        axis_up="Y",
    )


def main():
    clear_scene()
    piece = create_piece_mesh()
    create_top_inlay(piece)
    create_edge_glow(piece)
    create_unity_label_guide(piece)
    add_lights_and_camera()
    set_origin_and_units(piece)
    export_files()

    print("")
    print("SHOGI BEYOND piece model generated:")
    print(f"- {BLEND_PATH}")
    print(f"- {GLB_PATH}")
    print(f"- {FBX_PATH}")
    print("")


if __name__ == "__main__":
    main()
