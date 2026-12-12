import json, sys
sys.path.insert(0, r"D:\gem\LinePuppyDuo.Windows\Unreal\Tools")
from ue_mcp import UnrealMcp
c = UnrealMcp()
c.initialize()
res = c.call("call_tool", {
    "toolset_name": "editor_toolset.toolsets.programmatic.ProgrammaticToolset",
    "tool_name": "get_execution_environment",
    "arguments": {},
})
print(json.dumps(res, indent=2, ensure_ascii=False)[:6000])
