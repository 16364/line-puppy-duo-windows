import sys, json
sys.path.insert(0, r"D:\gem\LinePuppyDuo.Windows\Unreal\Tools")
from ue_mcp import UnrealMcp

c = UnrealMcp()
c.initialize()

def call(toolset, tool, args):
    r = c.call("call_tool", {"toolset_name": toolset, "tool_name": tool, "arguments": args})
    txt = r["result"]["content"][0]["text"]
    try:
        v = json.loads(txt)
        if isinstance(v, dict) and "returnValue" in v:
            return v["returnValue"]
        return v
    except Exception:
        return txt

AST = "editor_toolset.toolsets.asset.AssetTools"
SC = "editor_toolset.toolsets.scene.SceneTools"
ACT = "editor_toolset.toolsets.actor.ActorTools"
OBJ = "editor_toolset.toolsets.object.ObjectTools"
MAT = "editor_toolset.toolsets.material.MaterialTools"

MAP_DIR = "/Game/Characters/Maps"
MAP = MAP_DIR + "/L_Showcase"

# what engine maps can we use as a template?
eng = call(AST, "find_assets", {"folder_path": "/Engine/Maps", "name": "", "recursive": True})
print("engine maps:", json.dumps(eng, ensure_ascii=False)[:900])

if call(AST, "exists", {"asset_path": MAP}):
    call(AST, "delete", {"path": MAP})
call(AST, "create_folder", {"path": MAP_DIR})
src = "/Engine/Maps/Templates/Template_Default"
if not call(AST, "exists", {"asset_path": src}):
    src = "/Engine/Maps/Entry"
dup = call(AST, "duplicate", {"source": src, "destination": MAP, "asset_name": "L_Showcase"})
print("duplicate:", json.dumps(dup, ensure_ascii=False)[:400])
print("load:", json.dumps(call(SC, "load_level", {"level_path": MAP}), ensure_ascii=False)[:300])
print("current:", json.dumps(call(SC, "get_current_level", {}), ensure_ascii=False)[:200])
