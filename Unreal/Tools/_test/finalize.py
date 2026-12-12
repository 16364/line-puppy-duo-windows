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
SM = "editor_toolset.toolsets.static_mesh.StaticMeshTools"
AST = "editor_toolset.toolsets.asset.AssetTools"

for n in ("SM_WhitePuppy", "SM_WhitePuppy_Flower", "SM_TanPuppy"):
    p = "/Game/Characters/Meshes/" + n
    ref = {"refPath": p + "." + n}
    res = call(SM, "generate_lods", {"mesh": ref, "triangle_percents": [100, 50, 25, 12]})
    print(n, "lods:", json.dumps(res, ensure_ascii=False)[:160], "count:", call(SM, "get_lod_count", {"mesh": ref}))

for junk in ("/Game/_Test/SM_TestCube", "/Game/_Test/SM_TestObj", "/Game/_Test/SM_Marker",
             "/Game/_Test/MatA", "/Game/_Test/MatB"):
    print("delete", junk, json.dumps(call(AST, "delete", {"path": junk}), ensure_ascii=False)[:80])
print("save:", json.dumps(call(AST, "save_assets", {"asset_paths": []}), ensure_ascii=False)[:100])
