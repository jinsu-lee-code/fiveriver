# 2026-12-01 GPT(Codex)가 Blender 에서 고친 M1 장전 손(클립을 감싸는 손가락 IK · 엄지로 맨 위 탄 누름 · 손목 30° 돌림, 18~76%)을
# Unity 장전 데이터 축으로 되돌려 JSON 으로 내보낸다. GPT 는 Unity 데이터를 P=(x,z,y) 축 바꿈으로 읽어 장면을 만들었다
# (Codex/2026-11-30/gks/work/m1_reload_fix/rebuild_current.py) — 그 반대로 바꾼다.
# 사용: blender -b --factory-startup --python export_gpt_grip.py -- <after_review.blend> <출력 json>
import bpy, json, sys, re
from mathutils import Matrix, Vector
src, out = sys.argv[sys.argv.index('--') + 1:][:2]
bpy.ops.wm.open_mainfile(filepath=src)
s = bpy.context.scene; a = bpy.data.objects['HandRig']; pb = a.pose.bones
P = Matrix(((1, 0, 0), (0, 0, 1), (0, 1, 0)))
def uq(m3):  # Blender 3x3 → Unity 쿼터니언 (x, y, z, w)
    q = (P @ m3 @ P).to_quaternion(); return [q.x, q.y, q.z, q.w]
asset = sys.argv[sys.argv.index('--') + 3] if len(sys.argv) > sys.argv.index('--') + 3 else None
names = [b.name for b in pb if (b.name.startswith('finger') or b.name.startswith('metacarpal')) and b.name.endswith('.R')]
P0, P1 = .18, .76
frames = [f for f in range(97) if P0 <= f / 96 <= P1]
res = {'frames': frames, 'bones': {n: [] for n in names}, 'wristPos': [], 'wristRot': []}
for f in frames:
    s.frame_set(f)
    for n in names:
        b = pb[n]; local = b.parent.matrix.inverted() @ b.matrix if b.parent else b.matrix
        res['bones'][n].append(uq(local.to_3x3().normalized()))
    w = pb['wrist.R'].matrix; t = w.translation
    res['wristPos'].append([t.x, t.z, t.y]); res['wristRot'].append(uq(w.to_3x3().normalized()))
json.dump(res, open(out, 'w'), indent=0)
print('EXPORTED', len(frames), 'frames', len(names), 'bones ->', out)
