"""Build the OBJ assets for both Line Puppy Duo characters."""
import math
import os
import sys
import time

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))

import obj as objw
import puppies as P
import sdf

OUT = P.OUT_DIR

WHITE_BODY = (0.96, 0.95, 0.93, 1.0)
TAN_BODY = (0.88, 0.69, 0.47, 1.0)
BLACK = (0.045, 0.045, 0.048, 1.0)
PINK = (0.95, 0.55, 0.63, 1.0)
YELLOW = (0.98, 0.82, 0.33, 1.0)
GREEN = (0.36, 0.63, 0.31, 1.0)

MATERIALS = {
    "White": {"base_color": WHITE_BODY, "roughness": 0.62, "metallic": 0.0},
    "Tan": {"base_color": TAN_BODY, "roughness": 0.60, "metallic": 0.0},
    "Black": {"base_color": BLACK, "roughness": 0.33, "metallic": 0.0},
    "Pink": {"base_color": PINK, "roughness": 0.42, "metallic": 0.0},
    "Yellow": {"base_color": YELLOW, "roughness": 0.48, "metallic": 0.0},
    "Green": {"base_color": GREEN, "roughness": 0.52, "metallic": 0.0},
}


def mesh(field, bbox, cell):
    pos, nrm, idx = sdf.marching_tets(field, bbox, cell)
    return {"positions": pos, "normals": nrm, "indices": idx}


def box_of(points, pad):
    xs = [p[0] for p in points]
    ys = [p[1] for p in points]
    zs = [p[2] for p in points]
    return (min(xs) - pad, min(ys) - pad, min(zs) - pad,
            max(xs) + pad, max(ys) + pad, max(zs) + pad)


def face_parts(field, eye_x, eye_z, eye_r, nose_z, nose_r, nose_zr,
               mouth_z, mouth_r, tongue_z, tongue_r, style="open", cell=0.32):
    """Eyes, nose and mouth assembly placed on the body surface.

    style "open": wide dark open mouth with a tongue (white puppy).
    style "w":    a w-shaped lip line over a recessed dark cavity (tan puppy).
    """
    parts = []

    anchors = []
    for sx in (-1, 1):
        p, n = P.place(field, sx * eye_x, eye_z, 0.25)
        anchors.append(p)
    eye_field = sdf.Field([sdf.sphere(p, eye_r) for p in anchors])
    parts.append(mesh(eye_field, box_of(anchors, eye_r + 1.0), cell))
    parts[-1]["name"] = "Eyes"

    p, n = P.place(field, 0.0, nose_z, nose_r * 0.45)
    nose_field = sdf.Field([sdf.ellipsoid(p, (nose_r, nose_r * 0.85, nose_zr))])
    parts.append(mesh(nose_field, box_of([p], nose_r + 1.0), cell))
    parts[-1]["name"] = "Nose"

    if style == "w":
        pts = []
        for x, z in P.resample(P.smile_points(), 0.9):
            pp, nn = P.place(field, x, z, 0.45)
            pts.append(pp)
        segments = [sdf.capsule(pts[i], pts[i + 1], 0.5, k=0.8)
                    for i in range(len(pts) - 1)]
        lip = sdf.Field(segments)
        parts.append(mesh(lip, box_of(pts, 1.8), cell))
        parts[-1]["name"] = "Smile"

        p, n = P.place(field, 0.0, tongue_z, 0.9)
        tongue = sdf.Field([sdf.ellipsoid(p, (tongue_r, 0.95, tongue_r * 0.62))])
        parts.append(mesh(tongue, box_of([p], tongue_r + 1.5), cell))
        parts[-1]["name"] = "Tongue"
    else:
        p, n = P.place(field, 0.0, mouth_z, 0.2)
        cavity = sdf.Field([sdf.ellipsoid(p, (mouth_r, 1.15, mouth_r * 0.52))])
        parts.append(mesh(cavity, box_of([p], mouth_r + 1.5), cell))
        parts[-1]["name"] = "Mouth"

        p, n = P.place(field, 0.0, tongue_z, 1.15)
        tongue = sdf.Field([sdf.ellipsoid(p, (tongue_r, 0.95, tongue_r * 0.66))])
        parts.append(mesh(tongue, box_of([p], tongue_r + 1.5), cell))
        parts[-1]["name"] = "Tongue"

    return parts


def build_white():
    field = P.white_body_field()
    body = mesh(field, (-23.0, -21.0, -4.0, 25.0, 15.0, 61.0), 0.62)
    body["name"] = "Body"
    body["material"] = "White"

    parts = [body]
    for part in face_parts(field, 6.3, 43.2, 1.55, 38.2, 2.6, 2.0,
                           31.6, 5.0, 30.3, 2.8, style="open"):
        part["material"] = "Pink" if part["name"] == "Tongue" else "Black"
        parts.append(part)
    return parts, field


def build_white_flower():
    petals = P.flower_petals_field()
    centre = (21.8, 0.8, 55.8)
    shifted = sdf.Field([sdf.sphere((centre[0] + pr.c[0], centre[1] + pr.c[1],
                                     centre[2] + pr.c[2]), pr.r, pr.k)
                         for pr in petals.prims])
    head = mesh(shifted, (centre[0] - 9.0, centre[1] - 5.0, centre[2] - 9.0,
                          centre[0] + 9.0, centre[1] + 5.0, centre[2] + 9.0), 0.36)
    head["name"] = "Petals"
    head["material"] = "Yellow"

    stem = mesh(P.flower_stem_field(),
                (11.0, -3.0, 37.0, 25.0, 3.5, 55.5), 0.40)
    stem["name"] = "Stem"
    stem["material"] = "Green"
    return [head, stem]


def build_tan():
    field = P.tan_body_field()
    body = mesh(field, (-24.0, -20.0, -4.0, 26.0, 15.0, 61.0), 0.62)
    body["name"] = "Body"
    body["material"] = "Tan"
    parts = [body]

    for part in face_parts(field, 6.3, 43.0, 1.55, 37.6, 2.7, 2.1,
                           32.6, 5.2, 31.3, 2.9, style="w"):
        part["material"] = "Pink" if part["name"] == "Tongue" else "Black"
        parts.append(part)

    collar = mesh(P.collar_field(),
                  (-18.0, -16.0, 22.0, 18.0, 15.0, 32.0), 0.40)
    collar["name"] = "Collar"
    collar["material"] = "Pink"
    parts.append(collar)

    heart = P.heart_field()
    for sx, tag in ((1, "HeartL"), (-1, "HeartR")):
        cx = sx * 22.2
        shifted = sdf.Field([sdf.ellipsoid((cx + pr.c[0] * 1.25, -1.5 + pr.c[1], 37.2 + pr.c[2] * 1.25),
                                           (pr.r2[0] * 1.25, pr.r2[1] * 1.25, pr.r2[2] * 1.25), pr.k)
                             for pr in heart.prims])
        hm = mesh(shifted, (cx - 9.5, -6.4, 31.0, cx + 9.5, 8.6, 43.6), 0.30)
        hm["name"] = tag
        hm["material"] = "Pink"
        parts.append(hm)
    return parts, field


def write_character(name, parts):
    used = []
    for part in parts:
        if part["material"] not in used:
            used.append(part["material"])
    materials = [{"name": m, **MATERIALS[m]} for m in used]
    for part in parts:
        part["material"] = used.index(part["material"])
    path = os.path.join(OUT, name + ".obj")
    stats = objw.write_obj(path, parts, materials)
    stats["parts"] = [(p["name"], len(p["positions"]), len(p["indices"]) // 3) for p in parts]
    stats["materials"] = used
    return stats


def main():
    os.makedirs(OUT, exist_ok=True)
    t0 = time.time()
    parts, _ = build_white()
    print("white:", write_character("SM_WhitePuppy", parts))
    parts = build_white_flower()
    print("flower:", write_character("SM_WhitePuppy_Flower", parts))
    parts, _ = build_tan()
    print("tan:", write_character("SM_TanPuppy", parts))
    print("total %.1fs" % (time.time() - t0))


if __name__ == "__main__":
    main()
