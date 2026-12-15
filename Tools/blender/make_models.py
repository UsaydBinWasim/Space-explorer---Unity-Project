# Builds every Space Explorer model in Blender and exports each one as FBX into
# Assets/Models. Run it headless from the repository root:
#
#   blender --background --factory-startup --python Tools/blender/make_models.py
#
# The models are made the way we did them in the Blender labs: start from simple
# shapes, then shape them with extrude, inset, loop cuts and merging vertices, add
# Mirror and Solidify modifiers, apply them, give faces flat colour materials, unwrap
# with Smart UV Project and export to FBX. The Mirror modifier is always applied
# before unwrapping so the two halves get their own UVs (lab 8).

import bpy
import bmesh
import math
import os
import random
from mathutils import Vector, Matrix

ROOT: str = os.path.abspath(os.path.join(os.path.dirname(__file__), "..", ".."))
OUT_DIR: str = os.path.join(ROOT, "Assets", "Models")
TEX_DIR: str = os.path.join(OUT_DIR, "Textures")

random.seed(7)


# ---------------------------------------------------------------- helpers

def clear_scene() -> None:
    bpy.ops.object.select_all(action="SELECT")
    bpy.ops.object.delete()
    for block in (bpy.data.meshes, bpy.data.materials, bpy.data.images):
        for item in list(block):
            if item.users == 0:
                block.remove(item)


def make_material(name: str, color: tuple, emission: float = 0.0) -> bpy.types.Material:
    mat = bpy.data.materials.get(name)
    if mat is not None:
        return mat
    mat = bpy.data.materials.new(name)
    mat.use_nodes = True
    bsdf = mat.node_tree.nodes.get("Principled BSDF")
    bsdf.inputs["Base Color"].default_value = (color[0], color[1], color[2], 1.0)
    bsdf.inputs["Roughness"].default_value = 0.8
    if emission > 0.0:
        bsdf.inputs["Emission Color"].default_value = (color[0], color[1], color[2], 1.0)
        bsdf.inputs["Emission Strength"].default_value = emission
    return mat


def make_texture_material(name: str, image: bpy.types.Image) -> bpy.types.Material:
    mat = bpy.data.materials.new(name)
    mat.use_nodes = True
    nodes = mat.node_tree.nodes
    bsdf = nodes.get("Principled BSDF")
    tex = nodes.new("ShaderNodeTexImage")
    tex.image = image
    mat.node_tree.links.new(tex.outputs["Color"], bsdf.inputs["Base Color"])
    bsdf.inputs["Roughness"].default_value = 0.9
    return mat


def new_object(name: str, bm: bmesh.types.BMesh) -> bpy.types.Object:
    mesh = bpy.data.meshes.new(name)
    bm.to_mesh(mesh)
    bm.free()
    obj = bpy.data.objects.new(name, mesh)
    bpy.context.scene.collection.objects.link(obj)
    return obj


def cube_bm(sx: float, sy: float, sz: float, z0: float = 0.0) -> bmesh.types.BMesh:
    # Box with its bottom at z0 (Blender is Z up).
    bm = bmesh.new()
    bmesh.ops.create_cube(bm, size=1.0)
    bmesh.ops.scale(bm, vec=Vector((sx, sy, sz)), verts=bm.verts)
    bmesh.ops.translate(bm, vec=Vector((0, 0, sz * 0.5 + z0)), verts=bm.verts)
    return bm


def cylinder_bm(radius: float, depth: float, segments: int = 12, z0: float = 0.0) -> bmesh.types.BMesh:
    bm = bmesh.new()
    bmesh.ops.create_cone(bm, cap_ends=True, cap_tris=False, segments=segments,
                          radius1=radius, radius2=radius, depth=depth)
    bmesh.ops.translate(bm, vec=Vector((0, 0, depth * 0.5 + z0)), verts=bm.verts)
    return bm


def face_pointing(bm: bmesh.types.BMesh, direction: Vector) -> bmesh.types.BMFace:
    bm.faces.ensure_lookup_table()
    best = None
    best_dot = -2.0
    for f in bm.faces:
        d = f.normal.dot(direction) + f.calc_center_median().dot(direction) * 0.001
        if d > best_dot:
            best_dot = d
            best = f
    return best


def extrude_face(bm: bmesh.types.BMesh, face: bmesh.types.BMFace, offset: Vector, scale: float = 1.0) -> bmesh.types.BMFace:
    # Extrude one face along offset, then scale the new cap around its centre.
    result = bmesh.ops.extrude_face_region(bm, geom=[face])
    new_verts = [e for e in result["geom"] if isinstance(e, bmesh.types.BMVert)]
    new_faces = [e for e in result["geom"] if isinstance(e, bmesh.types.BMFace)]
    bmesh.ops.translate(bm, vec=offset, verts=new_verts)
    if scale != 1.0:
        center = sum((v.co for v in new_verts), Vector()) / len(new_verts)
        for v in new_verts:
            v.co = center + (v.co - center) * scale
    bmesh.ops.delete(bm, geom=[face], context="FACES")
    return new_faces[0]


def inset_face(bm: bmesh.types.BMesh, face: bmesh.types.BMFace, thickness: float, depth: float = 0.0) -> bmesh.types.BMFace:
    bmesh.ops.inset_individual(bm, faces=[face], thickness=thickness, depth=depth)
    return face


def loop_cut(bm: bmesh.types.BMesh, z: float, axis: Vector = Vector((0, 0, 1))) -> None:
    # A loop cut across the whole mesh at height z (what Ctrl+R does in edit mode).
    geom = list(bm.verts) + list(bm.edges) + list(bm.faces)
    bmesh.ops.bisect_plane(bm, geom=geom, plane_co=axis * z, plane_no=axis)


def set_material_all(obj: bpy.types.Object, mat: bpy.types.Material) -> None:
    obj.data.materials.clear()
    obj.data.materials.append(mat)


def set_face_materials(obj: bpy.types.Object, mats: list, pick) -> None:
    # pick(face_center, face_normal) returns the material index for each face.
    obj.data.materials.clear()
    for m in mats:
        obj.data.materials.append(m)
    for poly in obj.data.polygons:
        poly.material_index = pick(Vector(poly.center), Vector(poly.normal))


def add_and_apply(obj: bpy.types.Object, kind: str, **settings) -> None:
    mod = obj.modifiers.new(kind.lower(), kind)
    for key, value in settings.items():
        setattr(mod, key, value)
    bpy.context.view_layer.objects.active = obj
    bpy.ops.object.modifier_apply(modifier=mod.name)


def merge_close(obj: bpy.types.Object, distance: float = 0.0005) -> None:
    bm = bmesh.new()
    bm.from_mesh(obj.data)
    bmesh.ops.remove_doubles(bm, verts=bm.verts, dist=distance)
    bm.normal_update()
    bm.to_mesh(obj.data)
    bm.free()


def smart_uv(obj: bpy.types.Object) -> None:
    if len(obj.data.polygons) == 0:
        return
    bpy.ops.object.select_all(action="DESELECT")
    obj.select_set(True)
    bpy.context.view_layer.objects.active = obj
    bpy.ops.object.mode_set(mode="EDIT")
    bpy.ops.mesh.select_all(action="SELECT")
    bpy.ops.uv.smart_project(angle_limit=math.radians(66.0), island_margin=0.02)
    bpy.ops.object.mode_set(mode="OBJECT")


def shade_flat(obj: bpy.types.Object) -> None:
    for poly in obj.data.polygons:
        poly.use_smooth = False


def finish(obj: bpy.types.Object) -> bpy.types.Object:
    merge_close(obj)
    shade_flat(obj)
    smart_uv(obj)
    return obj


def export(name: str, objects: list) -> None:
    bpy.ops.object.select_all(action="DESELECT")
    for o in objects:
        o.select_set(True)
    bpy.context.view_layer.objects.active = objects[0]
    path = os.path.join(OUT_DIR, name + ".fbx")
    bpy.ops.export_scene.fbx(
        filepath=path,
        use_selection=True,
        apply_scale_options="FBX_SCALE_ALL",
        axis_forward="-Z",
        axis_up="Y",
        bake_space_transform=True,
        object_types={"MESH", "EMPTY"},
        mesh_smooth_type="FACE",
        add_leaf_bones=False,
        bake_anim=False,
        path_mode="RELATIVE",
        embed_textures=False,
    )
    print("exported", path)


def paint_image(name: str, size: int, base: tuple, spot: tuple, spots: int, spot_size: float = 1.0) -> bpy.types.Image:
    # A small painted texture (lab 8): base colour with round spots.
    img = bpy.data.images.new(name, width=size, height=size)
    pixels = [0.0] * (size * size * 4)
    centers = [(random.uniform(0, size), random.uniform(0, size), random.uniform(size * 0.03, size * 0.09) * spot_size) for _ in range(spots)]
    for y in range(size):
        for x in range(size):
            c = base
            for (cx, cy, r) in centers:
                if (x - cx) ** 2 + (y - cy) ** 2 < r * r:
                    c = spot
                    break
            n = random.uniform(-0.03, 0.03)
            i = (y * size + x) * 4
            pixels[i + 0] = max(0.0, min(1.0, c[0] + n))
            pixels[i + 1] = max(0.0, min(1.0, c[1] + n))
            pixels[i + 2] = max(0.0, min(1.0, c[2] + n))
            pixels[i + 3] = 1.0
    img.pixels = pixels
    img.filepath_raw = os.path.join(TEX_DIR, name + ".png")
    img.file_format = "PNG"
    img.save()
    return img


# ---------------------------------------------------------------- models

def model_bottle() -> None:
    clear_scene()
    glass = make_material("bottle_glass", (0.15, 0.55, 0.25))
    label = make_material("bottle_label", (0.9, 0.85, 0.6))
    # Start with a cylinder, add loop cuts, then pull the top ring in to make the neck.
    bm = cylinder_bm(0.04, 0.18, 12)
    loop_cut(bm, 0.05)
    loop_cut(bm, 0.13)
    top = face_pointing(bm, Vector((0, 0, 1)))
    top = extrude_face(bm, top, Vector((0, 0, 0.04)), 0.4)
    top = extrude_face(bm, top, Vector((0, 0, 0.06)), 1.0)
    obj = new_object("bottle", bm)
    set_face_materials(obj, [glass, label],
                       lambda c, n: 1 if 0.05 < c.z < 0.13 and abs(n.z) < 0.5 else 0)
    export("bottle", [finish(obj)])


def model_bottle_broken() -> None:
    clear_scene()
    glass = make_material("bottle_glass", (0.15, 0.55, 0.25))
    pieces = []
    # Cut the bottle into shards with bisect planes, keep each slice as its own object.
    slices = [(0.0, 0.07), (0.07, 0.13), (0.13, 0.28)]
    for i, (z_low, z_high) in enumerate(slices):
        for side in (-1, 1):
            bm = cylinder_bm(0.04, 0.18, 12)
            top = face_pointing(bm, Vector((0, 0, 1)))
            top = extrude_face(bm, top, Vector((0, 0, 0.04)), 0.4)
            extrude_face(bm, top, Vector((0, 0, 0.06)), 1.0)
            geom = list(bm.verts) + list(bm.edges) + list(bm.faces)
            bmesh.ops.bisect_plane(bm, geom=geom, plane_co=Vector((0, 0, z_low)), plane_no=Vector((0, 0, 1)), clear_inner=True)
            geom = list(bm.verts) + list(bm.edges) + list(bm.faces)
            bmesh.ops.bisect_plane(bm, geom=geom, plane_co=Vector((0, 0, z_high)), plane_no=Vector((0, 0, 1)), clear_outer=True)
            tilt = Vector((side * 1.0, random.uniform(-0.3, 0.3), random.uniform(-0.4, 0.4))).normalized()
            geom = list(bm.verts) + list(bm.edges) + list(bm.faces)
            bmesh.ops.bisect_plane(bm, geom=geom, plane_co=Vector((0, 0, 0)), plane_no=tilt, clear_inner=True)
            if len(bm.faces) == 0:
                bm.free()
                continue
            obj = new_object("shard_%d_%d" % (i, 0 if side < 0 else 1), bm)
            set_material_all(obj, glass)
            # Solidify gives the open shard a glass wall thickness.
            add_and_apply(obj, "SOLIDIFY", thickness=0.004)
            pieces.append(finish(obj))
    export("bottle_broken", pieces)


def model_flag() -> None:
    clear_scene()
    metal = make_material("flag_pole", (0.75, 0.75, 0.78))
    cloth = make_material("flag_cloth", (0.85, 0.15, 0.1))
    # Pole: thin cylinder with a pointed tip at the bottom (the pivot) so it can stick in the ground.
    bm = cylinder_bm(0.015, 1.3, 8, 0.1)
    bottom = face_pointing(bm, Vector((0, 0, -1)))
    bottom = extrude_face(bm, bottom, Vector((0, 0, -0.1)), 0.05)
    pole = new_object("flag_pole", bm)
    set_material_all(pole, metal)
    finish(pole)
    # Cloth: a plane with loop cuts, a gentle wave, then Solidify for thickness.
    bm = bmesh.new()
    bmesh.ops.create_grid(bm, x_segments=6, y_segments=2, size=0.5)
    bmesh.ops.scale(bm, vec=Vector((0.5, 0.32, 1)), verts=bm.verts)
    bmesh.ops.rotate(bm, verts=bm.verts, cent=Vector(), matrix=Matrix.Rotation(math.radians(90), 3, "X"))
    for v in bm.verts:
        v.co.y += math.sin((v.co.x + 0.25) * 9.0) * 0.025
    bmesh.ops.translate(bm, vec=Vector((0.265, 0, 1.22)), verts=bm.verts)
    cloth_obj = new_object("flag_cloth", bm)
    set_material_all(cloth_obj, cloth)
    add_and_apply(cloth_obj, "SOLIDIFY", thickness=0.006)
    finish(cloth_obj)
    cloth_obj.parent = pole
    export("flag", [pole, cloth_obj])


def skin_object(name: str, verts: list, edges: list, radii: list, subsurf: int = 2) -> bpy.types.Object:
    # Organic shapes: a stick figure of vertices and edges gets a Skin modifier (a tube
    # around every edge, as thick as each vertex's radius), then Subdivision Surface
    # rounds it off. Both modifiers are applied, then the mesh is smooth shaded.
    mesh = bpy.data.meshes.new(name)
    mesh.from_pydata(verts, edges, [])
    obj = bpy.data.objects.new(name, mesh)
    bpy.context.scene.collection.objects.link(obj)
    bpy.ops.object.select_all(action="DESELECT")
    obj.select_set(True)
    bpy.context.view_layer.objects.active = obj
    bpy.ops.object.modifier_add(type="SKIN")
    layer = obj.data.skin_vertices[0].data
    for i, r in enumerate(radii):
        layer[i].radius = r
        layer[i].use_root = (i == 0)
    bpy.ops.object.modifier_apply(modifier=obj.modifiers[-1].name)
    if subsurf > 0:
        add_and_apply(obj, "SUBSURF", levels=subsurf, render_levels=subsurf)
    return obj


def finish_smooth(obj: bpy.types.Object) -> bpy.types.Object:
    merge_close(obj)
    for poly in obj.data.polygons:
        poly.use_smooth = True
    smart_uv(obj)
    return obj


def model_alien() -> None:
    clear_scene()
    skin_img = paint_image("alien_skin", 128, (0.42, 0.47, 0.4), (0.28, 0.31, 0.27), 45)
    skin = make_texture_material("alien_skin", skin_img)
    eye = make_material("alien_eye", (0.02, 0.02, 0.03))
    eye.node_tree.nodes.get("Principled BSDF").inputs["Roughness"].default_value = 0.1
    # Tall thin body as a stick figure: spine and head in the middle (x = 0), then
    # the right arm and leg. The Mirror modifier copies the right limbs to the left
    # before the Skin modifier wraps it all in a body. Front is -Y.
    v = [
        (0.0, 0.0, 0.95),     # 0 pelvis (root)
        (0.0, 0.01, 1.15),    # 1 belly
        (0.0, 0.0, 1.36),     # 2 chest
        (0.0, -0.01, 1.53),   # 3 neck
        (0.0, -0.02, 1.62),   # 4 jaw
        (0.0, 0.01, 1.76),    # 5 head middle
        (0.0, 0.07, 1.9),     # 6 skull top
        (0.0, 0.16, 1.98),    # 7 long skull back
        (0.17, 0.0, 1.43),    # 8 shoulder
        (0.26, 0.03, 1.15),   # 9 elbow
        (0.3, -0.03, 0.88),   # 10 wrist
        (0.31, -0.05, 0.8),   # 11 hand
        (0.33, -0.1, 0.67),   # 12 finger front
        (0.29, -0.06, 0.66),  # 13 finger inner
        (0.35, -0.03, 0.68),  # 14 finger outer
        (0.09, 0.0, 0.92),    # 15 hip
        (0.12, -0.07, 0.52),  # 16 knee (forward)
        (0.12, 0.05, 0.14),   # 17 ankle (bent back, like a hind leg)
        (0.12, -0.11, 0.03),  # 18 toes
    ]
    e = [(0, 1), (1, 2), (2, 3), (3, 4), (4, 5), (5, 6), (6, 7),
         (2, 8), (8, 9), (9, 10), (10, 11), (11, 12), (11, 13), (11, 14),
         (0, 15), (15, 16), (16, 17), (17, 18)]
    r = [(0.12, 0.09), (0.1, 0.08), (0.15, 0.1), (0.04, 0.04), (0.08, 0.09), (0.14, 0.13),
         (0.12, 0.12), (0.07, 0.07), (0.05, 0.05), (0.033, 0.033), (0.026, 0.026), (0.035, 0.025),
         (0.011, 0.011), (0.011, 0.011), (0.011, 0.011), (0.06, 0.06), (0.045, 0.045), (0.03, 0.03),
         (0.035, 0.025)]
    # Mirror the right limbs to the left (indices 8..18), like a Mirror modifier with merge.
    n = len(v)
    left = {}
    for i in range(8, n):
        left[i] = len(v)
        v.append((-v[i][0], v[i][1], v[i][2]))
        r.append(r[i])
    for (i, j) in list(e):
        if i >= 8 or j >= 8:
            e.append((left.get(i, i), left.get(j, j)))
    body = skin_object("alien_body", v, e, r, 2)
    set_material_all(body, skin)
    finish_smooth(body)
    parts = [body]
    # Big black eyes, slanted, set into the front of the head.
    for side in (-1, 1):
        bm = bmesh.new()
        bmesh.ops.create_uvsphere(bm, u_segments=16, v_segments=10, radius=1.0)
        bmesh.ops.scale(bm, vec=Vector((0.05, 0.03, 0.085)), verts=bm.verts)
        # Outer corners up, and turned to follow the curve of the head.
        bmesh.ops.rotate(bm, verts=bm.verts, cent=Vector(), matrix=Matrix.Rotation(math.radians(side * 35), 3, "Y"))
        bmesh.ops.rotate(bm, verts=bm.verts, cent=Vector(), matrix=Matrix.Rotation(math.radians(side * 25), 3, "Z"))
        bmesh.ops.translate(bm, vec=Vector((side * 0.065, -0.088, 1.77)), verts=bm.verts)
        eo = new_object("alien_eye_%s" % ("l" if side < 0 else "r"), bm)
        set_material_all(eo, eye)
        parts.append(finish_smooth(eo))
    for p in parts[1:]:
        p.parent = body
    export("alien", parts)


def model_plant() -> None:
    clear_scene()
    stem_mat = make_material("plant_stem", (0.16, 0.09, 0.12))
    leaf_mat = make_material("plant_leaf", (0.3, 0.1, 0.16))
    bulb_mat = make_material("plant_bulb", (0.45, 1.0, 0.75), 2.5)
    # Stem: a cylinder extruded upward a few times, getting thinner and bending.
    bm = cylinder_bm(0.05, 0.25, 6)
    top = face_pointing(bm, Vector((0, 0, 1)))
    for i in range(4):
        top = extrude_face(bm, top, Vector((0.04 * math.sin(i), 0.03, 0.25)), 0.8)
    stem = new_object("plant_stem", bm)
    set_material_all(stem, stem_mat)
    finish(stem)
    # Leaf: half a leaf, mirrored, then given thickness with Solidify.
    parts = [stem]
    for k in range(3):
        bm = bmesh.new()
        verts = [bm.verts.new(p) for p in [(0, 0, 0), (0.12, 0.15, 0.03), (0.1, 0.4, 0.08), (0, 0.55, 0.06)]]
        bm.faces.new(verts)
        leaf = new_object("plant_leaf_%d" % k, bm)
        set_material_all(leaf, leaf_mat)
        m = leaf.modifiers.new("mirror", "MIRROR")
        m.use_mirror_merge = True
        bpy.context.view_layer.objects.active = leaf
        bpy.ops.object.modifier_apply(modifier=m.name)
        add_and_apply(leaf, "SOLIDIFY", thickness=0.01)
        leaf.rotation_euler = (math.radians(-25), 0, math.radians(k * 120))
        leaf.location = (0, 0, 0.3 + k * 0.15)
        bpy.context.view_layer.objects.active = leaf
        bpy.ops.object.select_all(action="DESELECT")
        leaf.select_set(True)
        bpy.ops.object.transform_apply(location=True, rotation=True, scale=True)
        parts.append(finish(leaf))
    bm = bmesh.new()
    bmesh.ops.create_icosphere(bm, subdivisions=1, radius=0.09)
    bmesh.ops.translate(bm, vec=Vector((0.04 * (math.sin(0) + math.sin(1) + math.sin(2) + math.sin(3)), 0.12, 1.3)), verts=bm.verts)
    bulb = new_object("plant_bulb", bm)
    set_material_all(bulb, bulb_mat)
    parts.append(finish(bulb))
    for p in parts[1:]:
        p.parent = stem
    export("plant", parts)


def rock_mesh(name: str, subdivisions: int, seed: int) -> bpy.types.Object:
    rnd = random.Random(seed)
    bm = bmesh.new()
    bmesh.ops.create_icosphere(bm, subdivisions=subdivisions, radius=0.5)
    for v in bm.verts:
        n = v.co.normalized()
        bump = 0.75 + 0.35 * math.sin(n.x * 5.0 + seed) * math.cos(n.y * 4.0 - seed) + rnd.uniform(-0.04, 0.04)
        v.co = n * 0.5 * bump
        v.co.z *= 0.6
    bmesh.ops.translate(bm, vec=Vector((0, 0, 0.18)), verts=bm.verts)
    obj = new_object(name, bm)
    set_material_all(obj, make_material("rock", (0.55, 0.3, 0.2)))
    return finish(obj)


def model_rocks() -> None:
    # Each rock has a detailed LOD0 and a simple LOD1 for far away (Unity LOD Group
    # picks them by the _LOD0/_LOD1 names).
    for i in range(2):
        clear_scene()
        lod0 = rock_mesh("rock%d_LOD0" % i, 3, 10 + i)
        lod1 = rock_mesh("rock%d_LOD1" % i, 1, 10 + i)
        export("rock%d" % i, [lod0, lod1])


def model_seat() -> None:
    clear_scene()
    fabric = make_material("seat_fabric", (0.2, 0.25, 0.35))
    frame = make_material("seat_frame", (0.5, 0.5, 0.55))
    bm = cube_bm(0.55, 0.55, 0.12, 0.38)
    back = face_pointing(bm, Vector((0, 1, 0)))
    bm.faces.ensure_lookup_table()
    # Back rest: extrude the top of the back edge upward.
    top = face_pointing(bm, Vector((0, 0, 1)))
    bmesh.ops.inset_individual(bm, faces=[top], thickness=0.03, depth=-0.02)
    bm_back = cube_bm(0.55, 0.1, 0.7, 0.5)
    bmesh.ops.translate(bm_back, vec=Vector((0, 0.25, 0)), verts=bm_back.verts)
    seat = new_object("seat_cushion", bm)
    set_material_all(seat, fabric)
    finish(seat)
    backrest = new_object("seat_back", bm_back)
    set_material_all(backrest, fabric)
    add_and_apply(backrest, "BEVEL", width=0.02, segments=1)
    finish(backrest)
    leg = cylinder_bm(0.05, 0.38, 8)
    leg_obj = new_object("seat_post", leg)
    set_material_all(leg_obj, frame)
    finish(leg_obj)
    backrest.parent = seat
    leg_obj.parent = seat
    export("seat", [seat, backrest, leg_obj])


def model_dashboard() -> None:
    clear_scene()
    body = make_material("dash_body", (0.3, 0.32, 0.36))
    panel = make_material("dash_panel", (0.12, 0.13, 0.15))
    # Box with the top face inset (a panel frame) and the front sloped by moving the back up.
    bm = cube_bm(2.2, 0.6, 0.9, 0.0)
    for v in bm.verts:
        if v.co.z > 0.5 and v.co.y > 0:
            v.co.z += 0.2
    top = face_pointing(bm, Vector((0, 0.3, 1)).normalized())
    bmesh.ops.inset_individual(bm, faces=[top], thickness=0.06, depth=-0.015)
    dash = new_object("dashboard", bm)
    set_face_materials(dash, [body, panel], lambda c, n: 1 if n.z > 0.8 and c.z > 0.9 and abs(c.x) < 1.04 and -0.24 < c.y < 0.24 else 0)
    export("dashboard", [finish(dash)])


def model_button() -> None:
    clear_scene()
    housing = make_material("button_housing", (0.2, 0.2, 0.22))
    cap = make_material("button_cap", (0.9, 0.9, 0.9))
    bm = cylinder_bm(0.04, 0.02, 16)
    top = face_pointing(bm, Vector((0, 0, 1)))
    bmesh.ops.inset_individual(bm, faces=[top], thickness=0.008, depth=-0.005)
    base = new_object("button_base", bm)
    set_material_all(base, housing)
    finish(base)
    bm = cylinder_bm(0.028, 0.02, 16, 0.012)
    top = face_pointing(bm, Vector((0, 0, 1)))
    bmesh.ops.inset_individual(bm, faces=[top], thickness=0.004, depth=0.002)
    cap_obj = new_object("button_cap", bm)
    set_material_all(cap_obj, cap)
    finish(cap_obj)
    cap_obj.parent = base
    export("button", [base, cap_obj])


def model_switch() -> None:
    clear_scene()
    housing = make_material("button_housing", (0.2, 0.2, 0.22))
    metal = make_material("switch_metal", (0.85, 0.85, 0.85))
    bm = cube_bm(0.05, 0.08, 0.02)
    top = face_pointing(bm, Vector((0, 0, 1)))
    bmesh.ops.inset_individual(bm, faces=[top], thickness=0.01, depth=-0.006)
    base = new_object("switch_base", bm)
    set_material_all(base, housing)
    finish(base)
    bm = cylinder_bm(0.006, 0.06, 8, 0.0)
    top = face_pointing(bm, Vector((0, 0, 1)))
    extrude_face(bm, top, Vector((0, 0, 0.012)), 1.6)
    lever = new_object("switch_lever", bm)
    set_material_all(lever, metal)
    finish(lever)
    lever.location = (0, 0, 0.014)
    lever.parent = base
    export("switch", [base, lever])


def model_throttle() -> None:
    clear_scene()
    housing = make_material("button_housing", (0.2, 0.2, 0.22))
    grip = make_material("grip_red", (0.8, 0.15, 0.1))
    bm = cube_bm(0.12, 0.3, 0.05)
    top = face_pointing(bm, Vector((0, 0, 1)))
    bmesh.ops.inset_individual(bm, faces=[top], thickness=0.04, depth=-0.03)
    base = new_object("throttle_base", bm)
    set_material_all(base, housing)
    finish(base)
    bm = cylinder_bm(0.012, 0.2, 8, 0.0)
    top = face_pointing(bm, Vector((0, 0, 1)))
    top = extrude_face(bm, top, Vector((0, 0, 0.01)), 2.5)
    top = extrude_face(bm, top, Vector((0, 0, 0.06)), 1.0)
    top = extrude_face(bm, top, Vector((0, 0, 0.01)), 0.5)
    handle = new_object("throttle_handle", bm)
    set_material_all(handle, grip)
    finish(handle)
    export("throttle", [base, handle])


def model_joystick() -> None:
    clear_scene()
    housing = make_material("button_housing", (0.2, 0.2, 0.22))
    grip = make_material("grip_black", (0.08, 0.08, 0.08))
    bm = cylinder_bm(0.07, 0.04, 16)
    top = face_pointing(bm, Vector((0, 0, 1)))
    extrude_face(bm, top, Vector((0, 0, 0.02)), 0.6)
    base = new_object("joystick_base", bm)
    set_material_all(base, housing)
    finish(base)
    bm = cylinder_bm(0.012, 0.14, 8, 0.0)
    top = face_pointing(bm, Vector((0, 0, 1)))
    top = extrude_face(bm, top, Vector((0, 0, 0.01)), 2.2)
    top = extrude_face(bm, top, Vector((0, 0.01, 0.08)), 1.1)
    top = extrude_face(bm, top, Vector((0, 0, 0.01)), 0.6)
    stick = new_object("joystick_stick", bm)
    set_material_all(stick, grip)
    finish(stick)
    export("joystick", [base, stick])


def model_door() -> None:
    clear_scene()
    metal = make_material("door_metal", (0.6, 0.62, 0.66))
    window = make_material("door_window", (0.2, 0.4, 0.6))
    stripe = make_material("door_stripe", (0.95, 0.65, 0.1))
    # Door panel: a box with loop cuts for a hazard stripe and an inset window.
    bm = cube_bm(1.0, 0.12, 2.1)
    loop_cut(bm, 0.25)
    loop_cut(bm, 0.35)
    front = None
    bm.faces.ensure_lookup_table()
    for f in bm.faces:
        c = f.calc_center_median()
        if f.normal.y < -0.9 and c.z > 0.4:
            front = f
    bmesh.ops.inset_individual(bm, faces=[front], thickness=0.25, depth=-0.03)
    door = new_object("door", bm)

    def pick(c: Vector, n: Vector) -> int:
        if n.y < -0.9 and 1.0 < c.z < 1.9 and abs(c.x) < 0.3:
            return 1
        if 0.25 < c.z < 0.35:
            return 2
        return 0
    set_face_materials(door, [metal, window, stripe], pick)
    export("door", [finish(door)])


def tube_along_y(radius: float, length: float, segments: int, center: Vector) -> bmesh.types.BMesh:
    bm = cylinder_bm(radius, length, segments, -length * 0.5)
    bmesh.ops.rotate(bm, verts=bm.verts, cent=Vector(), matrix=Matrix.Rotation(math.radians(90), 3, "X"))
    bmesh.ops.translate(bm, vec=center, verts=bm.verts)
    return bm


def model_shuttle() -> None:
    clear_scene()
    hull_img = paint_image("shuttle_hull", 128, (0.46, 0.46, 0.45), (0.36, 0.33, 0.3), 140, 0.35)
    hull = make_texture_material("shuttle_hull", hull_img)
    dark = make_material("shuttle_dark", (0.08, 0.08, 0.09))
    glass = make_material("shuttle_glass", (0.05, 0.12, 0.16))
    stripe = make_material("shuttle_stripe", (0.6, 0.35, 0.05))
    nozzle = make_material("shuttle_nozzle", (0.9, 0.3, 0.1), 1.5)
    beacon = make_material("shuttle_beacon", (1.0, 0.05, 0.02), 4.0)
    # Fuselage: a box with loop cuts along its length; the right half is cut away and
    # rebuilt by the Mirror modifier. The front face is extruded twice into a nose,
    # side panels are inset to make panel lines, then a Bevel modifier rounds every
    # edge. The door side (+X) stays flat where the door is.
    bm = cube_bm(4.2, 8.6, 3.5, 0.35)
    # Nose and tail first, on the whole box, so the nose stays one piece.
    nose = face_pointing(bm, Vector((0, 1, 0)))
    nose = extrude_face(bm, nose, Vector((0, 1.7, -0.35)), 0.62)
    nose = extrude_face(bm, nose, Vector((0, 1.0, -0.45)), 0.3)
    tail = face_pointing(bm, Vector((0, -1, 0)))
    bmesh.ops.inset_individual(bm, faces=[tail], thickness=0.35, depth=-0.3)
    for y in (-3.0, -1.2, 0.2, 2.2):
        loop_cut(bm, y, Vector((0, 1, 0)))
    loop_cut(bm, 0.6)
    loop_cut(bm, 2.7)
    loop_cut(bm, 3.2)
    # Slope the upper and lower sides inward so it is not a plain box.
    for vtx in bm.verts:
        if vtx.co.z > 3.3:
            vtx.co.x *= 0.72
        elif vtx.co.z < 0.5:
            vtx.co.x *= 0.82
    geom = list(bm.verts) + list(bm.edges) + list(bm.faces)
    bmesh.ops.bisect_plane(bm, geom=geom, plane_co=Vector(), plane_no=Vector((1, 0, 0)), clear_inner=True)
    # Recessed panels on the side and roof (not where the door is).
    bm.faces.ensure_lookup_table()
    panels = []
    for f in bm.faces:
        c = f.calc_center_median()
        door_area = f.normal.x > 0.9 and -1.3 < c.y < 0.3
        if (f.normal.x > 0.9 or f.normal.z > 0.9) and not door_area and -4.2 < c.y < 4.2:
            panels.append(f)
    bmesh.ops.inset_individual(bm, faces=panels, thickness=0.08, depth=-0.03)
    body = new_object("shuttle_hull", bm)
    m = body.modifiers.new("mirror", "MIRROR")
    m.use_clip = True
    m.use_mirror_merge = True
    bpy.context.view_layer.objects.active = body
    bpy.ops.object.modifier_apply(modifier=m.name)
    add_and_apply(body, "BEVEL", width=0.12, segments=2, limit_method="ANGLE")

    def pick(c: Vector, n: Vector) -> int:
        if c.y > 4.4 and n.z > 0.25:
            return 2
        if c.z < 0.55:
            return 1
        if 2.55 < c.z < 2.8 and abs(n.x) > 0.8:
            return 3
        return 0
    set_face_materials(body, [hull, dark, glass, stripe], pick)
    finish(body)
    parts = [body]

    def add(name: str, bm: bmesh.types.BMesh, mat) -> bpy.types.Object:
        o = new_object(name, bm)
        set_material_all(o, mat)
        finish(o)
        parts.append(o)
        return o

    # Two engines at the back, each a tube with a glowing nozzle inset at the end.
    for side in (-1, 1):
        bm = tube_along_y(0.62, 2.6, 14, Vector((side * 1.45, -5.0, 1.75)))
        back = face_pointing(bm, Vector((0, -1, 0)))
        bmesh.ops.inset_individual(bm, faces=[back], thickness=0.12, depth=0.25)
        o = add("shuttle_engine", bm, hull)
        o.data.materials.append(nozzle)
        for poly in o.data.polygons:
            if poly.normal.y < -0.9 and Vector(poly.center).y > -6.2:
                poly.material_index = 1
        # Short pylon joining the engine to the hull.
        bm = cube_bm(0.5, 1.6, 0.4, 1.55)
        bmesh.ops.translate(bm, vec=Vector((side * 0.95, -4.4, 0)), verts=bm.verts)
        add("shuttle_pylon", bm, dark)
    # High swept wings above head height, with red lights at the tips.
    for side in (-1, 1):
        bm = cube_bm(1.6, 2.4, 0.14, 3.0)
        bmesh.ops.translate(bm, vec=Vector((side * 2.9, -3.0, 0)), verts=bm.verts)
        outer = face_pointing(bm, Vector((side, 0, 0)))
        extrude_face(bm, outer, Vector((side * 0.9, -0.8, 0.15)), 0.45)
        add("shuttle_wing", bm, hull)
        bm = bmesh.new()
        bmesh.ops.create_icosphere(bm, subdivisions=1, radius=0.08)
        bmesh.ops.translate(bm, vec=Vector((side * 4.6, -3.8, 3.25)), verts=bm.verts)
        add("shuttle_beacon", bm, beacon)
    # Tail fin: a thin box on the roof, top face extruded up and back.
    bm = cube_bm(0.16, 2.2, 0.3, 3.75)
    bmesh.ops.translate(bm, vec=Vector((0, -3.2, 0)), verts=bm.verts)
    top = face_pointing(bm, Vector((0, 0, 1)))
    extrude_face(bm, top, Vector((0, -0.9, 1.3)), 0.5)
    add("shuttle_fin", bm, hull)
    # Antenna dish on the roof.
    bm = bmesh.new()
    bmesh.ops.create_cone(bm, cap_ends=True, cap_tris=False, segments=12, radius1=0.05, radius2=0.45, depth=0.25)
    bmesh.ops.translate(bm, vec=Vector((-1.0, 1.5, 4.15)), verts=bm.verts)
    add("shuttle_dish", bm, dark)
    # Landing legs: an angled strut and a round foot pad at each corner.
    for (x, y) in ((1.7, 2.8), (-1.7, 2.8), (1.7, -3.2), (-1.7, -3.2)):
        sx = 1 if x > 0 else -1
        bm = cylinder_bm(0.09, 1.1, 8, 0.0)
        bmesh.ops.rotate(bm, verts=bm.verts, cent=Vector(), matrix=Matrix.Rotation(math.radians(-sx * 25), 3, "Y"))
        bmesh.ops.translate(bm, vec=Vector((x + sx * 0.35, y, 0.05)), verts=bm.verts)
        add("shuttle_leg", bm, dark)
        bm = cylinder_bm(0.3, 0.08, 12, 0.0)
        bmesh.ops.translate(bm, vec=Vector((x + sx * 0.6, y, 0)), verts=bm.verts)
        add("shuttle_foot", bm, dark)
    # Door frame on the right side (+X), around the doorway at y -0.5.
    for (cy, cz, sy, sz) in ((-1.08, 1.6, 0.16, 2.3), (0.08, 1.6, 0.16, 2.3), (-0.5, 2.72, 1.32, 0.16)):
        bm = cube_bm(0.12, sy, sz, cz - sz * 0.5)
        bmesh.ops.translate(bm, vec=Vector((2.12, cy, 0)), verts=bm.verts)
        add("shuttle_doorframe", bm, stripe)
    for p in parts[1:]:
        p.parent = body
    export("shuttle", parts)


def model_cell() -> None:
    # Power cell: a capsule with dark caps and a glowing band (loop cuts pick the band).
    clear_scene()
    metal = make_material("cell_metal", (0.25, 0.26, 0.28))
    core = make_material("cell_core", (0.2, 0.9, 1.0), 3.0)
    bm = cylinder_bm(0.06, 0.24, 12, 0.0)
    loop_cut(bm, 0.06)
    loop_cut(bm, 0.18)
    for f in (face_pointing(bm, Vector((0, 0, 1))), face_pointing(bm, Vector((0, 0, -1)))):
        bmesh.ops.inset_individual(bm, faces=[f], thickness=0.015, depth=0.01)
    cell = new_object("cell", bm)
    set_face_materials(cell, [metal, core], lambda c, n: 1 if 0.06 < c.z < 0.18 and abs(n.z) < 0.5 else 0)
    export("cell", [finish(cell)])


def model_power_port() -> None:
    # Panel on the hull with three round holes for the power cells.
    clear_scene()
    metal = make_material("port_metal", (0.2, 0.21, 0.22))
    stripe = make_material("shuttle_stripe", (0.6, 0.35, 0.05))
    bm = cube_bm(0.12, 0.9, 0.5, 0.0)
    bmesh.ops.translate(bm, vec=Vector((0, 0, -0.25)), verts=bm.verts)
    for y in (-0.28, 0.0, 0.28):
        loop_cut(bm, y - 0.09, Vector((0, 1, 0)))
        loop_cut(bm, y + 0.09, Vector((0, 1, 0)))
    bm.faces.ensure_lookup_table()
    holes = []
    for f in bm.faces:
        c = f.calc_center_median()
        if f.normal.x > 0.9 and min(abs(c.y - y) for y in (-0.28, 0.0, 0.28)) < 0.05:
            holes.append(f)
    bmesh.ops.inset_individual(bm, faces=holes, thickness=0.02, depth=-0.06)
    port = new_object("port", bm)
    set_face_materials(port, [metal, stripe], lambda c, n: 1 if abs(c.z) > 0.2 else 0)
    export("power_port", [finish(port)])


def model_wreck() -> None:
    # A crashed probe: a dented tube lying tilted in the dirt, a bent dish and broken
    # solar panels.
    clear_scene()
    rust_img = paint_image("wreck_rust", 128, (0.3, 0.27, 0.25), (0.35, 0.17, 0.08), 70)
    rust = make_texture_material("wreck_rust", rust_img)
    dark = make_material("wreck_dark", (0.06, 0.06, 0.07))
    panel = make_material("wreck_panel", (0.06, 0.1, 0.2))
    parts = []

    def add(name, bm, mat):
        o = new_object(name, bm)
        set_material_all(o, mat)
        finish(o)
        parts.append(o)
        return o

    bm = tube_along_y(0.9, 3.4, 12, Vector((0, 0, 0.6)))
    rnd = random.Random(3)
    for vtx in bm.verts:
        vtx.co += Vector((rnd.uniform(-0.06, 0.06), rnd.uniform(-0.06, 0.06), rnd.uniform(-0.06, 0.06)))
    front = face_pointing(bm, Vector((0, 1, 0)))
    bmesh.ops.inset_individual(bm, faces=[front], thickness=0.2, depth=-0.5)
    bmesh.ops.rotate(bm, verts=bm.verts, cent=Vector(), matrix=Matrix.Rotation(math.radians(14), 3, "X") @ Matrix.Rotation(math.radians(8), 3, "Y"))
    body = add("wreck_body", bm, rust)
    bm = bmesh.new()
    bmesh.ops.create_cone(bm, cap_ends=True, cap_tris=False, segments=14, radius1=0.1, radius2=1.0, depth=0.35)
    bmesh.ops.rotate(bm, verts=bm.verts, cent=Vector(), matrix=Matrix.Rotation(math.radians(70), 3, "X") @ Matrix.Rotation(math.radians(25), 3, "Y"))
    bmesh.ops.translate(bm, vec=Vector((1.6, 1.2, 0.45)), verts=bm.verts)
    add("wreck_dish", bm, rust)
    for (x, y, rz, ry) in ((-1.5, 0.4, 20, 35), (-2.3, -1.4, -50, -10), (1.3, -1.6, 70, 15)):
        bm = cube_bm(1.4, 0.8, 0.04, 0.0)
        bmesh.ops.rotate(bm, verts=bm.verts, cent=Vector(), matrix=Matrix.Rotation(math.radians(rz), 3, "Z") @ Matrix.Rotation(math.radians(ry), 3, "Y"))
        bmesh.ops.translate(bm, vec=Vector((x, y, 0.25)), verts=bm.verts)
        add("wreck_panel", bm, panel)
    bm = cube_bm(0.5, 0.5, 0.5, 0.0)
    bmesh.ops.rotate(bm, verts=bm.verts, cent=Vector(), matrix=Matrix.Rotation(math.radians(30), 3, "Z"))
    bmesh.ops.translate(bm, vec=Vector((0.8, -2.2, 0)), verts=bm.verts)
    add("wreck_box", bm, dark)
    for p in parts[1:]:
        p.parent = body
    export("wreck", parts)


def model_monolith() -> None:
    # A tall carved stone of the alien shrine. The top face is extruded and narrowed,
    # and three faces on the front are inset into glowing glyphs.
    clear_scene()
    stone = make_material("monolith_stone", (0.12, 0.11, 0.11))
    glyph = make_material("monolith_glyph", (0.6, 0.05, 0.05), 2.0)
    bm = cube_bm(0.9, 0.5, 2.6, 0.0)
    for z in (0.8, 1.3, 1.8, 2.2):
        loop_cut(bm, z)
    top = face_pointing(bm, Vector((0, 0, 1)))
    top = extrude_face(bm, top, Vector((0, 0, 0.5)), 0.55)
    extrude_face(bm, top, Vector((0, 0, 0.25)), 0.2)
    bm.faces.ensure_lookup_table()
    marks = [f for f in bm.faces if f.normal.y < -0.9 and (0.8 < f.calc_center_median().z < 1.3 or 1.8 < f.calc_center_median().z < 2.2)]
    bmesh.ops.inset_individual(bm, faces=marks, thickness=0.12, depth=-0.03)
    rnd = random.Random(9)
    for vtx in bm.verts:
        vtx.co.x += rnd.uniform(-0.03, 0.03)
        vtx.co.y += rnd.uniform(-0.02, 0.02)
    o = new_object("monolith", bm)

    def pick(c: Vector, n: Vector) -> int:
        recessed = n.y < -0.9 and c.y > -0.24 and (0.9 < c.z < 1.2 or 1.9 < c.z < 2.1)
        return 1 if recessed else 0
    set_face_materials(o, [stone, glyph], pick)
    export("monolith", [finish(o)])


def model_altar() -> None:
    clear_scene()
    stone = make_material("monolith_stone", (0.12, 0.11, 0.11))
    glyph = make_material("monolith_glyph", (0.6, 0.05, 0.05), 2.0)
    bm = cylinder_bm(0.7, 0.6, 8, 0.0)
    top = face_pointing(bm, Vector((0, 0, 1)))
    bmesh.ops.inset_individual(bm, faces=[top], thickness=0.15, depth=-0.06)
    loop_cut(bm, 0.3)
    o = new_object("altar", bm)
    set_face_materials(o, [stone, glyph], lambda c, n: 1 if 0.25 < c.z < 0.35 and abs(n.z) < 0.5 else 0)
    export("altar", [finish(o)])


def model_hut() -> None:
    # Alien dwelling: half a squashed sphere with a dark doorway, plus a spike on top.
    clear_scene()
    mud = make_material("hut_mud", (0.22, 0.14, 0.1))
    dark = make_material("hut_dark", (0.02, 0.02, 0.02))
    light = make_material("hut_light", (0.9, 0.35, 0.1), 1.2)
    bm = bmesh.new()
    bmesh.ops.create_uvsphere(bm, u_segments=16, v_segments=10, radius=2.0)
    bmesh.ops.delete(bm, geom=[vv for vv in bm.verts if vv.co.z < -0.01], context="VERTS")
    bmesh.ops.scale(bm, vec=Vector((1.0, 1.0, 0.8)), verts=bm.verts)
    bm.faces.ensure_lookup_table()
    door = [f for f in bm.faces if f.normal.y < -0.85 and f.calc_center_median().z < 0.8]
    bmesh.ops.inset_region(bm, faces=door, thickness=0.06, depth=-0.25)
    o = new_object("hut", bm)

    def pick(c: Vector, n: Vector) -> int:
        if c.y < -1.6 and c.z < 0.75 and n.y > -0.5:
            return 1
        if c.y < -1.7 and c.z < 0.8:
            return 2
        return 0
    set_face_materials(o, [mud, dark, light], pick)
    add_and_apply(o, "SOLIDIFY", thickness=0.15)
    finish(o)
    bm = bmesh.new()
    bmesh.ops.create_cone(bm, cap_ends=True, cap_tris=False, segments=6, radius1=0.15, radius2=0.0, depth=1.2)
    bmesh.ops.translate(bm, vec=Vector((0, 0, 2.0)), verts=bm.verts)
    spike = new_object("hut_spike", bm)
    set_material_all(spike, mud)
    finish(spike)
    spike.parent = o
    export("hut", [o, spike])


def model_bones() -> None:
    # The skeleton of a huge creature half sunk in the dust: a curved spine and ribs,
    # made with the Skin modifier along arcs, and a long skull.
    clear_scene()
    bone = make_material("bone", (0.55, 0.5, 0.42))
    v = []
    e = []
    r = []
    spine_start = 0
    for i in range(14):
        t = i / 13.0
        v.append((0.0, -7.0 + 14.0 * t, 1.6 + math.sin(t * math.pi) * 1.4))
        r.append((0.28 - 0.12 * abs(t - 0.4), 0.28 - 0.12 * abs(t - 0.4)))
        if i > 0:
            e.append((i - 1, i))
    for k in range(1, 12, 2):
        sp = v[spine_start + k]
        for side in (-1, 1):
            prev = spine_start + k
            for j in range(1, 6):
                a = j / 5.0 * math.radians(115)
                span = 3.2 - abs(k - 6) * 0.2
                v.append((side * math.sin(a) * span, sp[1] + j * 0.1, sp[2] - (1.0 - math.cos(a)) * span * 0.9))
                r.append((0.12 - j * 0.015, 0.12 - j * 0.015))
                e.append((prev, len(v) - 1))
                prev = len(v) - 1
    o = skin_object("bones", v, e, r, 1)
    set_material_all(o, bone)
    finish_smooth(o)
    bm = bmesh.new()
    bmesh.ops.create_uvsphere(bm, u_segments=12, v_segments=8, radius=1.0)
    bmesh.ops.scale(bm, vec=Vector((0.8, 1.8, 0.7)), verts=bm.verts)
    bmesh.ops.rotate(bm, verts=bm.verts, cent=Vector(), matrix=Matrix.Rotation(math.radians(-20), 3, "X"))
    bmesh.ops.translate(bm, vec=Vector((0.3, 8.4, 0.6)), verts=bm.verts)
    skull = new_object("bones_skull", bm)
    set_material_all(skull, bone)
    finish_smooth(skull)
    skull.parent = o
    export("bones", [o, skull])


def model_crater() -> None:
    # A low ring of raised ground, built as a grid in polar coordinates.
    clear_scene()
    dirt = make_material("crater_dirt", (0.3, 0.16, 0.11))
    bm = bmesh.new()
    rings = [4.0, 5.0, 5.8, 6.5, 7.5, 9.0]
    heights = [-0.05, 0.4, 0.75, 0.6, 0.25, -0.05]
    seg = 28
    rows = []
    for (rad, h) in zip(rings, heights):
        row = []
        for k in range(seg):
            a = k / seg * math.pi * 2.0
            wob = 1.0 + 0.06 * math.sin(a * 3.0) + 0.04 * math.cos(a * 5.0)
            row.append(bm.verts.new((math.cos(a) * rad * wob, math.sin(a) * rad * wob, h * wob)))
        rows.append(row)
    for i in range(len(rows) - 1):
        for k in range(seg):
            a = rows[i][k]
            b = rows[i][(k + 1) % seg]
            c = rows[i + 1][(k + 1) % seg]
            d = rows[i + 1][k]
            bm.faces.new((a, d, c, b))
    bm.normal_update()
    o = new_object("crater", bm)
    set_material_all(o, dirt)
    for poly in o.data.polygons:
        poly.use_smooth = True
    merge_close(o)
    smart_uv(o)
    export("crater", [o])


def main() -> None:
    os.makedirs(OUT_DIR, exist_ok=True)
    os.makedirs(TEX_DIR, exist_ok=True)
    model_bottle()
    model_bottle_broken()
    model_flag()
    model_alien()
    model_plant()
    model_rocks()
    model_seat()
    model_dashboard()
    model_button()
    model_switch()
    model_throttle()
    model_joystick()
    model_door()
    model_shuttle()
    model_cell()
    model_power_port()
    model_wreck()
    model_monolith()
    model_altar()
    model_hut()
    model_bones()
    model_crater()
    print("ALL MODELS DONE")


main()
