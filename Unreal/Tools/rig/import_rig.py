"""Imports the rigged .glb files through Interchange (run inside the editor).

    UnrealEditor.exe LinePuppyDuo3D.uproject -ExecutePythonScript=import_rig.py -unattended -nopause -nosplash -log

The jobs (source file, destination folder, report file) are listed in
import_rig_jobs.json.  Interchange creates the skeletal mesh, its skeleton,
a physics asset and one AnimSequence per glTF animation.
"""
import json
import os
import traceback

import unreal

JOBS = r"D:\gem\LinePuppyDuo.Windows\Unreal\Tools\rig\import_rig_jobs.json"
REPORT = r"D:\gem\LinePuppyDuo.Windows\Unreal\Tools\rig\_import_rig_report.json"


def log(msg):
    print("[RIG_IMPORT] " + str(msg))


def safe(fn):
    try:
        return fn()
    except Exception as exc:  # reporting only - never fail the import for it
        return "ERR " + repr(exc)


def describe(pkg, data):
    entry = {"package": pkg, "class": str(data.asset_class_path.asset_name)}
    obj = safe(lambda: unreal.EditorAssetLibrary.load_asset(pkg))
    if obj is None:
        return entry
    if isinstance(obj, unreal.AnimSequence):
        entry["length"] = safe(lambda: obj.get_play_length())
        entry["keys"] = safe(lambda: obj.get_number_of_sampled_keys())
        entry["skeleton"] = safe(lambda: obj.get_skeleton().get_path_name())
    elif isinstance(obj, unreal.SkeletalMesh):
        b = safe(lambda: obj.get_bounds())
        if b is not None and not isinstance(b, str):
            entry["origin"] = [b.origin.x, b.origin.y, b.origin.z]
            entry["extent"] = [b.box_extent.x, b.box_extent.y, b.box_extent.z]
        entry["materials"] = safe(lambda: [str(m.material_slot_name) for m in obj.materials])
        entry["skeleton"] = safe(lambda: obj.get_skeleton().get_path_name())
        entry["physics"] = safe(lambda: obj.get_editor_property("physics_asset").get_path_name())
    return entry


def main():
    with open(JOBS, "r", encoding="utf-8") as fh:
        data = json.load(fh)
    jobs = data["jobs"] if isinstance(data, dict) else data
    manager = unreal.InterchangeManager.get_interchange_manager_scripted()
    reports = []
    for job in jobs:
        rep = {"src": job["source_file"], "dest": job["content_path"], "ok": False,
               "errors": [], "assets": []}
        try:
            source = unreal.InterchangeManager.create_source_data(job["source_file"])
            params = unreal.ImportAssetParameters()
            params.is_automated = True
            params.replace_existing = True
            log("importing %s -> %s" % (job["source_file"], job["content_path"]))
            res = manager.import_asset(job["content_path"], source, params)
            rep["import_return"] = bool(res[0]) if isinstance(res, tuple) else bool(res)
        except Exception:
            rep["errors"].append(traceback.format_exc())
            log("FAILED " + job["source_file"])
        registry = unreal.AssetRegistryHelpers.get_asset_registry()
        for data in registry.get_assets_by_path(job["content_path"], recursive=True):
            rep["assets"].append(describe(str(data.package_name), data))
        rep["ok"] = bool(rep.get("import_return")) and not rep["errors"]
        reports.append(rep)
        log("%s ok=%s assets=%d" % (job["content_path"], rep["ok"], len(rep["assets"])))
    saved = safe(lambda: unreal.EditorLoadingAndSavingUtils.save_dirty_packages(True, True))
    log("saved=%s" % (saved,))
    with open(REPORT, "w", encoding="utf-8") as fh:
        json.dump({"reports": reports, "saved": saved}, fh, indent=2, ensure_ascii=False)
    log("report written to " + REPORT)


try:
    main()
except Exception:
    log("FATAL\n" + traceback.format_exc())
    with open(REPORT, "w", encoding="utf-8") as fh:
        json.dump({"fatal": traceback.format_exc()}, fh, indent=2)
