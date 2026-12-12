import base64, json, os, sys
sys.path.insert(0, r"D:\gem\LinePuppyDuo.Windows\Unreal\Tools")
from ue_mcp import UnrealMcp

FOLDER = "/Game/Imported/11-22-40-854-asset_20261212-112240-854_68c0b42ed30f_d03f131f-bear_hearts_model_98094336"
MESH_PKG = FOLDER + "/StaticMeshes/11-22-40-854-asset_202__hearts_model_98094336"
MAT_PKG = FOLDER + "/Materials/Material_001"
TEX_BASE = FOLDER + "/Textures/texture_pbr_20250901"
OUT_DIR = r"D:\gem\LinePuppyDuo.Windows\Unreal\Tools\_shots"

client = UnrealMcp()
client.initialize()

def text_of(raw):
    content = raw.get("result", {}).get("content", [])
    return "".join(i.get("text", "") for i in content if i.get("type") == "text")

def shoot(pkg, name):
    out = text_of(client.call("call_tool", {"toolset_name": "EditorToolset.EditorAppToolset", "tool_name": "CaptureAssetImage", "arguments": {"assetPath": pkg}}))
    try:
        rv = json.loads(out).get("returnValue", {})
    except ValueError:
        return "PARSE_FAIL: " + out[:200]
    if isinstance(rv, dict) and rv.get("data"):
        path = os.path.join(OUT_DIR, name)
        with open(path, "wb") as fh:
            fh.write(base64.b64decode(rv["data"]))
        return path
    return "NO_IMAGE: " + out[:200]

print("mesh:", shoot(MESH_PKG, "bear_hearts_mesh2.png"))
print("material:", shoot(MAT_PKG, "bear_hearts_material.png"))
print("basecolor:", shoot(TEX_BASE, "bear_hearts_basecolor.png"))
