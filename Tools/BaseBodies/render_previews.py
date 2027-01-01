"""Renders check sheets from the built .blend files. Usage: python render_previews.py M turn|faces|sliders|poses|builds|build|back|close|tones [out folder] [samples]"""
import json
import math
import os
import sys

import bpy
import numpy as np
from mathutils import Vector

HERE = os.path.dirname(os.path.abspath(__file__))
BASE = os.environ.get("BODIES") or os.path.abspath(os.path.join(HERE, "..", "..", "Assets", "Art", "Characters", "Base"))
TONES = "3B2219 4A2C20 5C3A28 6E4630 7F5539 8F6443 A0724D B07F57 BE8E66 C99C74 D4AA84 DDB794 E5C3A4 EDD0B6 F3DCC8".split()


def linear(h):
    return [((int(h[i:i + 2], 16) / 255 + 0.055) / 1.055) ** 2.4 for i in (0, 2, 4)] + [1]


def main():
    kind, sheet = sys.argv[1], sys.argv[2]
    out = sys.argv[3] if len(sys.argv) > 3 else "/tmp"
    samples = int(sys.argv[4]) if len(sys.argv) > 4 else 24
    bpy.ops.wm.open_mainfile(filepath=os.path.join(BASE, f"DH_Body_{kind}.blend"))
    sc = bpy.context.scene
    arm, body = bpy.data.objects["DH_Rig"], bpy.data.objects[f"DH_Body_{kind}_LOD0"]
    keys = body.data.shape_keys.key_blocks
    skin = bpy.data.materials["DH_Skin"].node_tree.nodes["Skin"].outputs[0]
    skin.default_value = linear(TONES[4] if kind == "M" else TONES[7])
    sc.render.engine = "CYCLES"
    sc.cycles.samples, sc.cycles.use_denoising = samples, True
    sc.render.threads_mode, sc.render.threads = "FIXED", int(os.environ.get("THREADS", "4"))
    sc.view_settings.view_transform = "Standard"
    world = bpy.data.worlds.new("w")
    sc.world = world
    world.use_nodes = True
    world.node_tree.nodes["Background"].inputs[0].default_value = (0.55, 0.58, 0.62, 1)
    world.node_tree.nodes["Background"].inputs[1].default_value = 0.75
    for rot, e, col in (((50, 0, -35), 2.6, (1, 0.95, 0.88)), ((60, 0, 150), 1.8, (0.85, 0.92, 1))):
        l = bpy.data.lights.new("l", "SUN")
        l.energy, l.angle, l.color = e, 0.3, col
        o = bpy.data.objects.new("l", l)
        o.rotation_euler = [math.radians(a) for a in rot]
        sc.collection.objects.link(o)
    cam = bpy.data.objects.new("c", bpy.data.cameras.new("c"))
    sc.collection.objects.link(cam)
    sc.camera = cam
    cam.data.type = "ORTHO"
    tiles = []

    def shot(angle, centre, size, w, h, height=0):
        a = math.radians(angle)
        cam.location = Vector(centre) + Vector((math.sin(a) * 5, -math.cos(a) * 5, height))
        cam.rotation_euler = (Vector(centre) - cam.location).to_track_quat("-Z", "Y").to_euler()
        cam.data.ortho_scale = size
        sc.render.resolution_x, sc.render.resolution_y = w, h
        sc.render.filepath = os.path.join(out, f"_{kind}_{sheet}.png")
        bpy.ops.render.render(write_still=True)
        im = bpy.data.images.load(sc.render.filepath)
        tiles.append(np.array(im.pixels[:], "f").reshape(h, w, 4))
        bpy.data.images.remove(im)
        os.remove(sc.render.filepath)

    H = 1.98 if kind == "M" else 1.85
    mid = (0, 0, H / 2)
    head = arm.data.bones["mixamorig:Head"].head_local
    face = (0, head.y, head.z + 0.045)
    cols = 5
    if sheet == "turn":
        for a in (0, 90, 180, 35):
            shot(a, mid, H * 1.06, 660, 900)
        cols = 4
    elif sheet == "faces":
        with open(os.path.join(BASE, "Resources", "DH_FacePresets.json")) as f:
            for p in json.load(f)["presets"]:
                if p["body"] != kind:
                    continue
                for k in keys:
                    k.value = 0
                for k in p["keys"]:
                    keys[k["key"]].value = k["weight"] / 100
                shot(28, face, 0.36, 360, 420)
    elif sheet == "sliders":
        for k in [k for k in keys if k.name.startswith("Body_")]:
            k.value = 1
            shot(35, mid, H * 1.06, 360, 620)
            k.value = 0
    elif sheet == "builds":  # the reference sheet's four builds in its five poses
        world.node_tree.nodes["Background"].inputs[0].default_value = (0.72, 0.76, 0.86, 1)
        skin.default_value = linear("C48B5F")
        cols = 5
        for b in ("", "Build_Slim", "Build_Buff", "Build_Stocky"):
            if b:
                keys[b].value = 1
            for n, a, up, wide in (("TPose", 0, 0.5, 400), ("Dribble", 35, 0.5, 440), ("JumpShot", 8, 0.78, 440), ("Layup", 22, 0.95, 440), ("DefensiveSlide", 8, 0.5, 440)):
                arm.animation_data.action = bpy.data.actions["DH_Test_" + n]
                sc.frame_set(1)
                shot(a, (0, -0.1, H * up), H * 1.36 * max(wide, 440) / 440, 440, 440)
            if b:
                keys[b].value = 0
    elif sheet == "poses":
        cols = 5
        for heavy in (0, 1):
            keys["Body_Weight_Up"].value, keys["Body_Weight_Down"].value = heavy, 1 - heavy
            for n in ("TPose", "Dribble", "JumpShot", "Layup", "DefensiveSlide"):
                arm.animation_data.action = bpy.data.actions["DH_Test_" + n]
                sc.frame_set(1)
                shot(35, (0, -0.1, {"JumpShot": 1.5, "Layup": 1.9}.get(n, 1.05)), 2.95, 480, 560)
    elif sheet == "build":  # proportions: front, back, T-pose front and back, jump shot
        shot(0, mid, 2.3, 700, 760)
        shot(180, mid, 2.3, 700, 760)
        for n, a in (("TPose", 0), ("TPose", 180), ("JumpShot", 20)):
            arm.animation_data.action = bpy.data.actions["DH_Test_" + n]
            sc.frame_set(1)
            jump = n == "JumpShot"
            shot(a, (0, -0.1, 1.5 if jump else mid[2]), 2.95 if jump else 2.3, 560 if jump else 760, 760)
    elif sheet == "back":  # upper body from behind: A-pose, T-pose, jump shot, defense
        chest = arm.data.bones["mixamorig:Spine2"].head_local.z
        shot(180, (0, 0, chest + 0.05), 1.0, 700, 700)
        for n, up in (("TPose", 0.05), ("JumpShot", 0.4), ("DefensiveSlide", -0.3)):
            arm.animation_data.action = bpy.data.actions["DH_Test_" + n]
            sc.frame_set(1)
            shot(180, (0, 0, chest + up), 1.0, 700, 700)
        cols = 4
    elif sheet == "close":  # eyes, mouth, ears, hands
        cols = 3
        hand = arm.data.bones["mixamorig:LeftHandMiddle1"].head_local
        shot(0, (0, head.y, head.z + 0.03), 0.16, 600, 600)
        shot(70, (0, head.y, head.z + 0.03), 0.26, 600, 600)
        shot(60, hand, 0.3, 600, 600)
    elif sheet == "tones":
        for t in TONES:
            skin.default_value = linear(t)
            shot(20, face, 0.36, 300, 340)
    while len(tiles) % cols:
        tiles.append(np.ones_like(tiles[0]))
    rows = [np.concatenate(tiles[i:i + cols], 1) for i in range(0, len(tiles), cols)]
    img = np.concatenate(rows[::-1], 0)
    im = bpy.data.images.new("sheet", img.shape[1], img.shape[0])
    im.pixels.foreach_set(img.ravel())
    im.filepath_raw, im.file_format = os.path.join(out, f"DH_Body_{kind}_{sheet}.png"), "PNG"
    im.save()


main()
