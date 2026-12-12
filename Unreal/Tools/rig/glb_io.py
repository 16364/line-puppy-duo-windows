"""Minimal glTF 2.0 (.glb) reader / writer - pure stdlib.

Reader:  Glb(path) -> .json, .bin, accessor_flat(idx), accessor_rows(idx)
Writer:  GlbBuilder() -> add_view / add_accessor / finish(path, gltf)

Only what the rigging pipeline needs: positions, normals, uvs, indices,
joints, weights, inverse bind matrices, node TRS and animation samplers.
"""
import json
import struct

FLOAT = 5126
UINT32 = 5125
UINT16 = 5123
UINT8 = 5121

_COMPONENT = {
    5120: ("b", 1), 5121: ("B", 1), 5122: ("h", 2),
    5123: ("H", 2), 5125: ("I", 4), 5126: ("f", 4),
}
_NCOMP = {"SCALAR": 1, "VEC2": 2, "VEC3": 3, "VEC4": 4, "MAT2": 4, "MAT3": 9, "MAT4": 16}


class Glb:
    def __init__(self, path):
        with open(path, "rb") as fh:
            data = fh.read()
        magic, version, length = struct.unpack_from("<III", data, 0)
        if magic != 0x46546C67:
            raise ValueError("not a glb: " + path)
        off = 12
        self.json = None
        self.bin = b""
        while off < length:
            clen, ctype = struct.unpack_from("<II", data, off)
            off += 8
            chunk = data[off:off + clen]
            off += clen
            if ctype == 0x4E4F534A:
                self.json = json.loads(chunk.decode("utf-8"))
            elif ctype == 0x004E4942:
                self.bin = chunk

    def accessor_flat(self, idx):
        acc = self.json["accessors"][idx]
        bv = self.json["bufferViews"][acc["bufferView"]]
        fmt, size = _COMPONENT[acc["componentType"]]
        n = _NCOMP[acc["type"]]
        offset = bv.get("byteOffset", 0) + acc.get("byteOffset", 0)
        stride = bv.get("byteStride") or size * n
        count = acc["count"]
        if stride == size * n:
            return struct.unpack_from("<%d%s" % (count * n, fmt), self.bin, offset)
        out = []
        for i in range(count):
            out.extend(struct.unpack_from("<%d%s" % (n, fmt), self.bin, offset + i * stride))
        return tuple(out)

    def accessor_rows(self, idx):
        acc = self.json["accessors"][idx]
        n = _NCOMP[acc["type"]]
        flat = self.accessor_flat(idx)
        if n == 1:
            return list(flat)
        return [flat[i:i + n] for i in range(0, len(flat), n)]

    def buffer_view_bytes(self, idx):
        bv = self.json["bufferViews"][idx]
        off = bv.get("byteOffset", 0)
        return self.bin[off:off + bv["byteLength"]]

    def describe(self):
        j = self.json
        out = {
            "nodes": [],
            "meshes": [],
            "materials": j.get("materials", []),
            "images": [],
            "skins": len(j.get("skins", [])),
            "animations": [a.get("name") for a in j.get("animations", [])],
            "extensionsUsed": j.get("extensionsUsed", []),
            "scenes": j.get("scenes", []),
            "bin_bytes": len(self.bin),
        }
        for i, n in enumerate(j.get("nodes", [])):
            out["nodes"].append({
                "i": i, "name": n.get("name"),
                "mesh": n.get("mesh"), "skin": n.get("skin"),
                "children": n.get("children"),
                "translation": n.get("translation"),
                "rotation": n.get("rotation"),
                "scale": n.get("scale"),
                "matrix": n.get("matrix"),
            })
        for i, m in enumerate(j.get("meshes", [])):
            prims = []
            for p in m.get("primitives", []):
                attrs = p.get("attributes", {})
                pos = j["accessors"][attrs["POSITION"]] if "POSITION" in attrs else {}
                idx_acc = j["accessors"][p["indices"]] if "indices" in p else {}
                prims.append({
                    "attributes": attrs,
                    "material": p.get("material"),
                    "mode": p.get("mode", 4),
                    "vertex_count": pos.get("count"),
                    "index_count": idx_acc.get("count"),
                    "min": pos.get("min"), "max": pos.get("max"),
                    "target_count": len(p.get("targets", [])),
                })
            out["meshes"].append({"i": i, "name": m.get("name"), "primitives": prims})
        for i, im in enumerate(j.get("images", [])):
            bv = j["bufferViews"][im["bufferView"]] if "bufferView" in im else {}
            out["images"].append({
                "i": i, "name": im.get("name"), "mime": im.get("mimeType"),
                "bytes": bv.get("byteLength"), "uri": im.get("uri"),
            })
        return out


class GlbBuilder:
    def __init__(self):
        self.chunks = []
        self.length = 0
        self.views = []
        self.accessors = []

    def add_view(self, raw, target=None):
        offset = self.length
        pad = (-len(raw)) % 4
        self.chunks.append(raw + b"\x00" * pad)
        self.length += len(raw) + pad
        view = {"buffer": 0, "byteOffset": offset, "byteLength": len(raw)}
        if target is not None:
            view["target"] = target
        self.views.append(view)
        return len(self.views) - 1

    def add_accessor(self, raw, component_type, count, type_, target=None, minmax=None):
        view = self.add_view(raw, target)
        acc = {
            "bufferView": view, "componentType": component_type,
            "count": count, "type": type_,
        }
        if minmax is not None:
            acc["min"], acc["max"] = minmax
        self.accessors.append(acc)
        return len(self.accessors) - 1

    def finish(self, path, gltf):
        bin_data = b"".join(self.chunks)
        while len(bin_data) % 4:
            bin_data += b"\x00"
        gltf = dict(gltf)
        gltf["accessors"] = self.accessors
        gltf["bufferViews"] = self.views
        gltf["buffers"] = [{"byteLength": len(bin_data)}]
        json_bytes = json.dumps(gltf, separators=(",", ":")).encode("utf-8")
        while len(json_bytes) % 4:
            json_bytes += b" "
        total = 12 + 8 + len(json_bytes) + 8 + len(bin_data)
        with open(path, "wb") as fh:
            fh.write(struct.pack("<III", 0x46546C67, 2, total))
            fh.write(struct.pack("<II", len(json_bytes), 0x4E4F534A))
            fh.write(json_bytes)
            fh.write(struct.pack("<II", len(bin_data), 0x004E4942))
            fh.write(bin_data)
        return {"path": path, "bytes": total}
