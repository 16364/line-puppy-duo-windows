import json, os, sys
sys.path.insert(0, r"D:\gem\LinePuppyDuo.Windows\Unreal\Tools")
from ue_mcp import UnrealMcp

OUT = r"D:\gem\LinePuppyDuo.Windows\Unreal\Tools\_schema"
os.makedirs(OUT, exist_ok=True)

names = [
    "editor_toolset.toolsets.programmatic.ProgrammaticToolset",
    "editor_toolset.toolsets.primitive.PrimitiveTools",
    "editor_toolset.toolsets.actor.ActorTools",
    "EditorToolset.EditorAppToolset",
    "editor_toolset.toolsets.asset.AssetTools",
    "editor_toolset.toolsets.blueprint.BlueprintTools",
    "editor_toolset.toolsets.material.MaterialTools",
    "editor_toolset.toolsets.scene.SceneTools",
    "editor_toolset.toolsets.object.ObjectTools",
    "editor_toolset.toolsets.static_mesh.StaticMeshTools",
]
c = UnrealMcp()
c.initialize()
for n in names:
    res = c.call("describe_toolset", {"toolset_name": n})
    fn = os.path.join(OUT, n.replace(".", "_") + ".json")
    with open(fn, "w", encoding="utf-8") as f:
        json.dump(res, f, indent=2, ensure_ascii=False)
    # summarize tool names
    txt = json.dumps(res, ensure_ascii=False)
    try:
        body = res["result"]["content"][0]["text"]
    except Exception:
        body = txt
    tools = []
    try:
        tools = [t["name"] for t in json.loads(body)["tools"]]
    except Exception:
        pass
    print(n, "->", tools if tools else body[:300])
