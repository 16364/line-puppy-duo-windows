import json
import os
import sys
import traceback

import unreal

JOB_FILE = r"D:\gem\LinePuppyDuo.Windows\Unreal\Tools\import_glb_job.json"


def load_job():
    if len(sys.argv) >= 4:
        return {
            "source_file": sys.argv[1],
            "content_path": sys.argv[2],
            "report_path": sys.argv[3],
        }
    with open(JOB_FILE, "r", encoding="utf-8") as fh:
        return json.load(fh)


job = load_job()
SRC = job["source_file"]
DEST = job["content_path"]
REPORT = job["report_path"]

report = {
    "src": SRC,
    "dest": DEST,
    "ok": False,
    "import_return": None,
    "imported": [],
    "registry": [],
    "mesh": None,
    "materials": [],
    "textures": [],
    "saved": None,
    "errors": [],
}


def log(msg):
    print("[GLB_IMPORT] " + str(msg))


def safe(label, fn):
    try:
        return fn()
    except Exception as exc:
        report["errors"].append(label + ": " + repr(exc))
        return None


def describe(obj):
    try:
        return {"path": obj.get_path_name(), "class": obj.get_class().get_name()}
    except Exception:
        return {"path": str(obj), "class": "?"}


def load_asset_safe(pkg):
    leaf = pkg.split("/")[-1]
    obj_path = pkg + "." + leaf
    for fn in (
        lambda: unreal.EditorAssetLibrary.load_asset(pkg),
        lambda: unreal.load_object(None, obj_path),
        lambda: unreal.find_object(None, obj_path),
    ):
        try:
            obj = fn()
            if obj:
                return obj
        except Exception:
            pass
    return None


def inspect(obj):
    if isinstance(obj, unreal.StaticMesh):
        info = describe(obj)
        bounds = safe("bounds", lambda: obj.get_bounds())
        if bounds is not None:
            info["origin"] = [bounds.origin.x, bounds.origin.y, bounds.origin.z]
            info["box_extent"] = [bounds.box_extent.x, bounds.box_extent.y, bounds.box_extent.z]
        slots = []
        for sm in safe("static_materials", lambda: obj.static_materials) or []:
            mat = safe("slot_material", lambda: sm.material_interface)
            slots.append({
                "slot": str(safe("slot_name", lambda: sm.material_slot_name)),
                "material": mat.get_path_name() if mat else None,
            })
        info["slots"] = slots
        info["num_lods"] = safe("lod_count", lambda: obj.get_num_lods())
        info["nanite"] = safe("nanite", lambda: obj.get_editor_property("nanite_settings").enabled)
        report["mesh"] = info
    elif isinstance(obj, unreal.Texture2D):
        info = describe(obj)
        info["size"] = [
            safe("size_x", lambda: obj.blueprint_get_size_x()),
            safe("size_y", lambda: obj.blueprint_get_size_y()),
        ]
        info["srgb"] = safe("srgb", lambda: obj.get_editor_property("srgb"))
        report["textures"].append(info)
    elif isinstance(obj, unreal.MaterialInstanceConstant):
        info = describe(obj)
        parent = safe("parent", lambda: obj.get_editor_property("parent"))
        info["parent"] = parent.get_path_name() if parent else None
        tex_params = safe("texture_parameter_values", lambda: obj.get_editor_property("texture_parameter_values")) or []
        params_out = []
        for p in tex_params:
            val = safe("tex_value", lambda: p.parameter_value)
            params_out.append({
                "name": str(safe("tex_name", lambda: p.parameter_info.name)),
                "texture": val.get_path_name() if val else None,
            })
        info["texture_parameters"] = params_out
        report["materials"].append(info)
    elif isinstance(obj, unreal.MaterialInterface):
        report["materials"].append(describe(obj))


def main():
    if not os.path.isfile(SRC):
        raise RuntimeError("source file not found: " + SRC)

    manager = unreal.InterchangeManager.get_interchange_manager_scripted()
    source = unreal.InterchangeManager.create_source_data(SRC)
    params = unreal.ImportAssetParameters()
    params.is_automated = True
    params.replace_existing = True

    log("importing " + SRC + " -> " + DEST)
    res = manager.import_asset(DEST, source, params)
    if isinstance(res, tuple):
        ok = bool(res[0])
        imported = list(res[1]) if len(res) > 1 else []
    else:
        ok = bool(res)
        imported = []
    report["import_return"] = ok
    report["imported"] = [describe(o) for o in imported]
    log("import returned " + str(ok) + " with " + str(len(imported)) + " objects")

    for obj in imported:
        inspect(obj)

    seen = set()
    try:
        registry = unreal.AssetRegistryHelpers.get_asset_registry()
        for data in registry.get_assets_by_path(DEST, recursive=True):
            pkg = str(data.package_name)
            report["registry"].append({
                "package": pkg,
                "class": str(data.asset_class_path.asset_name),
            })
            if pkg in seen:
                continue
            seen.add(pkg)
            obj = load_asset_safe(pkg)
            if obj is None:
                continue
            if isinstance(obj, unreal.StaticMesh):
                if report["mesh"] is None:
                    inspect(obj)
            elif isinstance(obj, unreal.Texture2D):
                inspect(obj)
            elif isinstance(obj, unreal.MaterialInterface):
                inspect(obj)
    except Exception as exc:
        report["errors"].append("registry: " + repr(exc))

    report["saved"] = safe(
        "save",
        lambda: unreal.EditorLoadingAndSavingUtils.save_dirty_packages(True, True),
    )
    report["ok"] = bool(ok)
    log("done ok=" + str(ok) + " saved=" + str(report["saved"]))


try:
    main()
except Exception:
    report["errors"].append(traceback.format_exc())
    log("FAILED")

try:
    with open(REPORT, "w", encoding="utf-8") as fh:
        json.dump(report, fh, indent=2, ensure_ascii=False)
    log("report written to " + REPORT)
except Exception as exc:
    print("[GLB_IMPORT] report write failed: " + repr(exc))
