"""Build a black suit (jacket, cuffs, hem, trousers, tie) for Camila from her own meshes.

The body mesh has no faces under her blouse/skirt, so:
  jacket  = blouse mesh pushed outward
  cuffs   = body arm faces beyond the blouse sleeves
  hem     = lofted tube around the hips
  trousers= lofted tubes along each leg
  tie     = strip of the blouse front
Skeleton weights come from the blouse (jacket, tie) or from the nearest body vertex (lofted parts).
"""
import bpy, bmesh, sys, os, math
from mathutils import Vector, kdtree

fbx, out_dir = sys.argv[sys.argv.index("--") + 1:][:2]
os.makedirs(out_dir, exist_ok=True)
bpy.ops.wm.read_factory_settings(use_empty=True)
bpy.ops.import_scene.fbx(filepath=fbx)

arm = next(o for o in bpy.data.objects if o.type == "ARMATURE")
body = bpy.data.objects["CC_Base_Body"]
blouse = bpy.data.objects["Rolled_sleeves_shirt"]
mw_b, mw_s = body.matrix_world.copy(), blouse.matrix_world.copy()
gname = [g.name for g in body.vertex_groups]

# ---- body vertex table (world position, normal, summed weights per family, raw weights)
bm0 = bmesh.new()
bm0.from_mesh(body.data)
dl = bm0.verts.layers.deform.verify()
bm0.normal_update()
FAMILIES = ("Spine", "Waist", "Rib", "Breast", "Clavicle", "Upperarm", "Forearm", "Elbow", "Hand", "Thumb",
            "Index", "Mid", "Ring", "Pinky", "Thigh", "Calf", "Knee", "Foot", "Toe", "Pelvis", "Neck", "Head", "Jaw")
rows = []
for v in bm0.verts:
    fam = {}
    for gi, wt in v[dl].items():
        for k in FAMILIES:
            if k in gname[gi]:
                fam[k] = fam.get(k, 0.0) + wt
                break
    rows.append({"p": mw_b @ v.co, "n": (mw_b.to_3x3() @ v.normal).normalized(), "fam": fam, "w": dict(v[dl].items())})
bm0.free()
kd = kdtree.KDTree(len(rows))
for i, r in enumerate(rows):
    kd.insert(r["p"], i)
kd.balance()


def fam(r, *keys):
    return sum(r["fam"].get(k, 0.0) for k in keys)


# ---- landmarks from the data
blouse_zs = [(mw_s @ v.co).z for v in blouse.data.vertices]
blouse_bottom, blouse_top = min(blouse_zs), max(blouse_zs)
waist_z = blouse_bottom + 0.06
hem_z = blouse_bottom - 0.20
print("LANDMARK waist", round(waist_z, 3), "blouse", round(blouse_bottom, 3), round(blouse_top, 3), "hem", round(hem_z, 3))
by = [r["p"].y for r in rows if fam(r, "Breast") > 0.5]
sy = [r["p"].y for r in rows if fam(r, "Spine") > 0.5]
front = 1.0 if sum(by) / len(by) > sum(sy) / len(sy) else -1.0
front_dir = Vector((0, front, 0))
print("FRONT_SIGN_Y", front)

JACKET_OFF, TIE_OFF, TROUSER_OFF = 0.012, 0.019, 0.010


def finish(name, bm, color, src_obj, group_names):
    for f in bm.faces:
        f.material_index = 0
        f.smooth = True
    me = bpy.data.meshes.new(name)
    bm.to_mesh(me)
    bm.free()
    mat = bpy.data.materials.new(name + "_Mat")
    mat.use_nodes = True
    mat.node_tree.nodes["Principled BSDF"].inputs["Base Color"].default_value = color
    mat.node_tree.nodes["Principled BSDF"].inputs["Roughness"].default_value = 0.8
    mat.diffuse_color = color
    me.materials.append(mat)
    ob = bpy.data.objects.new(name, me)
    for g in group_names:
        ob.vertex_groups.new(name=g)
    ob.parent = src_obj.parent
    ob.matrix_parent_inverse = src_obj.matrix_parent_inverse.copy()
    ob.matrix_basis = src_obj.matrix_basis.copy()
    mod = ob.modifiers.new("Armature", "ARMATURE")
    mod.object = arm
    bpy.context.scene.collection.objects.link(ob)
    weighted = sum(1 for v in me.vertices if v.groups)
    print("PART", name, "verts", len(me.vertices), "faces", len(me.polygons), "weighted", weighted)
    return ob


def from_blouse(name, color, offset, drop=None, keep=None):
    bm = bmesh.new()
    bm.from_mesh(blouse.data)
    bm.normal_update()
    bm.verts.ensure_lookup_table()
    mi = mw_s.inverted()
    n3 = mw_s.to_3x3()
    info = [(mw_s @ v.co, (n3 @ v.normal).normalized()) for v in bm.verts]
    kill = [v for v in bm.verts if (drop and drop(*info[v.index])) or (keep and not keep(*info[v.index]))]
    for v in bm.verts:
        p, n = info[v.index]
        v.co = mi @ (p + n * offset)
    bmesh.ops.delete(bm, geom=kill, context="VERTS")
    return finish(name, bm, color, blouse, [g.name for g in blouse.vertex_groups])


def v_open(p, n):
    if n.dot(front_dir) < 0.15 or not (waist_z <= p.z <= blouse_top + 0.03):
        return False
    t = max(0.0, min(1.0, (p.z - waist_z) / (blouse_top - waist_z)))
    return abs(p.x) < 0.012 + 0.075 * t


def tie_keep(p, n):
    zb, zt = waist_z - 0.06, blouse_top - 0.05
    if n.dot(front_dir) < 0.15 or not (zb <= p.z <= zt):
        return False
    t = (p.z - zb) / (zt - zb)
    return abs(p.x) < 0.012 + 0.010 * t


def cuffs():
    bm = bmesh.new()
    bm.from_mesh(body.data)
    bm.normal_update()
    bm.verts.ensure_lookup_table()
    mi = mw_b.inverted()
    sleeve_end = max(abs((mw_s @ v.co).x) for v in blouse.data.vertices)
    def ok(i):
        r = rows[i]
        return fam(r, "Upperarm", "Forearm", "Elbow") > 0.5 and fam(r, "Hand", "Thumb", "Index", "Mid", "Ring", "Pinky") < 0.5 \
            and abs(r["p"].x) >= sleeve_end - 0.01
    kill = [v for v in bm.verts if not ok(v.index)]
    for v in bm.verts:
        r = rows[v.index]
        v.co = mi @ (r["p"] + r["n"] * JACKET_OFF)
    bmesh.ops.delete(bm, geom=kill, context="VERTS")
    return finish("Suit_Cuffs", bm, (0.025, 0.025, 0.03, 1), body, gname)


def loft(name, color, rings, off, segments=28):
    """rings: list of (cx, cy, z, rx, ry) in world space."""
    bm = bmesh.new()
    dl2 = bm.verts.layers.deform.verify()
    mi = mw_b.inverted()
    grid = []
    for cx, cy, z, rx, ry in rings:
        row = []
        for k in range(segments):
            t = 2 * math.pi * k / segments
            p = Vector((cx + (rx + off) * math.cos(t), cy + (ry + off) * math.sin(t), z))
            v = bm.verts.new(mi @ p)
            _, idx, _ = kd.find(p)
            for gi, wt in rows[idx]["w"].items():
                v[dl2][gi] = wt
            row.append(v)
        grid.append(row)
    for a, b in zip(grid, grid[1:]):
        for k in range(segments):
            bm.faces.new((a[k], a[(k + 1) % segments], b[(k + 1) % segments], b[k]))
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    return finish(name, bm, color, body, gname)


def slice_ring(sel, z0, half=0.026):
    pts = [r["p"] for r in rows if sel(r) and abs(r["p"].z - z0) < half]
    if len(pts) < 6:
        return None
    cx = (min(p.x for p in pts) + max(p.x for p in pts)) / 2
    cy = (min(p.y for p in pts) + max(p.y for p in pts)) / 2
    rx = (max(p.x for p in pts) - min(p.x for p in pts)) / 2
    ry = (max(p.y for p in pts) - min(p.y for p in pts)) / 2
    return (cx, cy, z0, rx, ry)


def fill(rings):
    out = list(rings)
    for i, r in enumerate(out):
        if r is None:
            prev = next((x for x in reversed(out[:i]) if x), None)
            nxt = next((x for x in out[i + 1:] if x), None)
            ref = prev or nxt
            if ref:
                out[i] = ref
    return out


def zs(top, bottom, step):
    z = top
    while z >= bottom - 1e-6:
        yield z
        z -= step


BLACK = (0.025, 0.025, 0.03, 1)
parts = [
    from_blouse("Suit_Jacket", BLACK, JACKET_OFF, drop=v_open),
    from_blouse("Suit_Tie", (0.01, 0.01, 0.012, 1), TIE_OFF, keep=tie_keep),
    cuffs(),
]

# hem: tube around the hips from the blouse bottom to the jacket hem
hip_sel = lambda r: fam(r, "Pelvis", "Waist") > 0.5
hem_rings = [slice_ring(hip_sel, z) for z in zs(blouse_bottom + 0.01, hem_z, 0.03)]
hem_rings = [r for r in fill(hem_rings) if r]
print("HEM_RINGS", len(hem_rings))
if len(hem_rings) >= 2:
    parts.append(loft("Suit_Hem", BLACK, hem_rings, JACKET_OFF))

# trousers: one tube per leg, from the waist to just above the ankle
trouser_parts = []
for side, label in ((1, "L"), (-1, "R")):
    sel = (lambda s: lambda r: (fam(r, "Thigh", "Calf", "Knee", "Pelvis") > 0.4 and fam(r, "Foot", "Toe") < 0.4
                                 and r["p"].x * s > 0.005))(side)
    rings = [slice_ring(sel, z) for z in zs(blouse_bottom + 0.02, 0.11, 0.04)]
    rings = [r for r in fill(rings) if r]
    print("LEG_RINGS", label, len(rings))
    if len(rings) >= 2:
        trouser_parts.append(loft("Suit_Trouser_" + label, BLACK, rings, TROUSER_OFF))
parts += trouser_parts

# ---- preview
for n in ("Knee_length_skirt",):
    bpy.data.objects[n].hide_render = True
    bpy.data.objects[n].hide_viewport = True
mods = []
for o in bpy.data.objects:
    for m in o.modifiers:
        if m.type == "ARMATURE":
            mods.append((m, m.show_viewport, m.show_render))
            m.show_viewport = m.show_render = False


def tint(objname, color):
    o = bpy.data.objects.get(objname)
    if o:
        for m in o.data.materials:
            if m:
                m.diffuse_color = color


tint("CC_Base_Body", (0.75, 0.55, 0.42, 1))
tint("Rolled_sleeves_shirt", (0.9, 0.9, 0.9, 1))
tint("Side_part_wavy", (0.06, 0.04, 0.03, 1))
tint("High_Heels", (0.02, 0.02, 0.02, 1))
sc = bpy.context.scene
world = bpy.data.worlds.new("w")
world.color = (0.45, 0.5, 0.58)
sc.world = world
sc.render.engine = "BLENDER_WORKBENCH"
sc.display.shading.color_type = "MATERIAL"
sc.display.shading.light = "STUDIO"
sc.render.resolution_x, sc.render.resolution_y = 700, 1000
cd = bpy.data.cameras.new("cam")
cd.type = "ORTHO"
cd.ortho_scale = 2.0
cam = bpy.data.objects.new("cam", cd)
sc.collection.objects.link(cam)
sc.camera = cam
for label, loc, rot in (
    ("front", (0, front * 4, 0.9), (math.radians(90), 0, math.radians(180 if front > 0 else 0))),
    ("side", (4, 0, 0.9), (math.radians(90), 0, math.radians(90))),
):
    cam.location, cam.rotation_euler = loc, rot
    sc.render.filepath = os.path.join(out_dir, f"preview_{label}.png")
    bpy.ops.render.render(write_still=True)
for m, vp, rn in mods:
    m.show_viewport, m.show_render = vp, rn

# ---- export: skeleton + suit parts only
bpy.ops.object.select_all(action="DESELECT")
for ob in [arm] + parts:
    ob.select_set(True)
bpy.context.view_layer.objects.active = arm
bpy.ops.export_scene.fbx(filepath=os.path.join(out_dir, "Susan_Suit.fbx"), use_selection=True,
                         object_types={"ARMATURE", "MESH"}, add_leaf_bones=False, bake_anim=False)
print("DONE")
