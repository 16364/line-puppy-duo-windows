import json, os, sys
sys.path.insert(0, r"D:\gem\LinePuppyDuo.Windows\Unreal\Tools")
from ue_mcp import UnrealMcp

FOLDER = "/Game/Imported/20-42-34-094-asset_20261207-204234-094_594479fcee17_36b567ec-generated_model_01994240"
MAT_PKG = FOLDER + "/Materials/Material_001"
MAT_REF = MAT_PKG + ".Material_001"
TS = "editor_toolset.toolsets.material_instance.MaterialInstanceTools"

client = UnrealMcp()
client.initialize()

def text_of(raw):
    content = raw.get("result", {}).get("content", [])
    return "".join(i.get("text", "") for i in content if i.get("type") == "text")

desc_raw = client.call("describe_toolset", {"toolset_name": TS})
desc = json.loads(text_of(desc_raw))
tools = desc.get("tools", [])
print("TOOLS:", [t.get("name") for t in tools])

targets = [t for t in tools if any(k in t.get("name", "").lower() for k in ("texture", "param"))]
for t in targets:
    name = t.get("name")
    props = (t.get("inputSchema") or {}).get("properties", {})
    args = {}
    for k in props:
        if k in ("material_instance", "material", "instance", "asset", "object", "material_instance_constant"):
            args[k] = {"refPath": MAT_REF}
    print("CALL", name, "args", json.dumps(args))
    raw = client.call("call_tool", {"toolset_name": TS, "tool_name": name, "arguments": args})
    print(text_of(raw)[:1500])
    print()
