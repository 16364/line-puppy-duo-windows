import sys, json
sys.path.insert(0, r"D:\gem\LinePuppyDuo.Windows\Unreal\Tools")
from ue_mcp import UnrealMcp
c = UnrealMcp(); c.initialize()
r = c.call("call_tool", {"toolset_name": "editor_toolset.toolsets.scene.SceneTools",
                          "tool_name": "find_actors",
                          "arguments": {"root": None, "name": "", "actor_type": None, "tag": "",
                                        "bounds": None, "collision_channels": []}})
txt = r["result"]["content"][0]["text"]
data = json.loads(txt)
items = data.get("returnValue", data)
print("count:", len(items))
for a in items:
    if isinstance(a, dict):
        label = a.get("label") or a.get("name") or "?"
        cls = a.get("class") or a.get("className") or a.get("type") or "?"
        print("%-28s | %-34s | %s" % (label, str(cls)[:34], a.get("refPath", "")[-90:]))
    else:
        print(str(a)[:200])
