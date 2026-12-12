import base64, json, os, sys
sys.path.insert(0, r"D:\gem\LinePuppyDuo.Windows\Unreal\Tools")
from ue_mcp import UnrealMcp

FOLDER = "/Game/Imported/20-42-34-094-asset_20261207-204234-094_594479fcee17_36b567ec-generated_model_01994240"
MESH_NAME = "20-42-34-094-asset_2026_enerated_model_01994240"
MESH_PKG = FOLDER + "/StaticMeshes/" + MESH_NAME
MESH_REF = MESH_PKG + "." + MESH_NAME
SM = "editor_toolset.toolsets.static_mesh.StaticMeshTools"
AT = "editor_toolset.toolsets.asset.AssetTools"
OUT_DIR = r"D:\gem\LinePuppyDuo.Windows\Unreal\Tools\_shots"
os.makedirs(OUT_DIR, exist_ok=True)

client = UnrealMcp()
client.initialize()

def call(toolset, tool, args):
    raw = client.call("call_tool", {"toolset_name": toolset, "tool_name": tool, "arguments": args})
    content = raw.get("result", {}).get("content", [])
    text = "".join(i.get("text", "") for i in content if i.get("type") == "text")
    try:
        return json.loads(text)
    except ValueError:
        return {"raw": text[:1500]}

def shoot(name):
    rv = call("EditorToolset.EditorAppToolset", "CaptureAssetImage", {"assetPath": MESH_PKG}).get("returnValue", {})
    if isinstance(rv, dict) and rv.get("data"):
        path = os.path.join(OUT_DIR, name)
        with open(path, "wb") as fh:
            fh.write(base64.b64decode(rv["data"]))
        return path
    return None

res = {}
res["nanite_initial"] = call(SM, "is_nanite_enabled", {"mesh": {"refPath": MESH_REF}})
res["asset_tags"] = call(AT, "get_asset_tags", {"asset_path": MESH_PKG})

res["disable_nanite"] = call(SM, "set_nanite_enabled", {"mesh": {"refPath": MESH_REF}, "enabled": False})
res["tris_nanite_off"] = call(SM, "get_triangle_count", {"mesh": {"refPath": MESH_REF}, "lod_index": 0})
res["verts_nanite_off"] = call(SM, "get_vertex_count", {"mesh": {"refPath": MESH_REF}, "lod_index": 0})
res["bounds_nanite_off"] = call(SM, "get_bounds", {"mesh": {"refPath": MESH_REF}})
res["thumb_full_detail"] = shoot("imported_mesh_full.png")

res["enable_nanite"] = call(SM, "set_nanite_enabled", {"mesh": {"refPath": MESH_REF}, "enabled": True})
res["tris_nanite_on"] = call(SM, "get_triangle_count", {"mesh": {"refPath": MESH_REF}, "lod_index": 0})
res["thumb_final"] = shoot("imported_mesh_final.png")

res["save"] = call(AT, "save_assets", {"asset_paths": [MESH_PKG]})
res["dirty_after"] = call(AT, "is_dirty", {"asset_path": MESH_PKG})

print(json.dumps(res, indent=2, ensure_ascii=False)[:6000])
