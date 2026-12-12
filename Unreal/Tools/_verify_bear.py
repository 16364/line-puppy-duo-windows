import base64, json, os, sys
sys.path.insert(0, r"D:\gem\LinePuppyDuo.Windows\Unreal\Tools")
from ue_mcp import UnrealMcp

FOLDER = "/Game/Imported/11-22-40-854-asset_20261212-112240-854_68c0b42ed30f_d03f131f-bear_hearts_model_98094336"
MESH_NAME = "11-22-40-854-asset_202__hearts_model_98094336"
MESH_PKG = FOLDER + "/StaticMeshes/" + MESH_NAME
MESH_REF = MESH_PKG + "." + MESH_NAME
MAT_REF = FOLDER + "/Materials/Material_001.Material_001"
SM = "editor_toolset.toolsets.static_mesh.StaticMeshTools"
AT = "editor_toolset.toolsets.asset.AssetTools"
MI = "editor_toolset.toolsets.material_instance.MaterialInstanceTools"
OT = "editor_toolset.toolsets.object.ObjectTools"
OUT_DIR = r"D:\gem\LinePuppyDuo.Windows\Unreal\Tools\_shots"
os.makedirs(OUT_DIR, exist_ok=True)

client = UnrealMcp()
client.initialize()

def call(ts, tool, args):
    raw = client.call("call_tool", {"toolset_name": ts, "tool_name": tool, "arguments": args})
    content = raw.get("result", {}).get("content", [])
    text = "".join(i.get("text", "") for i in content if i.get("type") == "text")
    try:
        return json.loads(text)
    except ValueError:
        return {"raw": text[:600]}

res = {}
res["assets"] = call(AT, "find_assets", {"folder_path": FOLDER, "name": "", "recursive": True})
res["class"] = call(AT, "get_asset_class", {"asset_path": MESH_PKG})
res["tags"] = call(AT, "get_asset_tags", {"asset_path": MESH_PKG})
res["bounds"] = call(SM, "get_bounds", {"mesh": {"refPath": MESH_REF}})
res["tris_lod0"] = call(SM, "get_triangle_count", {"mesh": {"refPath": MESH_REF}, "lod_index": 0})
res["verts_lod0"] = call(SM, "get_vertex_count", {"mesh": {"refPath": MESH_REF}, "lod_index": 0})
res["slots"] = call(SM, "get_material_slots", {"mesh": {"refPath": MESH_REF}})
res["lods"] = call(SM, "get_lod_count", {"mesh": {"refPath": MESH_REF}})
res["nanite"] = call(SM, "is_nanite_enabled", {"mesh": {"refPath": MESH_REF}})
res["mesh_deps"] = call(AT, "get_dependencies", {"asset_path": MESH_PKG})
res["dirty"] = call(AT, "is_dirty", {"asset_path": MESH_PKG})
for name in ("BaseColorTexture", "NormalTexture", "MetallicRoughnessTexture"):
    res["param_" + name] = call(MI, "get_texture_parameter", {"instance": {"refPath": MAT_REF}, "name": name})
res["specular_factor"] = call(MI, "get_scalar_parameter", {"instance": {"refPath": MAT_REF}, "name": "SpecularFactor"})
for label, leaf in (("base", "texture_pbr_20250901"), ("normal", "texture_pbr_20250901_normal"), ("metalrough", "texture_pbr_20250901_met_e_pbr_20250901_roughness")):
    pkg = FOLDER + "/Textures/" + leaf
    res["tex_" + label] = call(OT, "get_properties", {"instance": {"refPath": pkg + "." + leaf}, "properties": ["srgb"]})

rv = call("EditorToolset.EditorAppToolset", "CaptureAssetImage", {"assetPath": MESH_PKG}).get("returnValue", {})
if isinstance(rv, dict) and rv.get("data"):
    path = os.path.join(OUT_DIR, "bear_hearts_mesh.png")
    with open(path, "wb") as fh:
        fh.write(base64.b64decode(rv["data"]))
    res["thumbnail"] = path
else:
    res["thumbnail"] = None

res["previous_assets"] = call(AT, "find_assets", {"folder_path": "/Game/Imported/20-42-34-094-asset_20261207-204234-094_594479fcee17_36b567ec-generated_model_01994240", "name": "", "recursive": True})
res["characters"] = call(AT, "find_assets", {"folder_path": "/Game/Characters", "name": "", "recursive": True})

print(json.dumps(res, indent=2, ensure_ascii=False)[:9000])
