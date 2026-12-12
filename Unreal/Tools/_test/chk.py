import sys, json
sys.path.insert(0, r"D:\gem\LinePuppyDuo.Windows\Unreal\Tools")
from ue_mcp import UnrealMcp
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
SC = "editor_toolset.toolsets.scene.SceneTools"
ACT = "editor_toolset.toolsets.actor.ActorTools"
data = call(SC, "find_actors", {"root": None, "name": "", "actor_type": None, "tag": "",
                                "bounds": None, "collision_channels": []})
print("actors:", len(data))
for a in data:
    ref = a.get("refPath", "")
    t = call(ACT, "get_actor_transform", {"actor": {"refPath": ref}})
    comps = call(ACT, "get_components", {"actor": {"refPath": ref}})
    names = []
    if isinstance(comps, list):
        names = [c["refPath"].split(":")[-1].split(".")[-1] for c in comps]
    loc = t.get("location") if isinstance(t, dict) else None
    print("%-34s %-34s %s" % (ref.split(":")[-1][:34], json.dumps(loc) if loc else "", names))
ue_capture.capture("origin_empty", {"x": 0, "y": 60, "z": 16}, {"pitch": 8, "yaw": -90, "roll": 0})
