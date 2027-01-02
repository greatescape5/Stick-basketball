"""Checks the exported FBX files against Art Pipeline.md section 2. Exits with an error if anything is off."""
import json
import os
import sys

import bpy
import numpy as np
from io_scene_fbx import parse_fbx

HERE = os.path.dirname(os.path.abspath(__file__))
BASE = os.path.abspath(os.path.join(HERE, "..", "..", "Assets", "Art", "Characters", "Base", "Resources"))
HEIGHT = {"M": 1.98, "F": 1.85}
SOCKETS = "Head Eyes Nose Neck Ear_L Ear_R Brow_L Brow_R Wrist_L Wrist_R Ankle_L Ankle_R Shoulder_L Shoulder_R".split()
bad = []


def ok(what, good, detail=""):
    print("ok  " if good else "FAIL", what, detail)
    if not good:
        bad.append(what)


def co(mesh, key=None):
    a = np.zeros(len(mesh.vertices) * 3)
    (key.data if key else mesh.vertices).foreach_get("co", a)
    return a.reshape(-1, 3)


faces, trees = {}, {}
with open(os.path.join(BASE, "DH_FacePresets.json")) as f:
    presets = json.load(f)["presets"]
for kind in HEIGHT:
    path = os.path.join(BASE, f"DH_Body_{kind}.fbx")
    root, _ = parse_fbx.parse(path)
    top = {e.id: e for e in root.elems}
    unit = next(p.props[4] for p in top[b"GlobalSettings"].elems[1].elems if p.props[0] == b"UnitScaleFactor")
    turned = []
    for m in top[b"Objects"].elems:
        if m.id == b"Model" and m.props[2] != b"LimbNode":
            for p in next(e for e in m.elems if e.id == b"Properties70").elems:
                if p.props[0] in (b"Lcl Rotation", b"Lcl Scaling"):
                    want = 0 if b"Rot" in p.props[0] else 1
                    if any(abs(v - want) > 1e-3 for v in p.props[4:7]):
                        turned.append((m.props[1], p.props[0], p.props[4:7]))
    ok(f"{kind} objects at rotation 0, scale 1", not turned, str(turned))
    ok(f"{kind} file unit is 1 m", abs(unit - 100) < 1e-6, str(unit))

    bpy.ops.wm.read_factory_settings(use_empty=True)
    bpy.ops.import_scene.fbx(filepath=path)
    arm = next(o for o in bpy.data.objects if o.type == "ARMATURE")
    lods = [bpy.data.objects[f"DH_Body_{kind}_LOD{i}"] for i in range(3)]
    p = co(lods[0].data) @ np.array(lods[0].matrix_world.to_3x3()).T
    ok(f"{kind} height", abs(np.ptp(p[:, 2]) - HEIGHT[kind]) < 0.002, f"{np.ptp(p[:, 2]):.3f} m")
    ok(f"{kind} feet on the ground", abs(p[:, 2].min()) < 0.002)
    ok(f"{kind} faces forward", p[p[:, 2] < 0.08][:, 1].min() < -0.1)
    counts = [sum(len(f.vertices) - 2 for f in o.data.polygons) for o in lods]
    ok(f"{kind} LOD sizes", abs(counts[1] / counts[0] - 0.5) < 0.01 and abs(counts[2] / counts[0] - 0.25) < 0.01, str(counts))
    names = [k.name for k in lods[0].data.shape_keys.key_blocks]
    ok(f"{kind} 33 shape keys on every LOD", len(names) == 34 and all([k.name for k in o.data.shape_keys.key_blocks] == names for o in lods))
    base = co(lods[0].data)
    move = {k.name: np.linalg.norm(co(lods[0].data, k) - base, axis=1) for k in lods[0].data.shape_keys.key_blocks[1:]}
    ok(f"{kind} every shape key moves something", all(m.max() > 0.0015 for m in move.values()), "smallest %.1f mm" % (min(m.max() for m in move.values()) * 1000))
    feet = p[:, 2] < 0.03
    ok(f"{kind} sliders leave the feet planted", max(m[feet].max() for n, m in move.items() if n.startswith(("Body_", "Build_"))) < 0.02,
       "%.1f mm" % (max(m[feet].max() for n, m in move.items() if n.startswith(("Body_", "Build_"))) * 1000))
    most, off = 0, 0
    for o in lods:
        for v in o.data.vertices:
            w = [g.weight for g in v.groups if g.weight > 0]
            most, off = max(most, len(w)), max(off, abs(sum(w) - 1))
    ok(f"{kind} at most 4 bones per vertex, adding to 1", most <= 4 and off < 0.01, f"{most}, {off:.4f}")
    bones = {b.name: b for b in arm.data.bones}
    ok(f"{kind} sockets and jaw", all("Socket_" + s in bones for s in SOCKETS) and "mixamorig:Jaw" in bones)
    ok(f"{kind} left and right match", all(
        (bones[n].head_local - bones[n.replace("Left", "Right")].head_local * 1).yz.length < 0.004 for n in bones if "Left" in n))
    ok(f"{kind} preset keys exist", all(k["key"] in names for q in presets if q["body"] == kind for k in q["keys"]))
    ok(f"{kind} 10 face presets", sum(q["body"] == kind for q in presets) == 10)
    faces[kind] = [tuple(f.vertices) for f in lods[0].data.polygons]
    trees[kind] = {n: b.parent.name if b.parent else None for n, b in bones.items()}
ok("same topology on both bodies", faces["M"] == faces["F"])
ok("same skeleton on both bodies", trees["M"] == trees["F"], f"{len(trees['M'])} bones")
sys.exit(1 if bad else 0)
