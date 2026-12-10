"""Validate the P00 synthetic shell with the SQL dependency present or absent."""
import argparse
import json
from urllib.error import HTTPError
from urllib.request import urlopen


def read(url):
    try:
        with urlopen(url, timeout=8) as response:
            return response.status, response.headers, response.read()
    except HTTPError as error:
        return error.code, error.headers, error.read()


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("--api", default="http://127.0.0.1:8000")
    parser.add_argument("--web", default="http://127.0.0.1:3000")
    parser.add_argument("--unavailable", action="store_true")
    args = parser.parse_args()
    code, headers, body = read(args.api + "/health/live")
    assert code == 200 and json.loads(body) == {"status": "alive", "mode": "synthetic-only"}
    assert headers.get("X-Correlation-ID")
    for path in ("/health/ready", "/api/v1/foundation/summary"):
        code, _, body = read(args.api + path)
        result = json.loads(body)
        if args.unavailable:
            assert code == 503 and result == {"status": "unavailable", "mode": "synthetic-only"}
        else:
            assert code == 200 and result == {
                "status": "ready", "mode": "synthetic-only", "schemaVersion": 1, "sampleClinicCount": 2
            }
    code, _, page = read(args.web + "/")
    assert code == 200 and b"Dental Practice Workspace" in page
    if args.unavailable:
        assert b"Clinic data is unavailable" in page and b"Synthetic clinics" not in page
    else:
        assert b"Synthetic clinics" in page and b"Clinic data is unavailable" not in page
    print("PASS: API and SSR agree on " + ("SQL/schema unavailable" if args.unavailable else "SQL schema and synthetic fixtures"))


if __name__ == "__main__":
    main()
