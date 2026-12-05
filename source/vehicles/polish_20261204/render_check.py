# 전차 · 트럭 표면 점검 렌더 (2026-12-04, 사용자: "탱크하고 트럭 가져가서 매끄럽지 못한 면들을 다듬어서 보여줘")
# 실행: blender -b --factory-startup -P render_check.py -- <fbx 또는 blend> <출력 폴더> <이름>
# 같은 각도에서 질감 판(texture) · 회색 점토 판(clay, 표면 굴곡이 잘 보임)을 찍고, 메시 통계(면 수 · 비다양체 모서리 · 겹친 점)를 적는다.
import bpy, bmesh, math, os, sys, json
from mathutils import Vector

argv = sys.argv[sys.argv.index("--") + 1:]
src, out, name = argv[0], argv[1], argv[2]
os.makedirs(out, exist_ok=True)
if src.lower().endswith(".blend"):
    bpy.ops.wm.open_mainfile(filepath=src)
elif src.lower().endswith(".obj"):
    bpy.ops.wm.read_factory_settings(use_empty=True)
    bpy.ops.wm.obj_import(filepath=src, forward_axis="NEGATIVE_Z", up_axis="Y")  # Unity 좌표(빌드 그대로 뽑은 것)
else:
    bpy.ops.wm.read_factory_settings(use_empty=True)
    bpy.ops.import_scene.fbx(filepath=src)
meshes = [o for o in bpy.context.scene.objects if o.type == "MESH" and o.visible_get()]

stats = {}
for o in meshes:
    bm = bmesh.new(); bm.from_mesh(o.data)
    nonman = sum(1 for e in bm.edges if not e.is_manifold)
    dup = len(bmesh.ops.find_doubles(bm, verts=bm.verts, dist=1e-5)["targetmap"])
    stats[o.name] = {"verts": len(bm.verts), "faces": len(bm.faces), "tris": sum(1 for f in bm.faces if len(f.verts) == 3),
                     "nonmanifold_edges": nonman, "doubles": dup, "smooth_faces": sum(1 for f in bm.faces if f.smooth),
                     "dims": [round(d, 3) for d in o.dimensions], "materials": [m.name for m in o.data.materials if m]}
    bm.free()
json.dump(stats, open(os.path.join(out, name + "_stats.json"), "w", encoding="utf-8"), ensure_ascii=False, indent=1)

pts = [o.matrix_world @ Vector(c) for o in meshes for c in o.bound_box]
lo = Vector((min(p.x for p in pts), min(p.y for p in pts), min(p.z for p in pts)))
hi = Vector((max(p.x for p in pts), max(p.y for p in pts), max(p.z for p in pts)))
center, size = (lo + hi) / 2, (hi - lo).length
scene = bpy.context.scene
engines = bpy.types.RenderSettings.bl_rna.properties["engine"].enum_items.keys()
scene.render.engine = "BLENDER_EEVEE_NEXT" if "BLENDER_EEVEE_NEXT" in engines else "BLENDER_EEVEE"
scene.render.resolution_x, scene.render.resolution_y = 1400, 900
world = bpy.data.worlds.new("w"); scene.world = world; world.use_nodes = True
nt = world.node_tree
bg = nt.nodes.get("Background") or nt.nodes.new("ShaderNodeBackground")
wo = nt.nodes.get("World Output") or nt.nodes.new("ShaderNodeOutputWorld")
nt.links.new(bg.outputs[0], wo.inputs[0])
bg.inputs[0].default_value = (0.42, 0.44, 0.47, 1); bg.inputs[1].default_value = 0.7
for nm, energy, rot in (("sun", 3.5, (50, 0, 35)), ("rim", 1.5, (70, 0, 200))):
    l = bpy.data.objects.new(nm, bpy.data.lights.new(nm, "SUN")); scene.collection.objects.link(l)
    l.data.energy = energy; l.rotation_euler = tuple(math.radians(a) for a in rot)
cam = bpy.data.objects.new("cam", bpy.data.cameras.new("cam")); scene.collection.objects.link(cam); scene.camera = cam
cam.data.lens = 50

clay = bpy.data.materials.new("clay"); clay.use_nodes = True
cn = clay.node_tree
pb = cn.nodes.get("Principled BSDF") or cn.nodes.new("ShaderNodeBsdfPrincipled")
mo = cn.nodes.get("Material Output") or cn.nodes.new("ShaderNodeOutputMaterial")
cn.links.new(pb.outputs[0], mo.inputs[0])
pb.inputs["Base Color"].default_value = (0.62, 0.62, 0.6, 1); pb.inputs["Roughness"].default_value = 0.45
orig = {o.name: [s.material for s in o.material_slots] for o in meshes}

def shoot(tag, direction, dist_scale=1.0, look=None):
    d = Vector(direction).normalized()
    target = look if look is not None else center
    cam.location = target + d * size * 1.05 * dist_scale
    cam.rotation_euler = (target - cam.location).to_track_quat("-Z", "Y").to_euler()
    for mode in ("texture", "clay"):
        for o in meshes:
            for i, s in enumerate(o.material_slots):
                s.material = clay if mode == "clay" else orig[o.name][i]
        scene.render.filepath = os.path.join(out, f"{name}_{tag}_{mode}.png")
        bpy.ops.render.render(write_still=True)

shoot("front34", (1.0, -1.2, 0.55))
shoot("side", (1.0, 0.0, 0.18))
shoot("rear34", (-1.0, 1.1, 0.5))
shoot("topclose", (0.4, -0.5, 1.0), 0.55, center + Vector((0, 0, (hi.z - lo.z) * 0.25)))
if "extra" in argv:
    shoot("front", (0.0, -1.0, 0.15))
    shoot("wheelclose", (1.0, -0.25, 0.05), 0.42, Vector((hi.x, center.y - (hi.y - lo.y) * 0.18, lo.z + (hi.z - lo.z) * 0.25)))
    shoot("frontlow", (0.35, -1.0, 0.0), 0.45, Vector((center.x, lo.y, lo.z + (hi.z - lo.z) * 0.3)))
    shoot("under", (0.6, -0.6, -0.35), 0.8)
print("DONE", name, json.dumps(stats, ensure_ascii=False)[:2000])
