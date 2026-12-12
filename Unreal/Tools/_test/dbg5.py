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
ACT = "editor_toolset.toolsets.actor.ActorTools"
APP = "EditorToolset.EditorAppToolset"
print("selected:", json.dumps(call(APP, "GetSelectedActors", {}), ensure_ascii=False)[:400])
inst = {"refPath": "/Game/Characters/Maps/L_Showcase.L_Showcase:PersistentLevel.BP_TanPuppy_C_13"}
print("tan components:", json.dumps(call(ACT, "get_components", {"actor": inst}), ensure_ascii=False)[:600])
ue_capture.capture("base_tan", {"x": 86, "y": 42, "z": 14}, {"pitch": 4, "yaw": -90, "roll": 0})
