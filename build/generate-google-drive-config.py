#!/usr/bin/env python3
"""Write GeneratedGoogleDriveConfig.cs from environment variables or a local JSON file."""

from __future__ import annotations

import json
import os
import sys
from pathlib import Path


KEYS = (
    ("GOOGLE_DRIVE_CLIENT_ID", "clientId", "ClientId"),
    ("GOOGLE_DRIVE_CLIENT_SECRET", "clientSecret", "ClientSecret"),
    ("GOOGLE_DRIVE_API_KEY", "apiKey", "ApiKey"),
    ("GOOGLE_DRIVE_PROJECT_NUMBER", "projectNumber", "ProjectNumber"),
)


def csharp_string(value: str) -> str:
    return '"' + value.replace("\\", "\\\\").replace('"', '\\"') + '"'


def load_local(path: Path) -> dict[str, str]:
    if not path.is_file():
        return {}
    try:
        data = json.loads(path.read_text(encoding="utf-8"))
    except (OSError, json.JSONDecodeError):
        return {}
    if not isinstance(data, dict):
        return {}
    result: dict[str, str] = {}
    for _, json_key, _ in KEYS:
        value = data.get(json_key)
        if isinstance(value, str):
            result[json_key] = value.strip()
    return result


def main() -> int:
    if len(sys.argv) != 3:
        print("usage: generate-google-drive-config.py <repo-root> <output-cs>", file=sys.stderr)
        return 2

    repo_root = Path(sys.argv[1])
    output = Path(sys.argv[2])
    local = load_local(repo_root / "google-drive.local.json")
    values: dict[str, str] = {}
    for env_name, json_key, const_name in KEYS:
        env_value = os.environ.get(env_name, "").strip()
        values[const_name] = env_value or local.get(json_key, "")

    output.parent.mkdir(parents=True, exist_ok=True)
    lines = [
        "namespace SLHomeBudgetManager.Sync;",
        "",
        "internal static class GeneratedGoogleDriveConfig",
        "{",
    ]
    for _, _, const_name in KEYS:
        lines.append(f"    public const string {const_name} = {csharp_string(values[const_name])};")
    lines.append("}")
    lines.append("")
    output.write_text("\n".join(lines), encoding="utf-8")
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
