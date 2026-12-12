import json, os

D = r"D:\gem\LinePuppyDuo.Windows\Unreal\Tools\_schema"
want = {
 "editor_toolset_toolsets_material_MaterialTools": ["set_property_input", "connect_to_output", "get_expressions", "list_expression_classes", "get_expression_input_names", "recompile"],
 "editor_toolset_toolsets_asset_AssetTools": ["save_assets", "find_assets", "create_folder"],
 "editor_toolset_toolsets_scene_SceneTools": ["load_level", "find_actors", "get_current_level"],
 "editor_toolset_toolsets_object_ObjectTools": ["set_properties", "list_properties", "get_properties"],
 "EditorToolset_EditorAppToolset": ["FocusOnActors", "CaptureEditorImage"],
 "editor_toolset_toolsets_primitive_PrimitiveTools": ["add_sphere"],
}
for fn, tools in want.items():
    p = os.path.join(D, fn + ".json")
    if not os.path.exists(p):
        print("MISSING", fn); continue
    res = json.load(open(p, encoding="utf-8"))
    body = json.loads(res["result"]["content"][0]["text"])
    for t in body["tools"]:
        if t["name"].split(".")[-1] in tools:
            print("### " + t["name"])
            print("  " + (t.get("description") or "").replace("\n", " ")[:900])
            print("  SCHEMA: " + json.dumps(t.get("inputSchema", {}), ensure_ascii=False)[:1400])
            print()
