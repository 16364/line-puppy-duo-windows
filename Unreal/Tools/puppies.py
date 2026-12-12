"""Character shapes for the Line Puppy Duo, expressed as smooth SDF unions.

Coordinate frame: +X is the character's left (viewer's right), -Y is the front
(the direction the face looks), +Z is up. 1 unit = 1 cm.

White puppy : cream blob holding a four-petal yellow flower.
Tan puppy   : caramel puppy with pink collar, heart mittens, one leg lifted.
"""
import math
import os

import sdf

OUT_DIR = os.path.join(os.path.dirname(os.path.abspath(__file__)), "_out")


def surface_hit(field, origin, direction, step=0.25, max_dist=90.0):
    """First crossing of the surface along a ray (fixed step + bisection)."""
    ox, oy, oz = origin
    dx, dy, dz = direction
    prev_t = 0.0
    prev_v = field(ox, oy, oz)
    t = step
    while t < max_dist:
        v = field(ox + dx * t, oy + dy * t, oz + dz * t)
        if (v < 0.0) != (prev_v < 0.0):
            lo, hi = prev_t, t
            vlo = prev_v
            for _ in range(24):
                mid = (lo + hi) * 0.5
                vm = field(ox + dx * mid, oy + dy * mid, oz + dz * mid)
                if (vm < 0.0) == (vlo < 0.0):
                    lo = mid
                    vlo = vm
                else:
                    hi = mid
            p = (ox + dx * hi, oy + dy * hi, oz + dz * hi)
            n = field.gradient(p[0], p[1], p[2], 0.4)
            return p, n
        prev_t = t
        prev_v = v
        t += step
    return None


def face_anchor(field, x, z, front=-32.0):
    return surface_hit(field, (x, front, z), (0.0, 1.0, 0.0))


def place(field, x, z, offset, front=-32.0):
    hit = face_anchor(field, x, z, front)
    if hit is None:
        return None
    p, n = hit
    return (p[0] + n[0] * offset, p[1] + n[1] * offset, p[2] + n[2] * offset), n


def smile_points():
    """A wide w-shaped smile curve in face coordinates (x, z)."""
    return [
        (-5.6, 35.8), (-3.6, 34.3), (-1.6, 35.6), (0.0, 34.4),
        (1.6, 35.6), (3.6, 34.3), (5.6, 35.8),
    ]


def resample(points, step=0.8):
    """Densify a polyline so a chain of spheres reads as a continuous tube."""
    out = []
    for i in range(len(points) - 1):
        x0, z0 = points[i]
        x1, z1 = points[i + 1]
        span = math.hypot(x1 - x0, z1 - z0)
        n = max(1, int(span / step))
        for k in range(n):
            t = k / float(n)
            out.append((x0 + (x1 - x0) * t, z0 + (z1 - z0) * t))
    out.append(points[-1])
    return out


def white_body_field():
    """Cream puppy: round head fused to a pear body, one arm up holding a flower."""
    return sdf.Field([
        sdf.ellipsoid((0.0, 0.0, 21.5), (13.5, 11.5, 14.0), k=6.0),    # torso
        sdf.ellipsoid((0.0, -1.5, 40.0), (16.5, 14.5, 14.0), k=7.0),   # head
        sdf.sphere((13.2, 1.4, 47.6), 6.6, k=2.8),                     # ear L
        sdf.sphere((-13.2, 1.4, 47.6), 6.6, k=2.8),                    # ear R
        sdf.capsule((10.4, 0.0, 27.0), (16.8, 1.5, 38.4), 4.3, k=3.5),  # raised arm L
        sdf.capsule((-11.4, 0.0, 26.0), (-15.0, 1.0, 13.8), 4.3, k=4.5),  # arm R
        sdf.ellipsoid((7.0, 0.0, 7.0), (6.2, 7.0, 8.2), k=2.5),        # leg L
        sdf.ellipsoid((-7.0, 0.0, 7.0), (6.2, 7.0, 8.2), k=2.5),       # leg R
        sdf.ellipsoid((0.0, 0.0, 11.0), (4.6, 6.2, 5.2), k=3.0),        # crotch fill
        sdf.sphere((-10.0, 7.0, 16.0), 3.0, k=3.0),                    # tail curl
        sdf.sphere((-13.6, 8.0, 14.0), 2.7, k=3.0),
        sdf.sphere((-16.0, 7.4, 11.0), 2.4, k=3.0),
        sdf.sphere((-16.4, 6.0, 8.0), 2.0, k=3.0),
    ])


def tan_body_field():
    """Caramel puppy: round head, both arms up, pink collar, one leg lifted."""
    return sdf.Field([
        sdf.ellipsoid((0.0, 0.0, 20.0), (14.5, 12.0, 15.5), k=6.0),   # torso
        sdf.sphere((0.0, -1.0, 39.5), 16.0, k=7.0),                    # head
        sdf.sphere((13.0, 3.2, 50.0), 6.6, k=2.8),                     # ear L
        sdf.sphere((-13.0, 3.2, 50.0), 6.6, k=2.8),                    # ear R
        sdf.capsule((10.0, 0.0, 24.0), (17.0, 0.6, 32.6), 4.0, k=3.2),  # arm L
        sdf.capsule((-10.0, 0.0, 24.0), (-17.0, 0.6, 32.6), 4.0, k=3.2),  # arm R
        sdf.ellipsoid((8.6, 0.0, 6.2), (6.0, 7.0, 8.0), k=2.5),         # leg L (planted)
        sdf.ellipsoid((-9.2, -3.0, 12.0), (5.6, 6.8, 6.4), k=3.0),      # leg R (lifted)
        sdf.ellipsoid((0.0, 0.0, 11.0), (4.6, 6.2, 5.2), k=3.0),        # crotch fill
        sdf.sphere((13.6, 7.4, 12.6), 3.4, k=3.0),                     # tail lobe
        sdf.sphere((10.8, 8.0, 14.6), 2.8, k=3.0),                     # tail lobe
    ])


def collar_field():
    """Pink collar ring hugging the elliptical cross-section of the neck."""
    prims = []
    n = 40
    for i in range(n):
        a = 2.0 * math.pi * i / n
        prims.append(sdf.sphere((14.0 * math.cos(a), -0.4 + 12.2 * math.sin(a), 29.4), 1.95, k=1.6))
    return sdf.Field(prims)


def flower_petals_field():
    """Four round petals in a cross arrangement plus a domed centre."""
    prims = [sdf.sphere((0.0, 0.0, 0.0), 2.4, k=1.6)]
    for i in range(4):
        a = math.pi * 0.5 + i * math.pi * 0.5
        prims.append(sdf.sphere((3.4 * math.cos(a), 0.0, 3.4 * math.sin(a)), 3.1, k=1.6))
    return sdf.Field(prims)


def heart_field():
    """Chunky rounded heart used as a mitten (flat in Y so it faces forward)."""
    return sdf.Field([
        sdf.ellipsoid((-1.95, 0.0, 1.05), (2.85, 1.5, 2.7), k=1.4),
        sdf.ellipsoid((1.95, 0.0, 1.05), (2.85, 1.5, 2.7), k=1.4),
        sdf.ellipsoid((0.0, 0.0, -0.55), (3.1, 1.55, 2.7), k=1.4),
        sdf.ellipsoid((0.0, 0.0, -1.9), (2.25, 1.2, 1.95), k=1.4),
        sdf.ellipsoid((0.0, 0.0, -3.2), (1.15, 0.7, 1.05), k=1.4),
        sdf.ellipsoid((0.0, 0.0, -4.0), (0.5, 0.3, 0.45), k=1.4),
    ])


def flower_stem_field():
    """Curved green stem with two leaves, in world space (paw -> flower head)."""
    return sdf.Field([
        sdf.capsule((16.9, 1.6, 38.6), (19.6, 1.3, 46.4), 0.78, k=1.2),
        sdf.capsule((19.6, 1.3, 46.4), (21.5, 1.1, 52.6), 0.72, k=1.2),
        sdf.ellipsoid((17.4, -1.3, 43.4), (2.9, 0.85, 1.6), k=1.0),
        sdf.ellipsoid((21.6, -0.9, 50.0), (2.6, 0.75, 1.45), k=1.0),
    ])
