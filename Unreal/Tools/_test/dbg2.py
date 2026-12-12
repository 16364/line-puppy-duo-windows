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
OBJ = "editor_toolset.toolsets.object.ObjectTools"
comp = {"refPath": "/Game/Characters/Blueprints/BP_WhitePuppy.BP_WhitePuppy_C:Body_GEN_VARIABLE"}
props = call(OBJ, "list_properties", {"instance": comp})
try:
    data = json.loads(props) if isinstance(props, str) else props
    keys = list(data.keys()) if isinstance(data, dict) else data
    print("PROP KEYS:", json.dumps(keys, ensure_ascii=False))
    for k in keys:
        if any(s in k.lower() for s in ("mesh", "materi", "visib", "shadow")):
            print("  ", k, "->", json.dumps(data[k], ensure_ascii=False)[:220])
except Exception as e:
    print("raw:", str(props)[:3000], e)
