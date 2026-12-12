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

for name in ("BaseColorTexture", "NormalTexture", "MetallicRoughnessTexture", "OcclusionTexture", "SpecularTexture", "EmissiveTexture"):
    out = text_of(client.call("call_tool", {"toolset_name": TS, "tool_name": "get_texture_parameter", "arguments": {"instance": {"refPath": MAT_REF}, "name": name}}))
    print(name, "->", out[:400])
