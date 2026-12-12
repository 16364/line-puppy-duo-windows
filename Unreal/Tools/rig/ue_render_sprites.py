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


_ACTOR_REFS = {}


def find_actor(shooter, label):
    """Resolves an actor label to its path - once, then cached."""
    if label not in _ACTOR_REFS:
        found = shooter.ue.find(label)
        if not found:
            raise RuntimeError("actor %s not found" % label)
        first = found[0]
        _ACTOR_REFS[label] = first["refPath"] if isinstance(first, dict) else first
    return _ACTOR_REFS[label]


def place_characters(shooter, char):
    """Puts the puppy that is rendered into the frame and parks the other one."""
    for name, visible in ((CHAR_ACTOR[char], True), (OTHER_ACTOR[char], False)):
        actor = find_actor(shooter, name)
        shooter.ue.call(ACT, "set_actor_transform", {
            "actor": actor, "worldspace": True,
            "xform": {"location": {"x": 0, "y": 0, "z": 0 if visible else -4000},
                      "rotation": {"pitch": 0, "yaw": 0, "roll": 0},
                      "scale": {"x": 1, "y": 1, "z": 1}}})


def park_other(shooter, char):
    """Parks the puppy that must not be in the frame.

    The level sequence drives the transform of *both* puppies, so a parking
    that happens before the evaluate is undone by it: the parked puppy pops
    back into the shot and the sheet ends up with two dogs in it - the one in
    front and the one behind it. That is how the white sheets ended up
    showing the tan puppy, with the white one peeking out behind it.

    Parking therefore has to happen *after* the evaluate and right before the
    capture. The lookup is cached, so the extra round trip per frame costs
    nothing but the transform update itself.
    """
    actor = find_actor(shooter, OTHER_ACTOR[char])
    shooter.ue.call(ACT, "set_actor_transform", {
        "actor": actor, "worldspace": True,
        "xform": {"location": {"x": 0, "y": 0, "z": -4000},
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
    blue_sizes = []
    black_sizes = []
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
            # The evaluate puts the parked puppy back into the shot, so it has
            # to be parked again before the frame is captured.
            park_other(shooter, char)
            path = os.path.join(CAPTURE_DIR, "%s_%s_%02d_%s.png" % (char, state, i, backdrop))
            size = shooter.capture(path)
            if backdrop == "blue":
                blue_sizes.append(size)
                pairs.append({"blue": path, "black": os.path.join(
                    CAPTURE_DIR, "%s_%s_%02d_black.png" % (char, state, i))})
            else:
                black_sizes.append(size)
    # the blue and the black shot of a frame have to have the same size -
    # the matte subtracts them from each other
    if blue_sizes != black_sizes:
        raise RuntimeError(
            "the viewport changed its size during the capture: %s vs %s" % (
                blue_sizes[0] if blue_sizes else None,
                black_sizes[0] if black_sizes else None))

    out = os.path.join(OUT_ASSETS, "%s_%s.png" % (char, state))
    job = {"pairs": pairs, "size": SPRITE_SIZE, "out": out,
           "char_height_m": CHAR_HEIGHT_M[char],
           "char_height_px": CHAR_HEIGHT_PX, "ground_px": GROUND_PX}
    # every state of a character shares the crop of the first one, so the
    # sheets line up with each other
    job["crop_file"] = os.path.join(HERE, "_crop_%s.txt" % char)
    # The crop belongs to the capture size. A viewport that changed its size
    # (the editor window was resized, a panel opened) shifts the framing, and
    # a crop that was calibrated for the old size no longer fits into the
    # images - the bake dies with "index outside the bounds". So the crop is
    # only reused when the capture still has the size it was calibrated for;
    # otherwise the baker calibrates a fresh one.
    size_file = job["crop_file"] + ".size"
    if state != ORDER[0] and os.path.exists(job["crop_file"]) and os.path.exists(size_file):
        with open(size_file, encoding="utf-8") as fh:
            calibrated_for = fh.read().strip()
        if calibrated_for == "%dx%d" % (blue_sizes[0][0], blue_sizes[0][1]):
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
    # remember the size the crop was calibrated for, so the next state can
    # tell whether it may reuse it
    with open(size_file, "w", encoding="utf-8") as fh:
        fh.write("%dx%d" % (blue_sizes[0][0], blue_sizes[0][1]))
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
    elif len(args) == 1:
        # every state of one character - the full run does not fit into a
        # single time budget
        char = args[0]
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
