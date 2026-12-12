"""Describe/compares images through the mcode-tools Matrix connector."""
import json
import os
import subprocess
import sys
import tempfile

TOOL = "connector__matrix__describe_images"
EXE = r"C:\Users\zjl\.minimax\bin\mcode-tools.cmd"


def _run(args):
    return subprocess.run([EXE] + args, capture_output=True, text=True, encoding="utf-8",
                          errors="replace", shell=True)


def _upload(path):
    out = _run(["upload_temp_url", path])
    if out.returncode != 0:
        raise RuntimeError("upload failed: " + (out.stderr or out.stdout)[:400])
    return json.loads(out.stdout)["temp_url"]


def describe(items, prompt):
    """items: list of (path, label). Returns the model's answer text."""
    infos = []
    for path, label in items:
        url = _upload(path)
        mime = "image/png" if path.lower().endswith(".png") else "image/jpeg"
        infos.append({"url": url, "mime_type": mime,
                      "prompt": prompt + ("\n[image label: " + label + "]" if label else "")})
    args = {"image_info": infos}
    fd, args_path = tempfile.mkstemp(suffix=".json")
    with os.fdopen(fd, "w", encoding="utf-8") as fh:
        json.dump(args, fh)
    try:
        out = _run(["connector", "call", TOOL, "--args-file", args_path])
    finally:
        os.remove(args_path)
    if out.returncode != 0:
        return "ERROR: " + (out.stderr or out.stdout)[:900]
    try:
        data = json.loads(out.stdout)
    except Exception:
        return out.stdout[:6000]
    return json.dumps(data, ensure_ascii=False, indent=1)[:9000]


if __name__ == "__main__":
    paths = sys.argv[1:-1]
    prompt = sys.argv[-1]
    print(describe([(p, os.path.basename(p)) for p in paths], prompt))
