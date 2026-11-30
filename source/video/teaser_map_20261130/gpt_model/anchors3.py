import sys, bpy, bmesh, numpy as np
bpy.ops.wm.open_mainfile(filepath=sys.argv[sys.argv.index("--") + 1])
t = bpy.data.objects["Korea_Terrain_Carved"]; mw = t.matrix_world
bm = bmesh.new(); bm.from_mesh(t.data); bm.normal_update()
pts = np.array([tuple(mw @ f.calc_center_median()) for f in bm.faces if (mw.to_3x3() @ f.normal).normalized().z > 0.3])[:, :2]
def ext(mask, key):
    p = pts[mask]; return p[np.argmax(key(p))].round(3)
y = pts[:, 1]; x = pts[:, 0]
print("HOMIGOT max x for y in [-4.2,-2.2]:", ext((y > -4.2) & (y < -2.2) & (x < 3.5), lambda p: p[:, 0]))
print("EAST south of 38 line max x y[-2,1]:", ext((y > -2.0) & (y < 1.0) & (x < 3.5), lambda p: p[:, 0]))
print("SE corner max (x-y) y<-4:", ext((y < -4.0) & (x < 3.5), lambda p: p[:, 0] - p[:, 1]))
print("Taean west max -x y[-3,-1.5]:", ext((y > -3.0) & (y < -1.5), lambda p: -p[:, 0]))
