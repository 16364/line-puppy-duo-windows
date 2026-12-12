import json, sys
sys.path.insert(0, r"D:\gem\LinePuppyDuo.Windows\Unreal\Tools")
from ue_mcp import UnrealMcp

FOLDER = "/Game/Imported/20-42-34-094-asset_20261207-204234-094_594479fcee17_36b567ec-generated_model_01994240"
MAT_REF = FOLDER + "/Materials/Material_001.Material_001"
TS = "editor_toolset.toolsets.material_instance.MaterialInstanceTools"

client = UnrealMcp()
client.initialize()

def text_of(raw):
    content = raw.get("result", {}).get("content", [])
    return "".join(i.get("text", "") for i in content if i.get("type") == "text")

desc = json.loads(text_of(client.call("describe_toolset", {"toolset_name": TS})))
for t in desc.get("tools", []):
    if t.get("name", "").endswith(("get_texture_parameter", "list_parameters")):
        print("SCHEMA", t.get("name"))
        print(json.dumps(t.get("inputSchema"), ensure_ascii=False))

out = text_of(client.call("call_tool", {"toolset_name": TS, "tool_name": "list_parameters", "arguments": {"material": {"refPath": MAT_REF}}}))
print("LIST_PARAMETERS:")
print(out[:4000])
