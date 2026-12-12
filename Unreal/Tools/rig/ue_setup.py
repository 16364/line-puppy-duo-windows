"""UE-side setup for the rigged puppies (host side; talks to the UE MCP server).

    python ue_setup.py [restructure] [materials] [showcase]

  restructure  rename / move the Interchange import into a tidy layout
  materials   project-owned material with "used with skeletal mesh" + instances
  showcase    put both rigged puppies into L_Showcase and build the sequence

Every step is idempotent, so the script can be re-run after a failed call.
"""
import json
import sys

sys.path.insert(0, r"D:\gem\LinePuppyDuo.Windows\Unreal\Tools")
from ue_mcp import UnrealMcp

AST = "editor_toolset.toolsets.asset.AssetTools"
OBJ = "editor_toolset.toolsets.object.ObjectTools"
MI = "editor_toolset.toolsets.material_instance.MaterialInstanceTools"
MAT = "editor_toolset.toolsets.material.MaterialTools"
SK = "editor_toolset.toolsets.skeletal_mesh.SkeletalMeshTools"
SC = "editor_toolset.toolsets.scene.SceneTools"
ACT = "editor_toolset.toolsets.actor.ActorTools"
SEQ = "animation_toolset.toolsets.sequencer.SequencerTools"

ROOT = "/Game/Characters/Puppies3D"
STATES = ["Idle", "Walk", "Happy", "Eat", "Sleep", "Dragged", "Talking", "Dizzy",
          "Signature", "Jump", "Spin", "Wave", "Laugh"]
CHARS = {
    "TanPuppy": "/Game/Imported/11-22-40-854-asset_20261212-112240-854_68c0b42ed30f_d03f131f-bear_hearts_model_98094336",
    "WhitePuppy": "/Game/Imported/20-42-34-094-asset_20261207-204234-094_594479fcee17_36b567ec-generated_model_01994240",
}


class Ue:
    def __init__(self):
        self.c = UnrealMcp()
        self.c.initialize()

    def call(self, ts, tool, args):
        raw = self.c.call("call_tool", {"toolset_name": ts, "tool_name": tool, "arguments": args})
        if "error" in raw:
            raise RuntimeError("%s.%s: %s" % (ts.split(".")[-1], tool, raw["error"]))
        content = raw.get("result", {}).get("content", [])
        text = "".join(i.get("text", "") for i in content if i.get("type") == "text")
        if raw.get("result", {}).get("isError"):
            raise RuntimeError("%s.%s: %s" % (ts.split(".")[-1], tool, text[:400]))
        try:
            value = json.loads(text)
        except ValueError:
            return text
        if isinstance(value, dict) and "returnValue" in value:
            return value["returnValue"]
        return value

    def exists(self, path):
        return bool(self.call(AST, "exists", {"path": path}))

    def props(self, instance, names):
        v = self.call(OBJ, "get_properties", {"instance": instance, "properties": names})
        return json.loads(v) if isinstance(v, str) else v

    def ref(self, path):
        return {"refPath": path + "." + path.split("/")[-1]}

    def find(self, name):
        return self.call(SC, "find_actors", {"name": name, "tag": "", "collision_channels": []})

    def list_properties(self, instance):
        """Property names of an object (the tool returns a JSON object)."""
        v = self.call(OBJ, "list_properties", {"instance": instance})
        if isinstance(v, str):
            v = json.loads(v)
        return v

    def set_props(self, instance, values, strict=True):
        """Sets properties, matching the tool's camelCase names.

        The tool uses the editor names (ShadingModel, TwoSided, ParameterName,
        ...); the snake_case spelling of the Unreal Python API is accepted for
        some of them but not for all, so the names are matched here.
        """
        known = self.list_properties(instance)
        lookup = {}
        for key in known:
            lookup[key.lower()] = key
        payload = {}
        for name, value in values.items():
            key = lookup.get(name.lower())
            if key is None:
                key = lookup.get(name.lower().replace("_", ""))
            if key is None:
                if strict:
                    raise RuntimeError("unknown property %r (known: %s)" % (
                        name, ", ".join(sorted(known)[:40])))
                continue
            payload[key] = value
        return self.call(OBJ, "set_properties", {"instance": instance,
                                                 "values": json.dumps(payload)})


def restructure(ue):
    for c in CHARS:
        base = "%s/%s/SK_%s" % (ROOT, c, c)
        root = "%s/%s" % (ROOT, c)
        moves = [
            (base + "/SkeletalMeshes/SK_%s_Skeleton" % c, root + "/SK_%s_Skeleton" % c),
            (base + "/SkeletalMeshes/SK_%s_PhysicsAsset" % c, root + "/SK_%s_PhysicsAsset" % c),
            (base + "/Materials/Material_001", root + "/Materials/MI_" + c),
        ]
        moves += [("%s/SkeletalMeshes/SK_%sAS_%s_%s" % (base, c, c, s), "%s/Animations/AS_%s_%s" % (root, c, s))
                  for s in STATES]
        for src, dst in moves:
            if ue.exists(src):
                ok = ue.call(AST, "move", {"path": src, "new_path": dst})
                print("move %-60s -> %-50s %s" % (src.split("/")[-1], dst, ok))

        # the importer put the mesh into a folder named after it; that folder
        # has to go before the mesh can take its place, so the mesh moves out
        # first (to a temporary name) and into place afterwards
        temp = root + "/SK_%s_Temp" % c
        if ue.exists(base + "/SkeletalMeshes/SK_" + c):
            print("move mesh to temp", ue.call(AST, "move", {
                "path": base + "/SkeletalMeshes/SK_" + c, "new_path": temp}))
        for folder in (base + "/Materials", base + "/SkeletalMeshes", base):
            if ue.exists(folder):
                print("remove", folder, ue.call(AST, "delete", {"path": folder}))
        if ue.exists(temp):
            ok = ue.call(AST, "move", {"path": temp, "new_path": root + "/SK_" + c})
            print("move mesh ->", root + "/SK_" + c, ok)
    print("save:", ue.call(AST, "save_assets", {"asset_paths": []}))


def parent_of(ue, ref):
    v = ue.props(ref, ["parent"])
    p = v.get("parent") if isinstance(v, dict) else None
    if isinstance(p, dict) and p.get("refPath"):
        return p["refPath"].split(".")[0]
    return None


def materials(ue):
    mdir = ROOT + "/Materials"
    ue.call(AST, "create_folder", {"path": mdir})
    # walk up the parent chain of an imported material instance
    src = CHARS["TanPuppy"] + "/Materials/Material_001"
    mid = parent_of(ue, ue.ref(src))
    top = parent_of(ue, ue.ref(mid)) if mid else None
    print("parent chain:", src, "->", mid, "->", top)
    if not top:
        raise RuntimeError("could not resolve the root material")

    base_mat = mdir + "/M_Puppy3D"
    mid_mat = mdir + "/MI_Puppy3D_Base"
    if not ue.exists(base_mat):
        print("duplicate root material:", ue.call(AST, "duplicate", {"path": top, "new_path": base_mat}))
    # "Used with Skeletal Mesh" has to be set on the root material or the mesh
    # falls back to the world grid material in game / PIE.
    print("used with skeletal mesh:", ue.props(ue.ref(base_mat), ["bUsedWithSkeletalMesh"]))
    if not ue.props(ue.ref(base_mat), ["bUsedWithSkeletalMesh"]).get("bUsedWithSkeletalMesh"):
        print("set flag:", ue.call(OBJ, "set_properties", {"instance": ue.ref(base_mat),
                                                           "values": json.dumps({"bUsedWithSkeletalMesh": True})}))
    print("recompile:", ue.call(MAT, "recompile", {"material_or_function": ue.ref(base_mat)}))
    if not ue.exists(mid_mat):
        print("duplicate mid instance:", ue.call(AST, "duplicate", {"path": mid, "new_path": mid_mat}))
    print("reparent mid:", ue.call(MI, "set_parent", {"instance": ue.ref(mid_mat), "parent": ue.ref(base_mat)}))

    for c, imported in CHARS.items():
        inst = "%s/%s/Materials/MI_%s" % (ROOT, c, c)
        if ue.exists(inst):
            tex = ue.call(MI, "get_texture_parameter", {"instance": ue.ref(inst), "name": "BaseColorTexture"})
            tex_path = tex.get("refPath", "") if isinstance(tex, dict) else ""
        else:
            tex_path = ""
        if ue.exists(inst) and "/Game/Imported/" not in tex_path:
            # the rig import created an empty instance (the .glb carries no textures)
            print("replace empty instance:", ue.call(AST, "delete", {"path": inst}))
        if not ue.exists(inst):
            print("duplicate instance:", ue.call(AST, "duplicate",
                                                 {"path": imported + "/Materials/Material_001", "new_path": inst}))
        print("reparent", c, ue.call(MI, "set_parent", {"instance": ue.ref(inst), "parent": ue.ref(mid_mat)}))
        mesh = "%s/%s/SK_%s" % (ROOT, c, c)
        print("assign", c, ue.call(SK, "set_material", {"mesh": ue.ref(mesh), "slot_name": "Material_001",
                                                        "material": ue.ref(inst)}))
        print("  slots:", ue.call(SK, "get_material_slots", {"mesh": ue.ref(mesh)}),
              "material:", ue.call(SK, "get_material", {"mesh": ue.ref(mesh), "slot_name": "Material_001"}))
        print("  parent:", ue.props(ue.ref(inst), ["parent"]))
        for t in ("BaseColorTexture", "NormalTexture", "MetallicRoughnessTexture"):
            print("  ", t, ue.call(MI, "get_texture_parameter", {"instance": ue.ref(inst), "name": t}))
    print("save:", ue.call(AST, "save_assets", {"asset_paths": []}))


def build_sequence(ue, seq_path, actors, anims):
    """Level sequence that plays all 13 states one after another on every actor.

    actors: {label: asset name}      anims: {asset name: {state: package path}}
    Returns {state: (start_frame, end_frame)} in 30 fps display frames.
    """
    folder, name = seq_path.rsplit("/", 1)
    seq = ue.call(SEQ, "create_level_sequence", {"package_path": folder, "asset_name": name})
    ue.call(SEQ, "open_sequence", {"sequence": seq})
    ue.call(SEQ, "set_display_rate", {"sequence": seq, "numerator": 30, "denominator": 1})
    layout = {}
    unit = None
    for label, asset in actors.items():
        found = ue.find(label)
        if not found:
            raise RuntimeError("actor %s not found" % label)
        binding = ue.call(SEQ, "add_actors", {"actors": [found[0]]})[0]
        track = ue.call(SEQ, "add_track_to_binding", {
            "binding": binding,
            "track_type": {"refPath": "/Script/MovieSceneTracks.MovieSceneSkeletalAnimationTrack"}})
        cursor = 0
        for state in STATES:
            section = ue.call(SEQ, "add_section", {"track": track})
            ue.call(SEQ, "set_section_animation", {"section": section, "anim_sequence_path": anims[asset][state]})
            if unit is None:
                # learn the unit once: ticks (24000 / s) or display frames (30 / s)
                rng = ue.call(SEQ, "get_section_range", {"section": section})
                if isinstance(rng, str):
                    rng = json.loads(rng)
                unit = 24000 if rng["end"] > 10000 else 30
            start = cursor
            end = start + int(round(anim_seconds[state] * unit))
            ue.call(SEQ, "set_section_range", {"section": section, "start_frame": start, "end_frame": end})
            layout[state] = (start, end)
            cursor = end + int(round(0.5 * unit))
    total = layout[STATES[-1]][1]
    ue.call(SEQ, "set_playback_range", {"sequence": seq, "start_frame": 0, "end_frame": total})
    ue.call(SEQ, "close_sequence", {})
    # report the layout in 30 fps display frames
    out = {s: (int(round(layout[s][0] * 30.0 / unit)), int(round(layout[s][1] * 30.0 / unit))) for s in STATES}
    print("sequence", seq_path, "unit", unit, "total frames", out[STATES[-1]][1])
    return seq, out


# animation lengths in seconds (rig_anims.duration)
anim_seconds = {"Idle": 3.4, "Walk": 7.0, "Happy": 2.4, "Eat": 3.2, "Sleep": 5.4, "Dragged": 1.2,
                "Talking": 1.2, "Dizzy": 3.0, "Signature": 2.8, "Jump": 1.5, "Spin": 2.2,
                "Wave": 2.4, "Laugh": 2.6}

SHOWCASE = "/Game/Characters/Maps/L_Showcase"


def showcase(ue):
    if ue.call(SC, "get_current_level", {}) != SHOWCASE:
        # a level with unsaved changes cannot be loaded
        ue.call(AST, "save_assets", {"asset_paths": []})
        ue.call(SC, "load_level", {"level_path": SHOWCASE})
    # make room: the two static blueprint puppies move to the outer positions
    for label, x in (("BP_WhitePuppy_Inst", -330.0), ("BP_TanPuppy_Inst", 330.0)):
        found = ue.find(label)
        if found:
            ue.call(ACT, "set_actor_transform", {"actor": found[0], "worldspace": True,
                                                 "xform": {"location": {"x": x, "y": 0.0, "z": 0.0}}})
    actors = {}
    anims = {}
    for c, x in (("WhitePuppy", -110.0), ("TanPuppy", 110.0)):
        label = "SK_%s_Inst" % c
        actors[label] = c
        anims[c] = {s: "%s/%s/Animations/AS_%s_%s" % (ROOT, c, c, s) for s in STATES}
        asset = "%s/%s/SK_%s" % (ROOT, c, c)
        found = ue.find(label)
        if not found:
            a = ue.call(SC, "add_to_scene_from_asset", {
                "asset_path": asset, "name": label,
                "xform": {"location": {"x": x, "y": 0.0, "z": 0.0}}})
            print("spawn", label, a)
        else:
            # the mesh was re-imported: point the actor at it again
            for comp in ue.call(ACT, "get_components", {"actor": found[0]}):
                try:
                    ue.set_props(comp, {"skeletalMesh": ue.ref(asset)})
                except Exception as exc:
                    print("mesh", label, exc)
    seq, layout = build_sequence(ue, ROOT + "/Sequences/LS_Puppies3D_Showcase", actors, anims)
    print("layout:", json.dumps(layout))
    print("save:", ue.call(AST, "save_assets", {"asset_paths": []}))


def main():
    steps = sys.argv[1:] or ["restructure", "materials"]
    ue = Ue()
    for step in steps:
        print("=====", step)
        globals()[step](ue)


if __name__ == "__main__":
    main()
