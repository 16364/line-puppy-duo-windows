"""Posing / skinning helpers shared by the preview renderer and the exporter.

A pose is a dict:
    bone name -> (rx, ry, rz)   Euler degrees in the bone's parent frame,
                                composed as  Qy(ry) * Qx(rx) * Qz(rz)
    "<bone>.pos" -> (dx, dy, dz) extra local translation, metres
    "<bone>.scale" -> (sx, sy, sz) local scale
Bones that are missing keep their bind rotation (identity) / offset / scale 1.
"""
import math

from rig_common import (
    IDENTITY, m_apply, m_from_trs, m_mul, q_axis_angle, q_mul, q_norm,
)
from rig_config import BONE_INDEX, BONE_PARENT, BONES

AX = (1.0, 0.0, 0.0)
AY = (0.0, 1.0, 0.0)
AZ = (0.0, 0.0, 1.0)


def euler_quat(rx, ry, rz):
    q = (0.0, 0.0, 0.0, 1.0)
    if ry:
        q = q_mul(q, q_axis_angle(AY, ry))
    if rx:
        q = q_mul(q, q_axis_angle(AX, rx))
    if rz:
        q = q_mul(q, q_axis_angle(AZ, rz))
    return q_norm(q)


def bind_offsets(cfg):
    """Local bind translation of every bone (joint - parent joint)."""
    j = cfg["joints"]
    out = []
    for name, parent in BONES:
        if parent is None:
            out.append(tuple(j[name]))
        else:
            a = j[name]
            b = j[parent]
            out.append((a[0] - b[0], a[1] - b[1], a[2] - b[2]))
    return out


def local_transforms(cfg, pose, offsets=None):
    """Local 3x4 matrices of every bone for a pose."""
    if offsets is None:
        offsets = bind_offsets(cfg)
    out = []
    for name, _ in BONES:
        o = offsets[BONE_INDEX[name]]
        e = pose.get(name)
        if e is None:
            q = (0.0, 0.0, 0.0, 1.0)
        else:
            q = euler_quat(e[0], e[1], e[2])
        p = pose.get(name + ".pos")
        if p is not None:
            o = (o[0] + p[0], o[1] + p[1], o[2] + p[2])
        s = pose.get(name + ".scale", (1.0, 1.0, 1.0))
        out.append(m_from_trs(o, q, s))
    return out


def world_transforms(locals_):
    world = [None] * len(locals_)
    for i in range(len(locals_)):
        p = BONE_PARENT[i]
        if p < 0:
            world[i] = locals_[i]
        else:
            world[i] = m_mul(world[p], locals_[i])
    return world


def skin_matrices(cfg, pose):
    """Per bone: world * inverse-bind, i.e. the matrix applied to bind vertices."""
    j = cfg["joints"]
    world = world_transforms(local_transforms(cfg, pose))
    out = []
    for i, (name, _) in enumerate(BONES):
        p = j[name]
        ibm = (1.0, 0.0, 0.0, -p[0], 0.0, 1.0, 0.0, -p[1], 0.0, 0.0, 1.0, -p[2])
        out.append(m_mul(world[i], ibm))
    return out, world


def skin_positions(upos, uj, uw, mats):
    """Linear blend skinning of welded bind positions."""
    out = [None] * len(upos)
    for u in range(len(upos)):
        x, y, z = upos[u]
        sx = sy = sz = 0.0
        jj = uj[u]
        ww = uw[u]
        for k in range(4):
            w = ww[k]
            if w == 0.0:
                continue
            m = mats[jj[k]]
            sx += w * (m[0] * x + m[1] * y + m[2] * z + m[3])
            sy += w * (m[4] * x + m[5] * y + m[6] * z + m[7])
            sz += w * (m[8] * x + m[9] * y + m[10] * z + m[11])
        out[u] = (sx, sy, sz)
    return out


def posed_bone_points(cfg, world):
    """(head, tail) of every bone chain in world space, for drawing."""
    j = cfg["joints"]
    pairs = [
        ("pelvis", "spine_01"), ("spine_01", "spine_02"), ("spine_02", "neck"), ("neck", "head"),
        ("head", "head_top"),
        ("upperarm_L", "lowerarm_L"), ("lowerarm_L", "hand_L"), ("hand_L", "hand_L_tip"),
        ("upperarm_R", "lowerarm_R"), ("lowerarm_R", "hand_R"), ("hand_R", "hand_R_tip"),
        ("thigh_L", "calf_L"), ("calf_L", "foot_L"), ("foot_L", "foot_L_tip"),
        ("thigh_R", "calf_R"), ("calf_R", "foot_R"), ("foot_R", "foot_R_tip"),
        ("tail_01", "tail_02"), ("tail_02", "tail_03"), ("tail_03", "tail_tip"),
        ("ear_L_01", "ear_L_02"), ("ear_L_02", "ear_L_tip"),
        ("ear_R_01", "ear_R_02"), ("ear_R_02", "ear_R_tip"),
        ("prop_L_01", "prop_L_02"), ("prop_L_02", "prop_L_tip"),
        ("prop_R_01", "prop_R_02"), ("prop_R_02", "prop_R_tip"),
    ]
    segs = []
    for a, b in pairs:
        ha = m_apply(world[BONE_INDEX[a]], j[a])
        ta = m_apply(world[BONE_INDEX[a]], j[b])
        segs.append((ha, ta))
    return segs
