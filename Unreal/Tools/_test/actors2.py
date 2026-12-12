import sys, json
sys.path.insert(0, r"D:\gem\LinePuppyDuo.Windows\Unreal\Tools")
from ue_mcp import UnrealMcp
c = UnrealMcp(); c.initialize()
r = c.call("call_tool", {"toolset_name": "editor_toolset.toolsets.scene.SceneTools",
                          "tool_name": "find_actors",
                          "arguments": {"root": None, "name": "", "actor_type": None, "tag": "",
                                        "bounds": None, "collision_channels": []}})
txt = r["result"]["content"][0]["text"]
try:
    data = json.loads(txt)
    print("count:", len(data))
    for a in data:
        print(json.dumps(a, ensure_ascii=False)[:230])
except Exception as e:
    print("raw:", txt[:1500])
