"""Run a batch of Unreal MCP calls described by a JSON spec file."""
import base64
import json
import os
import sys

sys.path.insert(0, r"D:\gem\LinePuppyDuo.Windows\Unreal\Tools")
from ue_mcp import UnrealMcp

IMG_DIR = r"D:\gem\LinePuppyDuo.Windows\Unreal\Tools\_shots"
os.makedirs(IMG_DIR, exist_ok=True)


def main():
    spec_path = sys.argv[1]
    out_path = None
    if "--out" in sys.argv:
        out_path = sys.argv[sys.argv.index("--out") + 1]
    with open(spec_path, encoding="utf-8") as f:
        spec = json.load(f)

    client = UnrealMcp()
    client.initialize()
    results = []
    for step in spec:
        label = step.get("label") or step["tool"]
        try:
            raw = client.call("call_tool", {
                "toolset_name": step["toolset"],
                "tool_name": step["tool"],
                "arguments": step.get("args", {}),
            })
            content = raw.get("result", {}).get("content", [])
            text = ""
            saved = None
            for item in content:
                if item.get("type") == "text":
                    text += item.get("text", "")
                elif item.get("type") == "image":
                    name = (label or "image").replace(" ", "_").replace("/", "_")
                    fname = os.path.join(IMG_DIR, name + ".png")
                    with open(fname, "wb") as fh:
                        fh.write(base64.b64decode(item["data"]))
                    saved = fname
                    text += "\n[image saved: %s]" % fname
        except Exception as exc:
            text = "EXCEPTION: " + repr(exc)
            saved = None
        results.append({"label": label, "text": text, "image": saved})
        print("### " + label)
        print(text[:3000])
        print()

    if out_path:
        with open(out_path, "w", encoding="utf-8") as f:
            json.dump(results, f, indent=2, ensure_ascii=False)


if __name__ == "__main__":
    main()
