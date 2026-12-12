import sys, json, base64, os
sys.path.insert(0, r"D:\gem\LinePuppyDuo.Windows\Unreal\Tools")
from ue_mcp import UnrealMcp
import ue_capture
c = ue_capture.client()
APP = "EditorToolset.EditorAppToolset"
print("pie running:", json.dumps(c.call("call_tool", {"toolset_name": APP, "tool_name": "IsPIERunning", "arguments": {}}), ensure_ascii=False)[:200])
print("start:", json.dumps(c.call("call_tool", {"toolset_name": APP, "tool_name": "StartPIE", "arguments": {}}), ensure_ascii=False)[:300])
ue_capture.capture("pie_test", {"x": 86, "y": 86, "z": 30}, {"pitch": -5, "yaw": -90, "roll": 0})
print("stop:", json.dumps(c.call("call_tool", {"toolset_name": APP, "tool_name": "StopPIE", "arguments": {}}), ensure_ascii=False)[:300])
