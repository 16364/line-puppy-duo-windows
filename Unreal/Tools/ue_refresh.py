"""Full rebuild pipeline: meshes -> UE assets -> blueprints -> scene -> render."""
import json
import os
import sys

sys.path.insert(0, r"D:\gem\LinePuppyDuo.Windows\Unreal\Tools")
import ue_capture

c = ue_capture.client()


def call(ts, tool, args):
    r = c.call("call_tool", {"toolset_name": ts, "tool_name": tool, "arguments": args})
    txt = r["result"]["content"][0]["text"]
    try:
        v = json.loads(txt)
        return v.get("returnValue", v) if isinstance(v, dict) else v
    except Exception:
        return txt


def j(x):
    return json.dumps(x, ensure_ascii=False)[:220]


AST = "editor_toolset.toolsets.asset.AssetTools"
SC = "editor_toolset.toolsets.scene.SceneTools"
ACT = "editor_toolset.toolsets.actor.ActorTools"
OBJ = "editor_toolset.toolsets.object.ObjectTools"
BP = "editor_toolset.toolsets.blueprint.BlueprintTools"
MAT = "editor_toolset.toolsets.material.MaterialTools"
SM = "editor_toolset.toolsets.static_mesh.StaticMeshTools"
APP = "EditorToolset.EditorAppToolset"

SRC = r"D:\gem\LinePuppyDuo.Windows\Unreal\Tools\_out"
MESH_DIR = "/Game/Characters/Meshes"
MAT_DIR = "/Game/Characters/Materials"
BP_DIR = "/Game/Characters/Blueprints"
MAP = "/Game/Characters/Maps/L_Showcase"

MESHES = [
    ("SM_WhitePuppy", "SM_WhitePuppy.obj", {"White": "M_ClayWhite", "Black": "M_ClayBlack", "Pink": "M_ClayPink"}),
    ("SM_WhitePuppy_Flower", "SM_WhitePuppy_Flower.obj", {"Yellow": "M_ClayYellow", "Green": "M_ClayGreen"}),
    ("SM_TanPuppy", "SM_TanPuppy.obj", {"Tan": "M_ClayTan", "Black": "M_ClayBlack", "Pink": "M_ClayPink"}),
]

BPS = [
    ("BP_WhitePuppy", [("Body", "SM_WhitePuppy"), ("Flower", "SM_WhitePuppy_Flower")]),
    ("BP_TanPuppy", [("Body", "SM_TanPuppy")]),
]


def reimport_meshes():
    for name, filename, slots in MESHES:
        path = MESH_DIR + "/" + name
        if call(AST, "exists", {"asset_path": path}):
            call(AST, "delete", {"path": path})
        r = call(SM, "import_file", {
            "folder_path": MESH_DIR, "asset_name": name,
            "source_file": os.path.join(SRC, filename),
            "import_materials": False, "import_textures": False, "combine_meshes": True})
        print("import", name, j(r))
        for slot, mat in slots.items():
            ok = call(SM, "set_material", {
                "mesh": {"refPath": path + "." + name}, "slot_name": slot,
                "material": {"refPath": MAT_DIR + "/" + mat + "." + mat}})
            if ok is not True:
                print("   !! slot", slot, j(ok))


def refresh_blueprints():
    for name, comps in BPS:
        bpref = {"refPath": BP_DIR + "/" + name + "." + name}
        call(BP, "compile_blueprint", {"blueprint": bpref})
        for extra in ("BillboardComponent_1_GEN_VARIABLE", "BillboardComponent0_GEN_VARIABLE"):
            try:
                comp = {"refPath": BP_DIR + "/" + name + "." + name + "_C:" + extra}
                res = call(ACT, "remove_component", {"component": comp})
                if res is True:
                    print("  bp removed", extra)
            except Exception:
                pass
        for cname, mesh in comps:
            comp = {"refPath": BP_DIR + "/" + name + "." + name + "_C:" + cname + "_GEN_VARIABLE"}
            call(OBJ, "set_properties", {"instance": comp,
                "values": json.dumps({"staticMesh": {"refPath": MESH_DIR + "/" + mesh + "." + mesh}})})
        call(BP, "compile_blueprint", {"blueprint": bpref})
        print("bp", name, "components:", j(call(ACT, "get_components", {"actor": bpref})))


def remove_actor(ref):
    return call(SC, "remove_from_scene", {"actor": {"refPath": ref}})


def clean_level():
    data = call(SC, "find_actors", {"root": None, "name": "", "actor_type": None, "tag": "",
                                    "bounds": None, "collision_channels": []})
    keep = ("WorldSettings", "DefaultPhysicsVolume", "AbstractNavData")
    drop = ("Brush", "ChaosDebugDrawActor", "BuoyancyManager", "GameplayDebuggerPlayerManager")
    for a in data:
        ref = a.get("refPath", "")
        name = ref.split(".")[-1]
        if any(name.startswith(k) for k in keep):
            continue
        if any(name.startswith(k) for k in drop):
            print("remove", name, j(remove_actor(ref)))
            continue
        print("remove", name, j(remove_actor(ref)))


def place(name, cls, loc, rot=None, scale=None):
    xf = {"location": loc}
    if rot:
        xf["rotation"] = rot
    if scale:
        xf["scale"] = scale
    a = call(SC, "add_to_scene_from_class", {"actor_type": {"refPath": cls}, "name": name, "xform": xf})
    print("place", name, j(a))
    return a




def configure_light(actor, intensity, prio):
    """Directional light intensity / priority live on the light component."""
    comps = call(ACT, "get_components", {"actor": actor})
    if isinstance(comps, str):
        print("  comps error:", comps[:200])
        return
    for comp in comps:
        name = comp["refPath"].split(":")[-1].split(".")[-1]
        if name in ("DefaultSceneRoot", "ArrowComponent"):
            continue
        props = call(OBJ, "list_properties", {"instance": comp})
        try:
            keys = list(json.loads(props).keys()) if isinstance(props, str) else list(props.keys())
        except Exception:
            keys = []
        hits = [k for k in keys if "intens" in k.lower() or "priorit" in k.lower() or "shadow" in k.lower()]
        print("  comp", name, "candidates:", hits[:12])
        if any(k.lower() == "intensity" for k in keys):
            call(OBJ, "set_properties", {"instance": comp, "values": json.dumps({"intensity": intensity})})
            vals = {k: v for k, v in json.loads(call(OBJ, "get_properties", {"instance": comp, "properties": ["intensity"]})).items()} if isinstance(call(OBJ, "get_properties", {"instance": comp, "properties": ["intensity"]}), str) else {}
            print("    set intensity ->", j(vals))
        for k in keys:
            if k.lower() == "forwardshadingpriority":
                call(OBJ, "set_properties", {"instance": comp, "values": json.dumps({k: prio})})
                print("    set", k, "->", prio)
            if k.lower() == "shadowsourceanglefactor":
                call(OBJ, "set_properties", {"instance": comp, "values": json.dumps({k: 8.0})})
                print("    soft shadow factor set")
            if k.lower() == "dynamicshadowdistancemovablelight":
                call(OBJ, "set_properties", {"instance": comp, "values": json.dumps({k: 1500.0})})
                print("    shadow distance set")
            if k.lower() == "shadowcascadebiasdistribution":
                call(OBJ, "set_properties", {"instance": comp, "values": json.dumps({k: 0})})
                print("    cascade bias set")




def make_mesh_actor(name, mesh_path, loc, scale, material, rot=None):
    """StaticMeshActor whose own mesh component gets the mesh, scale and material."""
    a = place(name, "/Script/Engine.StaticMeshActor", loc, rot)
    if not (isinstance(a, dict) and "refPath" in a):
        return None
    comps = call(ACT, "get_components", {"actor": a})
    for comp in comps:
        cname = comp["refPath"].split(":")[-1].split(".")[-1]
        if cname in ("DefaultSceneRoot", "ArrowComponent", "BillboardComponent"):
            continue
        res = call(OBJ, "set_properties", {"instance": comp, "values": json.dumps({
            "staticMesh": {"refPath": mesh_path},
            "relativeScale3D": scale,
            "castShadow": False,
            "bAffectDynamicIndirectLighting": False,
            "overrideMaterials": [{"refPath": material}]})})
        print("  ", name, cname, j(res))
        break
    return a


def strip_gizmos(actor):
    """Remove editor-only billboard/arrow sprites so viewport captures are clean."""
    if not (isinstance(actor, dict) and "refPath" in actor):
        return
    comps = call(ACT, "get_components", {"actor": actor})
    if isinstance(comps, str):
        return
    changed = False
    for comp in comps:
        cname = comp["refPath"].split(":")[-1].split(".")[-1]
        if cname.startswith("BillboardComponent") or cname.startswith("ArrowComponent"):
            res = call(ACT, "remove_component", {"component": comp})
            if res is not True:
                # inherited native components cannot be removed - hide them instead
                res = call(OBJ, "set_properties", {"instance": comp, "values": json.dumps({
                    "bVisible": False, "bHiddenInGame": True, "bCastShadow": False})})
            print("    stripped", cname, j(res))
            changed = True
    if changed:
        call(SC, "save_actor", {"actor": actor})


def build_scene():
    white = place("BP_WhitePuppy_Inst", BP_DIR + "/BP_WhitePuppy.BP_WhitePuppy_C", {"x": -88, "y": 0, "z": 1.6})
    tan = place("BP_TanPuppy_Inst", BP_DIR + "/BP_TanPuppy.BP_TanPuppy_C", {"x": 88, "y": 0, "z": 1.6})

    key = place("KeyLight", "/Script/Engine.DirectionalLight", {"x": -620, "y": 620, "z": 520},
                rot={"pitch": -52, "yaw": -26, "roll": 0})
    fill = place("FillLight", "/Script/Engine.DirectionalLight", {"x": 620, "y": -620, "z": 320},
                 rot={"pitch": -20, "yaw": 150, "roll": 0})
    rim = place("RimLight", "/Script/Engine.DirectionalLight", {"x": 0, "y": -620, "z": 420},
                rot={"pitch": -12, "yaw": 180, "roll": 0})
    bounce = place("BounceLight", "/Script/Engine.DirectionalLight", {"x": 0, "y": 620, "z": -180},
                   rot={"pitch": 22, "yaw": 0, "roll": 0})

    for nm, loc, sc in (("StudioFloor", {"x": 0, "y": 0, "z": -6}, {"x": 22, "y": 22, "z": 0.12}),
                          ("StudioBackdrop", {"x": 0, "y": -700, "z": 240}, {"x": 24, "y": 0.08, "z": 9.0}),
                          ("StudioBackdropBack", {"x": 0, "y": 700, "z": 240}, {"x": 24, "y": 0.08, "z": 9.0})):
        a = make_mesh_actor(nm, "/Engine/BasicShapes/Cube.Cube", loc, sc, MAT_DIR + "/M_StudioFloor.M_StudioFloor")
        strip_gizmos(a)

    for a, intensity, prio in ((key, 1.05, 0), (fill, 0.3, 1), (rim, 0.18, 2), (bounce, 0.22, 3)):
        print("light", prio)
        configure_light(a, intensity, prio)
        strip_gizmos(a)
    strip_gizmos(white)
    strip_gizmos(tan)
    return white, tan





def make_material(name, rgb, rough, emissive=False):
    path = MAT_DIR + "/" + name
    if call(AST, "exists", {"asset_path": path}):
        call(AST, "delete", {"path": path})
    m = call(MAT, "create_material", {"folder_path": MAT_DIR, "asset_name": name})
    if isinstance(m, str):
        print("!! material", name, m)
        return None
    col = call(MAT, "add_expression", {"material_or_function": m,
        "expression_class": {"refPath": "/Script/Engine.MaterialExpressionConstant3Vector"}, "x": -460, "y": -140})
    call(OBJ, "set_properties", {"instance": col, "values": json.dumps({
        "constant": {"r": rgb[0], "g": rgb[1], "b": rgb[2], "a": 1.0}})})
    if emissive:
        call(MAT, "connect_to_output", {"expression": col, "output_name": "", "material_property": "MP_EmissiveColor"})
        base = call(MAT, "add_expression", {"material_or_function": m,
            "expression_class": {"refPath": "/Script/Engine.MaterialExpressionConstant3Vector"}, "x": -460, "y": 20})
        call(OBJ, "set_properties", {"instance": base, "values": json.dumps({
            "constant": {"r": 0.0, "g": 0.0, "b": 0.0, "a": 1.0}})})
        call(MAT, "connect_to_output", {"expression": base, "output_name": "", "material_property": "MP_BaseColor"})
    else:
        call(MAT, "connect_to_output", {"expression": col, "output_name": "", "material_property": "MP_BaseColor"})
        rgh = call(MAT, "add_expression", {"material_or_function": m,
            "expression_class": {"refPath": "/Script/Engine.MaterialExpressionConstant"}, "x": -460, "y": 160})
        call(OBJ, "set_properties", {"instance": rgh, "values": json.dumps({"r": rough})})
        call(MAT, "connect_to_output", {"expression": rgh, "output_name": "", "material_property": "MP_Roughness"})
    call(MAT, "recompile", {"material_or_function": m})
    print("material", name, "ok")
    return m


def make_materials():
    make_material("M_ClayWhite", (0.965, 0.955, 0.935), 0.62)
    make_material("M_ClayTan", (0.760, 0.545, 0.335), 0.60)
    make_material("M_ClayBlack", (0.040, 0.040, 0.043), 0.30)
    make_material("M_ClayPink", (0.950, 0.520, 0.600), 0.42)
    make_material("M_ClayYellow", (0.985, 0.790, 0.220), 0.48)
    make_material("M_ClayGreen", (0.300, 0.590, 0.250), 0.52)
    make_material("M_StudioFloor", (0.560, 0.560, 0.575), 0.90)
    make_material("M_Backdrop", (0.560, 0.560, 0.575), 1.0, emissive=True)



def generate_lods():
    for entry in MESHES:
        name = entry[0]
        p = MESH_DIR + "/" + name
        res = call(SM, "generate_lods", {"mesh": {"refPath": p + "." + name},
                                         "triangle_percents": [1.0, 0.5, 0.25, 0.12]})
        print("lods", name, j(res), call(SM, "get_lod_count", {"mesh": {"refPath": p + "." + name}}))
        call(SM, "generate_convex_collisions", {"mesh": {"refPath": p + "." + name}})


def main():
    make_materials()
    reimport_meshes()
    refresh_blueprints()
    clean_level()
    build_scene()
    generate_lods()
    print("save:", j(call(AST, "save_assets", {"asset_paths": []})))
    call(SC, "load_level", {"level_path": MAP})
    print("level reloaded:", j(call(SC, "get_current_level", {})))
    shots = [
        ("showcase_both", {"x": 0, "y": 235, "z": 33}, {"pitch": -4, "yaw": -90, "roll": 0}),
        ("portrait_white", {"x": -86, "y": 86, "z": 30}, {"pitch": -5, "yaw": -90, "roll": 0}),
        ("portrait_tan", {"x": 86, "y": 86, "z": 30}, {"pitch": -5, "yaw": -90, "roll": 0}),
        ("three_quarter_white", {"x": -150, "y": 78, "z": 34}, {"pitch": -10, "yaw": -55, "roll": 0}),
        ("three_quarter_tan", {"x": 150, "y": 78, "z": 34}, {"pitch": -10, "yaw": -125, "roll": 0}),
        ("back_white", {"x": -150, "y": -78, "z": 34}, {"pitch": -10, "yaw": -125, "roll": 0}),
    ]
    try:
        call(APP, "SelectActors", {"actors": []})
        print("deselected")
    except Exception as exc:
        print("deselect skipped:", exc)
    for name, loc, rot in shots:
        call(APP, "SetCameraTransform", {"transform": {"location": loc, "rotation": rot}})
        ue_capture.capture(name + "_warm", loc, rot)
        ue_capture.capture(name, loc, rot)


if __name__ == "__main__":
    main()
