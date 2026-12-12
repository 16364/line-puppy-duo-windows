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
APP = "EditorToolset.EditorAppToolset"

data = call(SC, "find_actors", {"root": None, "name": "", "actor_type": None, "tag": "",
                                "bounds": None, "collision_channels": []})
for a in data:
    ref = a.get("refPath", "")
    if "BP_" in ref or "StaticMeshActor" in ref or "Light" in ref:
        t = call(ACT, "get_actor_transform", {"actor": {"refPath": ref}})
        print(ref.split(":")[-1], "->", json.dumps(t, ensure_ascii=False)[:200])

print("--- camera tests ---")
ue_capture.capture("tan_via_vpcam", {"x": 86, "y": 92, "z": 30}, {"pitch": -6, "yaw": -90, "roll": 0})
call(APP, "SetCameraTransform", {"transform": {"location": {"x": 86, "y": 92, "z": 30},
                                              "rotation": {"pitch": -6, "yaw": -90, "roll": 0}}})
ue_capture.capture("tan_via_setcam", {"x": 86, "y": 92, "z": 30}, {"pitch": -6, "yaw": -90, "roll": 0})
ue_capture.capture("tan_wide", {"x": 0, "y": 150, "z": 30}, {"pitch": -6, "yaw": -90, "roll": 0})
