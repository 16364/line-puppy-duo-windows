import sys, json
sys.path.insert(0, r"D:\gem\LinePuppyDuo.Windows\Unreal\Tools")
from ue_mcp import UnrealMcp
c = UnrealMcp(); c.initialize()
def call(ts, tool, args):
    r = c.call("call_tool", {"toolset_name": ts, "tool_name": tool, "arguments": args})
    txt = r["result"]["content"][0]["text"]
    try:
        v = json.loads(txt)
        return v.get("returnValue", v) if isinstance(v, dict) else v
    except Exception:
        return txt
def j(x): return json.dumps(x, ensure_ascii=False)[:900]

ACT = "editor_toolset.toolsets.actor.ActorTools"
OBJ = "editor_toolset.toolsets.object.ObjectTools"
SC = "editor_toolset.toolsets.scene.SceneTools"

inst = {"refPath": "/Game/Characters/Maps/L_Showcase.L_Showcase:PersistentLevel.BP_WhitePuppy_C_0"}
print("components of instance:", j(call(ACT, "get_components", {"actor": inst})))
print("props of instance:", j(call(OBJ, "get_properties", {"instance": inst, "properties": ["root_component", "hidden", "actor_hidden_in_game", "replicatedmovement"]})))
bpcomp = {"refPath": "/Game/Characters/Blueprints/BP_WhitePuppy.BP_WhitePuppy_C:Body_GEN_VARIABLE"}
print("bp body props:", j(call(OBJ, "get_properties", {"instance": bpcomp, "properties": ["static_mesh", "mobility", "visible", "hidden"]})))
print("set ret:", j(call(OBJ, "set_properties", {"instance": bpcomp, "values": json.dumps({"static_mesh": {"refPath": "/Game/Characters/Meshes/SM_WhitePuppy.SM_WhitePuppy"}})})))
print("bp body props after:", j(call(OBJ, "get_properties", {"instance": bpcomp, "properties": ["static_mesh"]})))
print("actors:", j(call(SC, "find_actors", {"name": ""})))
