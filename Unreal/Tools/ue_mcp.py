"""Minimal MCP streamable-http client for the Epic Unreal MCP server (UE 5.8).

Usage:
    python ue_mcp.py probe                 # initialize + tools/list
    python ue_mcp.py call <tool> <json>    # tools/call
"""
import json
import sys
import urllib.error
import urllib.request

DEFAULT_URL = "http://127.0.0.1:8000/mcp"


class UnrealMcp:
    def __init__(self, url=DEFAULT_URL, timeout=180):
        self.url = url
        self.timeout = timeout
        self.session = None
        self._id = 0

    def _next_id(self):
        self._id += 1
        return self._id

    def _rpc(self, method, params=None, notify=False):
        body = {"jsonrpc": "2.0", "method": method}
        if params is not None:
            body["params"] = params
        if not notify:
            body["id"] = self._next_id()
        req = urllib.request.Request(self.url, data=json.dumps(body).encode("utf-8"), method="POST")
        req.add_header("Content-Type", "application/json")
        req.add_header("Accept", "application/json, text/event-stream")
        if self.session:
            req.add_header("Mcp-Session-Id", self.session)
        try:
            with urllib.request.urlopen(req, timeout=self.timeout) as resp:
                sid = resp.headers.get("Mcp-Session-Id")
                if sid:
                    self.session = sid
                raw = resp.read().decode("utf-8", "replace")
        except urllib.error.HTTPError as exc:
            return {"error": {"code": exc.code, "message": exc.read().decode("utf-8", "replace")[:2000]}}
        if not raw.strip():
            return {}
        ctype = ""
        # try plain json first
        try:
            return json.loads(raw)
        except ValueError:
            pass
        payload = None
        for line in raw.splitlines():
            if line.startswith("data:"):
                chunk = line[5:].strip()
                if chunk:
                    try:
                        payload = json.loads(chunk)
                    except ValueError:
                        pass
        return payload if payload is not None else {"raw": raw[:2000]}

    def initialize(self):
        result = self._rpc("initialize", {
            "protocolVersion": "2025-06-18",
            "capabilities": {},
            "clientInfo": {"name": "minimax-code", "version": "1.0"},
        })
        self._rpc("notifications/initialized", notify=True)
        return result

    def list_tools(self):
        return self._rpc("tools/list")

    def call(self, tool_name, arguments=None):
        return self._rpc("tools/call", {"name": tool_name, "arguments": arguments or {}})


def main():
    client = UnrealMcp()
    cmd = sys.argv[1] if len(sys.argv) > 1 else "probe"
    if cmd == "probe":
        init = client.initialize()
        print("=== initialize ===")
        print(json.dumps(init, indent=2, ensure_ascii=False)[:4000])
        tools = client.list_tools()
        print("=== tools/list ===")
        print(json.dumps(tools, indent=2, ensure_ascii=False)[:4000])
        return
    if cmd == "t":
        toolset = sys.argv[2]
        tool = sys.argv[3]
        args = json.loads(sys.argv[4]) if len(sys.argv) > 4 else {}
        client.initialize()
        print(json.dumps(client.call("call_tool", {
            "toolset_name": toolset, "tool_name": tool, "arguments": args,
        }), indent=2, ensure_ascii=False))
        return
    if cmd == "call":
        name = sys.argv[2]
        args = json.loads(sys.argv[3]) if len(sys.argv) > 3 else {}
        client.initialize()
        print(json.dumps(client.call(name, args), indent=2, ensure_ascii=False))
        return
    print("unknown command")


if __name__ == "__main__":
    main()
