"""Verification screenshots of the rigged puppies in L_Showcase.

    python ue_verify.py <out_dir> <camera: wide|close> <frame> [<frame> ...]

Frames are 30 fps display frames of LS_Puppies3D_Showcase (see ue_setup.showcase).
"""
import base64
import json
import os
import sys

sys.path.insert(0, r"D:\gem\LinePuppyDuo.Windows\Unreal\Tools\rig")
from ue_setup import ROOT, SEQ, Ue

CAMERAS = {
    "wide": ({"x": 0, "y": 560, "z": 80}, {"pitch": -7, "yaw": -90, "roll": 0}),
    "close": ({"x": 0, "y": 300, "z": 52}, {"pitch": -5, "yaw": -90, "roll": 0}),
    "tan": ({"x": 110, "y": 230, "z": 50}, {"pitch": -5, "yaw": -90, "roll": 0}),
    "white": ({"x": -110, "y": 230, "z": 45}, {"pitch": -5, "yaw": -90, "roll": 0}),
}


def capture(ue, path, location, rotation):
    raw = ue.c.call("call_tool", {
        "toolset_name": "EditorToolset.EditorAppToolset", "tool_name": "CaptureViewport",
        "arguments": {
            "captureTransform": {"location": location, "rotation": rotation},
            "annotations": {"gridSpacing": 0, "gridExtent": 0, "gridHeight": 0,
                            "maxLabelDistance": 0, "classFilter": None, "maxLabels": 0},
            "bShowUI": False,
        }})
    content = raw.get("result", {}).get("content", [])
    for item in content:
        data = item.get("data") if item.get("type") == "image" else None
        if data is None and item.get("type") == "text":
            try:
                rv = json.loads(item.get("text", "")).get("returnValue", {})
                data = (rv.get("image") or {}).get("data")
            except ValueError:
                data = None
        if data:
            with open(path, "wb") as fh:
                fh.write(base64.b64decode(data))
            return os.path.getsize(path)
    raise RuntimeError("no image: " + json.dumps(raw, ensure_ascii=False)[:500])


def main():
    out_dir, cam = sys.argv[1], sys.argv[2]
    frames = [int(f) for f in sys.argv[3:]]
    os.makedirs(out_dir, exist_ok=True)
    ue = Ue()
    ue.call(SEQ, "open_sequence", {"sequence": {"refPath": ROOT + "/Sequences/LS_Puppies3D_Showcase.LS_Puppies3D_Showcase"}})
    loc, rot = CAMERAS[cam]
    for f in frames:
        ue.call(SEQ, "set_playhead_frame", {"frame": f})
        ue.call(SEQ, "force_evaluate", {})
        path = os.path.join(out_dir, "ue_%s_%04d.png" % (cam, f))
        print(path, capture(ue, path, loc, rot), "bytes")
    ue.call(SEQ, "close_sequence", {})


if __name__ == "__main__":
    main()
