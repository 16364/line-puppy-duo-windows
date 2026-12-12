"""Prints the input schemas of the tools of the given toolsets (via the UE MCP HTTP endpoint)."""
import json
import sys

sys.path.insert(0, r"D:\gem\LinePuppyDuo.Windows\Unreal\Tools")
from ue_mcp import UnrealMcp

client = UnrealMcp()
client.initialize()
for ts in sys.argv[1:]:
    raw = client.call("describe_toolset", {"toolset_name": ts})
    text = "".join(i.get("text", "") for i in raw.get("result", {}).get("content", []))
    try:
        data = json.loads(text)
    except ValueError:
        print("##", ts, "->", text[:400])
        continue
    print("##", ts)
    for t in data.get("tools", []):
        props = t.get("inputSchema", {}).get("properties", {})
        req = t.get("inputSchema", {}).get("required", [])
        args = ", ".join("%s%s" % (k, "*" if k in req else "") for k in props)
        print("  %s(%s)" % (t["name"].split(".")[-1], args))
        print("      " + " ".join(t.get("description", "").split())[:330])
