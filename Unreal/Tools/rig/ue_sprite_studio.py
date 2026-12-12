"""Builds the sprite studio level: the two rigged puppies, studio lights,
two flat backdrops (blue / black for the alpha matte) and the sequence that
plays all 13 states - the level the desktop-pet sprite sheets are rendered in.

    python ue_sprite_studio.py
"""
import json
import sys

sys.path.insert(0, r"D:\gem\LinePuppyDuo.Windows\Unreal\Tools\rig")
from ue_setup import ACT, AST, MAT, MI, OBJ, ROOT, SC, STATES, Ue, build_sequence

MAP = ROOT + "/Maps/L_SpriteStudio"
MATDIR = ROOT + "/Materials"


def vec(x, y, z):
    return {"x": x, "y": y, "z": z}


def unlit_backdrop_material(ue, name):
    path = MATDIR + "/" + name
    if ue.exists(path):
        ue.call(AST, "delete", {"path": path})
    mat = ue.call(MAT, "create_material", {"folder_path": MATDIR, "asset_name": name})
    expr = ue.call(MAT, "add_expression", {
        "material_or_function": mat,
        "expression_class": {"refPath": "/Script/Engine.MaterialExpressionVectorParameter"},
        "x": -420, "y": -120})
    ue.set_props(expr, {"ParameterName": "Color",
                        "defaultValue": {"r": 1.0, "g": 1.0, "b": 1.0, "a": 1.0}})
    ue.call(MAT, "connect_to_output", {"expression": expr, "output_name": "",
                                       "material_property": "MP_EmissiveColor"})
    ue.set_props(mat, {"shadingModel": "MSM_Unlit", "twoSided": True})
    ue.call(MAT, "recompile", {"material_or_function": mat})
    return path


def instance(ue, name, parent, rgb):
    path = MATDIR + "/" + name
    if ue.exists(path):
        ue.call(AST, "delete", {"path": path})
    ue.call(MI, "create", {"folder_path": MATDIR, "asset_name": name, "parent": ue.ref(parent)})
    ue.call(MI, "set_vector_parameter", {"instance": ue.ref(path), "name": "Color",
                                          "value": {"r": rgb[0], "g": rgb[1], "b": rgb[2], "a": 1.0}})
    return path


def place(ue, name, cls, loc, rot=None, scale=None):
    found = ue.find(name)
    if found:
        return found[0]
    xf = {"location": loc}
    if rot:
        xf["rotation"] = rot
    if scale:
        xf["scale"] = scale
    if cls.startswith("/Game/"):
        return ue.call(SC, "add_to_scene_from_asset",
                       {"asset_path": cls, "name": name, "xform": xf})
    return ue.call(SC, "add_to_scene_from_class",
                   {"actor_type": {"refPath": cls}, "name": name, "xform": xf})


def studio_post_process(ue):
    """Turns bloom and vignette off.

    The volume stays unbound (it has to affect the whole scene) but it is
    parked far outside the view, because the editor draws the volume's wire
    frame into the viewport and that would end up in the sprite sheets.
    """
    actor = place(ue, "StudioPostProcess", "/Script/Engine.PostProcessVolume", vec(-2400, 0, -2400))
    if not actor:
        return
    ue.set_props(actor, {"bUnbound": True})
    try:
        ue.call(OBJ, "set_properties", {"instance": actor, "values": json.dumps({"settings": {
            "bOverride_BloomIntensity": True, "BloomIntensity": 0.0,
            "bOverride_VignetteIntensity": True, "VignetteIntensity": 0.0,
        }})})
        print("post process: bloom and vignette off")
    except Exception as exc:
        print("post process settings:", exc)


def main():
    ue = Ue()
    ue.call(AST, "create_folder", {"path": ROOT + "/Maps"})
    if not ue.exists(MAP):
        print("duplicate level:", ue.call(AST, "duplicate",
                                          {"path": "/Engine/Maps/Templates/Template_Default", "new_path": MAP}))
    ue.call(AST, "save_assets", {"asset_paths": []})
    ue.call(SC, "load_level", {"level_path": MAP})

    for actor in ue.find(""):
        try:
            ue.call(SC, "remove_from_scene", {"actor": actor})
        except Exception as exc:
            print("could not remove", actor, exc)

    base = unlit_backdrop_material(ue, "M_SpriteBackdrop")
    blue = instance(ue, "MI_SpriteBackdrop_Blue", base, (0.0, 0.0, 1.0))
    black = instance(ue, "MI_SpriteBackdrop_Black", base, (0.0, 0.0, 0.0))

    actors = {}
    anims = {}
    for c, label in (("WhitePuppy", "SpriteWhite"), ("TanPuppy", "SpriteTan")):
        asset = "%s/%s/SK_%s" % (ROOT, c, c)
        place(ue, label, asset, vec(0, 0, 0))
        found = ue.find(label)
        if found:
            # the mesh was re-imported: point the actor at it again
            for comp in ue.call(ACT, "get_components", {"actor": found[0]}):
                try:
                    ue.set_props(comp, {"skeletalMesh": ue.ref(asset)})
                except Exception as exc:
                    print("mesh", label, exc)
        actors[label] = c
        anims[c] = {s: "%s/%s/Animations/AS_%s_%s" % (ROOT, c, c, s) for s in STATES}

    # One directional key light only: several directional lights make the
    # editor draw a warning text into the viewport, which would end up in the
    # sprite sheets. The fill and the rim are point lights.
    # The lights are deliberately weak: the models already have bright
    # PBR textures, and a stronger key washes the colours out.
    lights = (("KeyLight", "/Script/Engine.DirectionalLight", vec(0, 600, 400),
               {"pitch": -38, "yaw": -58, "roll": 0}, 0.45),
              ("FillLight", "/Script/Engine.PointLight", vec(-360, 240, 170), None, 28.0),
              ("RimLight", "/Script/Engine.PointLight", vec(360, 180, 300), None, 22.0))
    for name, cls, loc, rot, intensity in lights:
        actor = place(ue, name, cls, loc, rot=rot)
        if actor:
            try:
                comps = ue.call(ACT, "get_components", {"actor": actor})
                for comp in comps:
                    try:
                        ue.set_props(comp, {"intensity": intensity})
                    except Exception:
                        pass
            except Exception as exc:
                print("light %s intensity:" % name, exc)

    # A sphere around the character is the backdrop: it needs no rotation
    # and it is visible from every camera angle.  It must not cast a shadow -
    # the key light comes from the outside.
    for name, material in (("BackdropBlue", blue), ("BackdropBlack", black)):
        actor = place(ue, name, "/Script/Engine.StaticMeshActor", vec(0, 0, 60))
        if actor:
            comp = ue.call(ACT, "add_component", {
                "owner": actor, "component_type": {"refPath": "/Script/Engine.StaticMeshComponent"},
                "name": "BackdropMesh"})
            ue.set_props(comp, {"staticMesh": {"refPath": "/Engine/BasicShapes/Sphere.Sphere"}})
            ue.set_props(comp, {"overrideMaterials": [ue.ref(material)]})
            ue.set_props(comp, {"castShadow": False})

            # the spawn ignores the scale, so the sphere is sized here:
            # 50 cm radius * 60 = 3 m, the camera sits inside it
            ue.call(ACT, "set_actor_transform", {
                "actor": actor, "worldspace": True,
                "xform": {"location": vec(0, 0, 60),
                          "rotation": {"pitch": 0, "yaw": 0, "roll": 0},
                          "scale": {"x": 60, "y": 60, "z": 60}}})

    studio_post_process(ue)

    # the post process volume would draw its (unbound) wire frame into the
    # viewport - move the selection onto the puppy instead
    puppy = ue.find("SpriteTan")
    if puppy:
        ue.call("EditorToolset.EditorAppToolset", "SelectActors", {"actors": [puppy[0]]})

    seq, layout = build_sequence(ue, ROOT + "/Sequences/LS_SpriteStudio", actors, anims)
    print("layout:", json.dumps(layout))
    print("save:", ue.call(AST, "save_assets", {"asset_paths": []}))
    print("actors:", json.dumps([a.get("refPath", "") for a in ue.find("")])[:700])


if __name__ == "__main__":
    main()
