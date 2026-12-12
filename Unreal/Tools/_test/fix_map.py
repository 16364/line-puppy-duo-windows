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
AST = "editor_toolset.toolsets.asset.AssetTools"
SC = "editor_toolset.toolsets.scene.SceneTools"
MAP = "/Game/Characters/Maps/L_Showcase"
print("save map:", json.dumps(call(AST, "save_assets", {"asset_paths": [MAP]}), ensure_ascii=False)[:200])
print("load:", json.dumps(call(SC, "load_level", {"level_path": MAP}), ensure_ascii=False)[:300])
print("current:", json.dumps(call(SC, "get_current_level", {}), ensure_ascii=False)[:200])
