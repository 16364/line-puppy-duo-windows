import sys, json, base64, os
sys.path.insert(0, r"D:\gem\LinePuppyDuo.Windows\Unreal\Tools")
from ue_mcp import UnrealMcp

IMG = r"D:\gem\LinePuppyDuo.Windows\Unreal\Tools\_shots"
os.makedirs(IMG, exist_ok=True)
c = UnrealMcp()
c.initialize()

def try_capture(label, xf):
    ann_variants = [
        {"gridSpacing": 0, "gridExtent": 0, "gridHeight": 0, "maxLabelDistance": 0,
         "classFilter": None, "maxLabels": 0},
        {"gridSpacing": 0, "gridExtent": 0, "gridHeight": 0, "maxLabelDistance": 0,
         "classFilter": {"refPath": "/Script/Engine.Actor"}, "maxLabels": 0},
    ]
    for i, ann in enumerate(ann_variants):
        args = {"captureTransform": xf, "annotations": ann, "bShowUI": False}
        r = c.call("call_tool", {"toolset_name": "EditorToolset.EditorAppToolset",
                                  "tool_name": "CaptureViewport", "arguments": args})
        content = r.get("result", {}).get("content", [])
        for item in content:
            if item.get("type") == "image":
                fname = os.path.join(IMG, label + ".png")
                with open(fname, "wb") as fh:
                    fh.write(base64.b64decode(item["data"]))
                print("SAVED", fname, os.path.getsize(fname), "bytes")
                return True
            if item.get("type") == "text":
                print("text:", item.get("text", "")[:500])
    return False

xf = {"location": {"x": 0, "y": 300, "z": 42},
      "rotation": {"pitch": -4, "yaw": -90, "roll": 0}}
try_capture("showcase_both", xf)
