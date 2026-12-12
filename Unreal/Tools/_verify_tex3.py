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
MI = "editor_toolset.toolsets.material_instance.MaterialInstanceTools"
MAT_REF = FOLDER + "/Materials/Material_001.Material_001"

client = UnrealMcp()
client.initialize()

def text_of(raw):
    content = raw.get("result", {}).get("content", [])
    return "".join(i.get("text", "") for i in content if i.get("type") == "text")

def call(ts, tool, args):
    return text_of(client.call("call_tool", {"toolset_name": TS_ARG(ts), "tool_name": tool, "arguments": args}))

def TS_ARG(ts):
    return ts

for label, ref in TEX.items():
    out = call(OT, "get_properties", {"instance": {"refPath": ref}, "properties": ["srgb", "compression_settings", "mip_gen_settings", "lod_group"]})
    print("TEX", label, "->", out[:700])

for name in ("SpecularColorFactor", "SpecularFactor"):
    print("VEC", name, "->", call(MI, "get_vector_parameter", {"instance": {"refPath": MAT_REF}, "name": name})[:300])

log = r"D:\gem\LinePuppyDuo.Windows\Unreal\LinePuppyDuo3D\Saved\Logs\LinePuppyDuo3D.log"
try:
    with open(log, "r", encoding="utf-8", errors="replace") as fh:
        for line in fh:
            low = line.lower()
            if "specular" in low or "khr_materials" in low:
                print("LOG:", line.strip()[:300])
except Exception as exc:
    print("LOGERR", exc)
