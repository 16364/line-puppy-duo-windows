import json, os, sys
sys.path.insert(0, r"D:\gem\LinePuppyDuo.Windows\Unreal\Tools")
from ue_mcp import UnrealMcp

c = UnrealMcp()
c.initialize()
res = c.call("list_toolsets", {})
body = res["result"]["content"][0]["text"]
names = []
for line in body.splitlines():
    line = line.strip()
    if line.startswith("- ") and ":" in line:
        names.append(line[2:].split(":")[0].strip())
print("toolset count:", len(names))
all_tools = {}
hits = []
for n in names:
    try:
        r = c.call("describe_toolset", {"toolset_name": n})
        tb = json.loads(r["result"]["content"][0]["text"])
        ts = [t["name"] for t in tb["tools"]]
    except Exception as e:
        ts = ["ERR:" + str(e)[:80]]
    all_tools[n] = ts
    for t in ts:
        low = t.lower()
        if any(k in low for k in ("python", "exec", "script", "import", "console", "command")):
            hits.append(t)
with open(r"D:\gem\LinePuppyDuo.Windows\Unreal\Tools\_schema\all_tools.json", "w", encoding="utf-8") as f:
    json.dump(all_tools, f, indent=1, ensure_ascii=False)
print("--- keyword hits ---")
for h in sorted(set(hits)):
    print(h)
