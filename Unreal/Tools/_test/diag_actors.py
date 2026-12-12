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
ACT = "editor_toolset.toolsets.actor.ActorTools"
data = call(SC, "find_actors", {"root": None, "name": "", "actor_type": None, "tag": "",
                                "bounds": None, "collision_channels": []})
for a in data:
    ref = a.get("refPath", "")
    t = call(ACT, "get_actor_transform", {"actor": {"refPath": ref}})
    loc = t.get("location") if isinstance(t, dict) else None
    print("%-42s loc=%s" % (ref.split(":")[-1], json.dumps(loc, ensure_ascii=False)))
