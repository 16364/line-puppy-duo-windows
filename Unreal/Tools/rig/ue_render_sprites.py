"""Renders the desktop-pet sprite sheets from the sprite studio level.

    python ue_render_sprites.py <tan|white> <State>     # one sheet
    python ue_render_sprites.py all                     # everything

Every frame is captured twice - once against a blue and once against a black
backdrop - and SpriteBaker turns the pair into a transparent sprite; the
frames of a state end up in one horizontal sheet.
"""
import base64
import json
import os
import struct
import subprocess
import sys
import time

HERE = r"D:\gem\LinePuppyDuo.Windows\Unreal\Tools\rig"
sys.path.insert(0, HERE)
from rig_anims import ANIMS, ORDER

from ue_setup import ACT, AST, ROOT, SC, SEQ, Ue

OUT_ASSETS = r"D:\gem\LinePuppyDuo.Windows\src\LinePuppyDuo.Rendering\Assets\3d"
CAPTURE_DIR = os.path.join(HERE, "_captures")
JOB_FILE = os.path.join(HERE, "_bake_job.json")

# framing of the sprite sheet (pixels)
SPRITE_SIZE = 192
CHAR_HEIGHT_PX = 144
GROUND_PX = 8

# camera and characters
CAMERA = {"x": 0, "y": 240, "z": 56}
CAM_ROT = {"pitch": 0, "yaw": -90, "roll": 0}
CHAR_HEIGHT_M = {"tan": 0.928, "white": 0.812}
CHAR_ACTOR = {"tan": "SpriteTan", "white": "SpriteWhite"}
OTHER_ACTOR = {"tan": "SpriteWhite", "white": "SpriteTan"}
BACKDROP = {"blue": "BackdropBlue", "black": "BackdropBlack"}
BACKDROP_SPOT = {"x": 0, "y": 0, "z": 60}
BACKDROP_AWAY = {"x": 0, "y": 0, "z": -4000}

FPS = 30


def layout():
    """Start frame of every state inside the level sequence (30 fps frames)."""
    out = {}
    cursor = 0
    for state in ORDER:
        length = int(round(ANIMS[state]["loop"] * ANIMS[state]["loops"] * FPS))
        out[state] = (cursor, cursor + length)
        cursor += length + 15
    return out


def png_size(data):
    return struct.unpack(">II", data[16:24])


class Shooter:
    def __init__(self):
        self.ue = Ue()
        self.fov = None

    def capture(self, path):
        raw = self.ue.c.call("call_tool", {
            "toolset_name": "EditorToolset.EditorAppToolset", "tool_name": "CaptureViewport",
            "arguments": {
                "captureTransform": {"location": CAMERA, "rotation": CAM_ROT},
                "annotations": {"gridSpacing": 0, "gridExtent": 0, "gridHeight": 0,
                                "maxLabelDistance": 0, "classFilter": None, "maxLabels": 0},
                "bShowUI": False}})
        content = raw.get("result", {}).get("content", [])
        data = None
        meta = {}
        for item in content:
            if item.get("type") == "image":
                data = item["data"]
            elif item.get("type") == "text":
                try:
                    rv = json.loads(item.get("text", "")).get("returnValue", {})
                    meta = rv
                    if not data:
                        data = (rv.get("image") or {}).get("data")
                except ValueError:
                    pass
        if not data:
            raise RuntimeError("no image: " + json.dumps(raw, ensure_ascii=False)[:400])
        blob = base64.b64decode(data)
        with open(path, "wb") as fh:
            fh.write(blob)
        if self.fov is None:
            self.fov = float(meta.get("cameraFOV", 90.0))
        return png_size(blob)

    def move_backdrop(self, which, visible):
        actor = self.ue.find(BACKDROP[which])
        if not actor:
            raise RuntimeError("backdrop %s not found" % which)
        spot = BACKDROP_SPOT if visible else BACKDROP_AWAY
        # the whole transform has to be sent: the tool resets the fields that
        # are missing, and a reset scale would shrink the backdrop sphere
        self.ue.call(ACT, "set_actor_transform", {
            "actor": actor[0], "worldspace": True,
            "xform": {"location": {"x": spot["x"], "y": spot["y"], "z": spot["z"]},
                      "rotation": {"pitch": 0, "yaw": 0, "roll": 0},
                      "scale": {"x": 60, "y": 60, "z": 60}}})


def crop_for(size, char):
    """Crop rectangle in capture pixels for the sprite frame."""
    width, height = size
    fov = shooter.fov
    vfov = 2.0 * __import__("math").atan(__import__("math").tan(fov * 0.5 * __import__("math").pi / 180.0) * height / width)
    px_per_m = height / (2.0 * 1.95 * __import__("math").tan(vfov * 0.5))
    sprite_px_per_m = CHAR_HEIGHT_PX / CHAR_HEIGHT_M[char]
    k = px_per_m / sprite_px_per_m
    side = int(round(SPRITE_SIZE * k))
    feet_y = height * 0.5 + 0.56 * px_per_m
    bottom = int(round(feet_y + GROUND_PX * k))
    left = int(round(width * 0.5 - side * 0.5))
    top = bottom - side
    return [left, top, side, side]


def place_characters(shooter, char):
    """Puts the puppy that is rendered into the frame and parks the other one."""
    for name, visible in ((CHAR_ACTOR[char], True), (OTHER_ACTOR[char], False)):
        found = shooter.ue.find(name)
        if not found:
            raise RuntimeError("actor %s not found" % name)
        shooter.ue.call(ACT, "set_actor_transform", {
            "actor": found[0], "worldspace": True,
            "xform": {"location": {"x": 0, "y": 0, "z": 0 if visible else -4000},
                      "rotation": {"pitch": 0, "yaw": 0, "roll": 0},
                      "scale": {"x": 1, "y": 1, "z": 1}}})


shooter = None


def render_state(char, state):
    """Renders one state sheet; retries a couple of times when the editor
    window is resized or the backdrop swap did not make it into the frame."""
    for attempt in range(3):
        try:
            return capture_state(char, state)
        except Exception as exc:
            print("attempt %d of %s %s failed: %s" % (attempt + 1, char, state, exc))
            time.sleep(2)
    print("!! giving up on %s %s" % (char, state))
    return False


def capture_state(char, state):
    global shooter
    anim = ANIMS[state]
    frames = anim["frames"]
    limit = int(os.environ.get("SPRITE_FRAMES", "0"))
    if limit:
        frames = min(frames, limit)
    loop = anim["loop"]
    start = layout()[state][0]
    os.makedirs(CAPTURE_DIR, exist_ok=True)
    pairs = []
    size = None
    for backdrop in ("blue", "black"):
        # only one backdrop may stand in the frame - two planes at the same
        # spot fight for the depth buffer and the matte breaks
        other = "black" if backdrop == "blue" else "blue"
        shooter.move_backdrop(other, False)
        shooter.move_backdrop(backdrop, True)
        for i in range(frames):
            t = loop * i / frames
            seq_frame = start + int(round(t * FPS))
            if i % 8 == 0:
                if shooter.ue.call("EditorToolset.EditorAppToolset", "IsPIERunning", {}):
                    raise RuntimeError("the editor is in play mode - the captures would be wrong")
            shooter.ue.call(SEQ, "set_playhead_frame", {"frame": seq_frame})
            shooter.ue.call(SEQ, "force_evaluate", {})
            path = os.path.join(CAPTURE_DIR, "%s_%s_%02d_%s.png" % (char, state, i, backdrop))
            size = shooter.capture(path)
            if backdrop == "blue":
                pairs.append({"blue": path, "black": os.path.join(
                    CAPTURE_DIR, "%s_%s_%02d_black.png" % (char, state, i))})
    out = os.path.join(OUT_ASSETS, "%s_%s.png" % (char, state))
    job = {"pairs": pairs, "size": SPRITE_SIZE, "out": out,
           "char_height_m": CHAR_HEIGHT_M[char],
           "char_height_px": CHAR_HEIGHT_PX, "ground_px": GROUND_PX}
    # every state of a character shares the crop of the first one, so the
    # sheets line up with each other
    job["crop_file"] = os.path.join(HERE, "_crop_%s.txt" % char)
    if state != ORDER[0] and os.path.exists(job["crop_file"]):
        with open(job["crop_file"], encoding="utf-8-sig") as fh:
            job["crop"] = [int(v) for v in fh.read().strip().split(",")]
    with open(JOB_FILE, "w", encoding="utf-8") as fh:
        json.dump(job, fh)
    try:
        subprocess.run(["powershell.exe", "-NoProfile", "-ExecutionPolicy", "Bypass",
                        "-File", os.path.join(HERE, "bake_sprites.ps1"), "-Job", JOB_FILE],
                       check=True)
    except subprocess.CalledProcessError as exc:
        print("bake failed:", exc)
        raise
    print("%s %s -> %s (%d frames, capture %dx%d)" % (
        char, state, out, frames, size[0], size[1]))
    return True


def main():
    global shooter
    shooter = Shooter()
    # the sprites are rendered in the studio level; a level with unsaved
    # changes cannot be loaded, so everything is saved first
    shooter.ue.call(AST, "save_assets", {"asset_paths": []})
    shooter.ue.call(SC, "load_level", {"level_path": ROOT + "/Maps/L_SpriteStudio"})
    shooter.ue.call(SEQ, "open_sequence", {
        "sequence": {"refPath": ROOT + "/Sequences/LS_SpriteStudio.LS_SpriteStudio"}})
    args = sys.argv[1:]
    failed = []
    if args and args[0] == "all":
        for char in ("tan", "white"):
            place_characters(shooter, char)
            for state in ORDER:
                if not render_state(char, state):
                    failed.append("%s %s" % (char, state))
    else:
        char, state = args[0], args[1]
        place_characters(shooter, char)
        if not render_state(char, state):
            failed.append("%s %s" % (char, state))
    if failed:
        print("!! failed states: " + ", ".join(failed))
    else:
        print("!! every sheet was rendered")
    shooter.ue.call(SEQ, "close_sequence", {})


if __name__ == "__main__":
    main()
