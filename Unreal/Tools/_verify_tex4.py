import json, sys
sys.path.insert(0, r"D:\gem\LinePuppyDuo.Windows\Unreal\Tools")
from ue_mcp import UnrealMcp

FOLDER = "/Game/Imported/20-42-34-094-asset_20261207-204234-094_594479fcee17_36b567ec-generated_model_01994240"
TEX = {
    "base": FOLDER + "/Textures/texture_pbr_20250901.texture_pbr_20250901",
    "normal": FOLDER + "/Textures/texture_pbr_20250901_normal.texture_pbr_20250901_normal",
    "metalrough": FOLDER + "/Textures/texture_pbr_20250901_meta_re_pbr_20250901_roughness.texture_pbr_20250901_meta_re_pbr_20250901_roughness",
}
OT = "editor_toolset.toolsets.object.ObjectTools"

client = UnrealMcp()
client.initialize()

def text_of(raw):
    content = raw.get("result", {}).get("content", [])
    return "".join(i.get("text", "") for i in content if i.get("type") == "text")

for label, ref in TEX.items():
    for prop in ("srgb", "compression_settings"):
        out = text_of(client.call("call_tool", {"toolset_name": OT, "tool_name": "get_properties", "arguments": {"instance": {"refPath": ref}, "properties": [prop]}}))
        print("TEX", label, prop, "->", out[:400])
