import json, struct, sys
sys.path.insert(0, r"D:\gem\LinePuppyDuo.Windows\Unreal\Tools")
from ue_mcp import UnrealMcp

SRC = r"C:\Users\zjl\.minimax\v2\assets\2026\12\07\20-42-34-094-asset_20261207-204234-094_594479fcee17_36b567ec-generated_model_01994240.glb"
with open(SRC, "rb") as fh:
    fh.read(12)
    clen, _ctype = struct.unpack("<II", fh.read(8))
    gltf = json.loads(fh.read(clen).decode("utf-8"))
print("GLTF_MATERIAL:", json.dumps(gltf["materials"][0], ensure_ascii=False))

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

def call(ts, tool, args):
    return text_of(client.call("call_tool", {"toolset_name": ts, "tool_name": tool, "arguments": args}))

desc = json.loads(text_of(client.call("describe_toolset", {"toolset_name": OT})))
schemas = {t["name"].split(".")[-1]: (t.get("inputSchema") or {}) for t in desc.get("tools", [])}
print("GET_SCHEMA:", json.dumps(schemas.get("get_properties"), ensure_ascii=False))
print("LIST_SCHEMA:", json.dumps(schemas.get("list_properties"), ensure_ascii=False))

raw = call(OT, "list_properties", {"object": {"refPath": TEX["base"]}})
print("LIST_RAW:", raw[:1200])

for label, ref in TEX.items():
    out = call(OT, "get_properties", {"object": {"refPath": ref}, "property_names": ["srgb", "compression_settings", "mip_gen_settings"]})
    print("TEX", label, "->", out[:600])
