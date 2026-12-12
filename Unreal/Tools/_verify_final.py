import json, sys
sys.path.insert(0, r"D:\gem\LinePuppyDuo.Windows\Unreal\Tools")
from ue_mcp import UnrealMcp

FOLDER = "/Game/Imported/20-42-34-094-asset_20261207-204234-094_594479fcee17_36b567ec-generated_model_01994240"
AT = "editor_toolset.toolsets.asset.AssetTools"
client = UnrealMcp()
client.initialize()

def text_of(raw):
    content = raw.get("result", {}).get("content", [])
    return "".join(i.get("text", "") for i in content if i.get("type") == "text")

print("SAVE_ALL:", text_of(client.call("call_tool", {"toolset_name": AT, "tool_name": "save_assets", "arguments": {"asset_paths": []}}))[:300])
print("ASSETS:", text_of(client.call("call_tool", {"toolset_name": AT, "tool_name": "find_assets", "arguments": {"folder_path": "/Game/Imported", "name": "", "recursive": True}}))[:1200])
print("CHARS:", text_of(client.call("call_tool", {"toolset_name": AT, "tool_name": "find_assets", "arguments": {"folder_path": "/Game/Characters", "name": "", "recursive": True}}))[:1200])
