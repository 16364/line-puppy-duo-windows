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
SC = "editor_toolset.toolsets.scene.SceneTools"
res = call(SC, "find_actors", {"root": None, "name": "", "actor_type": None, "tag": "",
                               "bounds": None, "collision_channels": []})
try:
    data = json.loads(res) if isinstance(res, str) else res
    for a in data:
        print(a.get("name"), "|", a.get("class"), "|", a.get("label"))
except Exception:
    print(res)
