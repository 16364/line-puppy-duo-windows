"""Capture UE viewport screenshots through the MCP server and save them as PNG."""
import base64
import json
import os
import sys

sys.path.insert(0, r"D:\gem\LinePuppyDuo.Windows\Unreal\Tools")
from ue_mcp import UnrealMcp

IMG = r"D:\gem\LinePuppyDuo.Windows\Unreal\Tools\_shots"
os.makedirs(IMG, exist_ok=True)

_client = None


def client():
    global _client
    if _client is None:
        _client = UnrealMcp()
        _client.initialize()
    return _client


def _extract_image(raw):
    content = raw.get("result", {}).get("content", [])
    for item in content:
        if item.get("type") == "image":
            return item["data"]
        if item.get("type") == "text":
            try:
                payload = json.loads(item.get("text", ""))
            except Exception:
                continue
            rv = payload.get("returnValue", {}) if isinstance(payload, dict) else {}
            img = rv.get("image") if isinstance(rv, dict) else None
            if isinstance(img, dict) and img.get("data"):
                return img["data"]
    return None


def capture(label, location, rotation, show_ui=False):
    args = {
        "captureTransform": {
            "location": location,
            "rotation": rotation,
        },
        "annotations": {"gridSpacing": 0, "gridExtent": 0, "gridHeight": 0,
                        "maxLabelDistance": 0, "classFilter": None, "maxLabels": 0},
        "bShowUI": show_ui,
    }
    raw = client().call("call_tool", {"toolset_name": "EditorToolset.EditorAppToolset",
                                      "tool_name": "CaptureViewport", "arguments": args})
    data = _extract_image(raw)
    if not data:
        err = json.dumps(raw, ensure_ascii=False)[:600]
        print("NO IMAGE for", label, err)
        return None
    path = os.path.join(IMG, label + ".png")
    with open(path, "wb") as fh:
        fh.write(base64.b64decode(data))
    print("SAVED", path, os.path.getsize(path), "bytes")
    return path


if __name__ == "__main__":
    capture("showcase_both", {"x": 0, "y": 300, "z": 42}, {"pitch": -4, "yaw": -90, "roll": 0})
