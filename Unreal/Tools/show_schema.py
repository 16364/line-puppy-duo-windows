import json, os, re

D = r"D:\gem\LinePuppyDuo.Windows\Unreal\Tools\_schema"
want = {
 "editor_toolset_toolsets_programmatic_ProgrammaticToolset": ["execute_tool_script", "get_execution_environment"],
 "editor_toolset_toolsets_primitive_PrimitiveTools": ["add_sphere"],
 "editor_toolset_toolsets_static_mesh_StaticMeshTools": ["import_file", "set_material"],
 "editor_toolset_toolsets_material_MaterialTools": ["create_material", "connect_expressions", "set_property_input", "add_expression"],
 "editor_toolset_toolsets_blueprint_BlueprintTools": ["create", "compile_blueprint"],
 "EditorToolset_EditorAppToolset": ["CaptureViewport", "SetCameraTransform", "CaptureAssetImage"],
 "editor_toolset_toolsets_actor_ActorTools": ["add_component", "set_actor_transform", "set_parent_component"],
 "editor_toolset_toolsets_scene_SceneTools": ["add_to_scene_from_class"],
}
for fn, tools in want.items():
    p = os.path.join(D, fn + ".json")
    if not os.path.exists(p):
        print("MISSING", fn); continue
    res = json.load(open(p, encoding="utf-8"))
    try:
        body = json.loads(res["result"]["content"][0]["text"])
    except Exception:
        print("PARSE FAIL", fn, str(res)[:300]); continue
    for t in body["tools"]:
        if t["name"].split(".")[-1] in tools:
            print("### " + t["name"])
            print("  " + (t.get("description") or "").replace("\n", " ")[:600])
            print("  SCHEMA: " + json.dumps(t.get("inputSchema", {}), ensure_ascii=False)[:1800])
            print()
