# Base bodies

Builds `DH_Body_M` (1.98 m) and `DH_Body_F` (1.85 m) into `Assets/Art/Characters/Base`, with the files the game loads in its `Resources` folder, following section 3 of the art pipeline. Nothing is sculpted by hand, so every change goes in `body_config.py` or `body_fit.json` and is rebuilt.

| File | What it does |
| --- | --- |
| `body_fit.json` | Proportions of the four builds, fitted to the outlines in Streetball-Movement.pdf |
| `body_config.py` | Heights, slider strengths and face presets |
| `build_bodies.py` | Makes the `.blend`, `.fbx`, textures and `DH_FacePresets.json` |
| `build_extras.py` | Makes the stand-in sneakers and headband, and the `_Looks` mask (R is shorts, G is a buzz cut, B is how open the surface is, so nostrils and eye corners stay dark). Run it after `build_bodies.py` |
| `check_bodies.py` | Checks the FBX files against the pipeline's technical rules |
| `render_previews.py` | Turnaround, build, slider, face, pose and skin tone sheets |

## Rebuild

Needs Python 3.13 (made with `bpy` 5.3.1 and MPFB 2.0.18).

```
pip install bpy numpy
git clone --depth 1 --branch v2.0.18 https://github.com/makehumancommunity/mpfb2
```

Copy `mpfb2/src/mpfb` to `extensions/user_default/mpfb` in Blender's user folder, which `python -c "import bpy; print(bpy.utils.user_resource('EXTENSIONS'))"` prints. Then:

```
python Tools/BaseBodies/build_bodies.py
python Tools/BaseBodies/check_bodies.py
```

## What clothing and accessory work can rely on

**Do not change `body_fit.json` or `BODIES` in `body_config.py` once clothes are being fitted.** Slider strengths and face presets can still change.

- **Mesh:** both bodies have the same vertices in the same order and the same UVs. LOD0 is 27,676 triangles, LOD1 half, LOD2 a quarter.
- **Rest pose:** A-pose, the same as the reference sheet and clothing prompts.
- **Skeleton:** Mixamo names (`mixamorig:Hips` and so on), plus `mixamorig:Jaw`, two eye bones and 14 `Socket_` bones. The armature is `DH_Rig` in both files.
- **Sockets:** at rest, Y is up and Z is forward in Unity. Wrist sockets run Y toward the hand.
- **Sliders:** Unity stops blend shapes at 100, so each slider is an `_Up` and a `_Down` shape, such as `Body_Weight_Up` and `Body_Weight_Down`. Body: Weight, Muscle, Chest, Hips, Belly. Face: JawWidth, Chin, Cheekbones, NoseWidth, NoseLength, EyeSize, EyeSpacing, BrowHeight, LipFullness, EarSize.
- **Builds:** the mesh itself is Regular. `Build_Slim`, `Build_Buff` and `Build_Stocky` are shapes on the same mesh, so use one at a time, at 100. Bone lengths never change, so animations work on all four. Clothes are made once per body and need the same three shapes transferred to them.
- **Face presets:** `DH_FacePresets.json` lists shape names and weights from 0 to 100.
- **Test poses:** each `.blend` has five actions for the clothing pose test, matching the PDF: `DH_Test_TPose`, `Dribble`, `JumpShot`, `Layup` and `DefensiveSlide`.

## Textures

- `_BaseColor`: near-white skin, for the skin shader to multiply by a tone.
- `_TintMask`: R is the training kit, G is the eyebrows (hair colour), B is skin.
- The training kit (tank top and mid-thigh shorts) is painted on, so the base is never undressed.
- `DH_Body_EyesMouth_BaseColor` is shared by both bodies.

## Licence

MakeHuman's mesh, targets, rig and weights are CC0, and its makers claim nothing over exported characters. No AI tool was used to generate the meshes or textures. The reference pictures in Streetball-Movement.pdf were made with ChatGPT; only proportions were measured from them, and no image from it is in the game files. An AI assistant wrote the build scripts.
