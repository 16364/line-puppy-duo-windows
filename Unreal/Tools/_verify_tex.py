import json, sys
sys.path.insert(0, r"D:\gem\LinePuppyDuo.Windows\Unreal\Tools")
from ue_mcp import UnrealMcp

FOLDER = "/Game/Imported/20-42-34-094-asset_20261207-204234-094_594479fcee17_36b567ec-generated_model_01994240"
MAT_REF = FOLDER + "/Materials/Material_001.Material_001"
TEX = {
    "base": FOLDER + "/Textures/texture_pbr_20250901.texture_pbr_20250901",
    "normal": FOLDER + "/Textures/texture_pbr_20250901_normal.texture_pbr_20250901_normal",
    "metalrough": FOLDER + "/Textures/texture_pbr_20250901_meta_re_pbr_20250901_roughness.texture_pbr_20250901_meta_re_pbr_20250901_roughness",
}
MI = "editor_toolset.toolsets.material_instance.MaterialInstanceTools"
OT = "editor_toolset.toolsets.object.ObjectTools"

client = UnrealMcp()
client.initialize()

def text_of(raw):
    content = raw.get("result", {}).get("content", [])
    return "".join(i.get("text", "") for i in content if i.get("type") == "text")

def call(ts, tool, args):
    return text_of(client.call("call_tool", {"toolset_name": ts, "tool_name": tool, "arguments": args}))

for name in ("SpecularFactor", "MetallicFactor", "RoughnessFactor", "NormalScale", "IOR"):
    print("SCALAR", name, "->", call(MI, "get_scalar_parameter", {"instance": {"refPath": MAT_REF}, "name": name})[:260])

desc = json.loads(text_of(client.call("describe_toolset", {"toolset_name": OT})))
schemas = {t["name"].split(".")[-1]: (t.get("inputSchema") or {}) for t in desc.get("tools", [])}
print("OBJECT_TOOLS:", sorted(schemas.keys()))

def build_args(schema, obj_ref, names=None):
    args = {}
    for k, v in (schema.get("properties") or {}).items():
        t = v.get("type")
        if t == "object" and "refPath" in (v.get("properties") or {}):
            args[k] = {"refPath": obj_ref}
        elif t == "array" and names is not None:
            args[k] = names
    return args

lp = schemas.get("list_properties", {})
gp = schemas.get("get_properties", {})
for label, ref in TEX.items():
    out = call(OT, "list_properties", build_args(lp, ref))
    try:
        props = json.loads(out).get("returnValue", [])
    except ValueError:
        props = []
    names = []
    for p in props:
        if isinstance(p, dict):
            names.append(str(p.get("name")))
        else:
            names.append(str(p))
    wanted = [n for n in names if any(k in n.lower() for k in ("srgb", "compression", "filter", "address", "lod", "mip", "size"))]
    print("TEX", label, "PROPS:", wanted[:30])
    if wanted:
        print("TEX", label, "VALUES:", call(OT, "get_properties", build_args(gp, ref, wanted))[:900])
