"""Read-only HTTP smoke checks against the freshly migrated release fixture."""
import json
import sys
import urllib.request
import urllib.error
import xml.etree.ElementTree as ET

origin = sys.argv[1].rstrip("/")
def get(path, expected=200):
    try:
        response = urllib.request.urlopen(origin + path, timeout=10)
    except urllib.error.HTTPError as error:
        response = error
    with response:
        assert response.status == expected, (path, response.status, expected)
        assert response.headers.get("X-Content-Type-Options") == "nosniff", path
        assert response.headers.get("X-Request-Id"), path
        body = response.read()
        print(f"{response.status} {path}")
        return body, response.headers

assert json.loads(get("/health/live")[0])["status"] == "live"
assert json.loads(get("/health/ready")[0])["status"] == "ready"
home = get("/")[0].decode()
assert "https://release.example.test" in home
assert "_framework/blazor.webassembly.js" in home
assert len(get("/css/site.css")[0]) > 0
assert len(get("/_framework/blazor.webassembly.js")[0]) > 0
assert json.loads(get("/appsettings.json")[0]).get("ApiBaseUrl") == ""
assert len(json.loads(get("/api/v1/masters/regions/District")[0])) == 38
assert len(json.loads(get("/api/v1/masters/categories")[0])) >= 1
assert json.loads(get("/api/v1/homepage")[0])["latest"] == []
ET.fromstring(get("/sitemap.xml")[0])
ET.fromstring(get("/news-sitemap.xml")[0])
assert b"https://release.example.test/sitemap.xml" in get("/robots.txt")[0]
get("/api/v1/unknown-release-route",404)
get("/news/not-a-published-article",404)
_, private = get("/api/v1/admin/users",401)
assert "no-store" in private.get("Cache-Control","")
assert private.get("X-Robots-Tag") == "noindex, nofollow"
get("/openapi/v1.json",404)
get("/appsettings.Development.json",404)
print("All release HTTP assertions passed.")
