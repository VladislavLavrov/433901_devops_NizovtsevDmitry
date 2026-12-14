"""End-to-end API checks; uses only the Python standard library."""
import json, os, time, urllib.request, urllib.error
BASE = os.getenv("BASE_URL", "http://127.0.0.1:5314")
def request(path, method="GET", data=None, status=200):
    body = None if data is None else json.dumps(data).encode()
    req = urllib.request.Request(BASE + path, data=body, method=method,
                                 headers={"Content-Type": "application/json"})
    try:
        with urllib.request.urlopen(req, timeout=5) as response:
            code, payload = response.status, response.read()
    except urllib.error.HTTPError as error:
        code, payload = error.code, error.read()
    assert code == status, (method, path, code, payload)
    return json.loads(payload) if payload else None
for attempt in range(90):
    try:
        assert request("/health")["status"] == "ok"
        break
    except (OSError, AssertionError):
        time.sleep(2)
else:
    raise SystemExit("Application did not become ready")
request("/api/checks", "POST", {"title": "   "}, 400)
request("/api/checks", "POST", {"title": "x" * 201}, 400)
task = request("/api/checks", "POST", {"title": "Тестовая запись журнала CAN"}, 201)
task_id = task["id"]
try:
    assert any(t["id"] == task_id and t["title"] == "Тестовая запись журнала CAN" for t in request("/api/checks"))
    request(f"/api/checks/{task_id}", "PATCH", {"isDone": True}, 204)
    assert next(t for t in request("/api/checks") if t["id"] == task_id)["isDone"] is True
finally:
    request(f"/api/checks/{task_id}", "DELETE", status=204)
assert all(t["id"] != task_id for t in request("/api/checks"))
request(f"/api/checks/{task_id}", "DELETE", status=404)
print("PASS: database health, validation, creation, reading, update, deletion, missing ID")
