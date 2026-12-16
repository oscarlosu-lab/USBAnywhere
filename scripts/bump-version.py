#!/usr/bin/env python3
"""Master semantic-version bump/check utility for USBAnywhere."""
from __future__ import annotations

import argparse
import re
import sys
from pathlib import Path

if hasattr(sys.stdout, "reconfigure"):
    sys.stdout.reconfigure(encoding="utf-8")

SEMVER_RE = re.compile(r"^(\d+\.\d+\.\d+)$")


def validate_version(ver: str) -> str:
    clean = (ver or "").strip().lstrip("vV")
    if not SEMVER_RE.match(clean):
        raise ValueError(f"Invalid semantic version '{ver}' (expected X.Y.Z)")
    return clean


def _apply_patterns(path: Path, patterns: list[tuple[re.Pattern[str], str]], newline: str | None = None) -> bool:
    if not path.is_file():
        return False
    original = path.read_text(encoding="utf-8")
    updated = original
    for pat, repl in patterns:
        updated = pat.sub(repl, updated)
    if updated != original:
        path.write_text(updated, encoding="utf-8", newline=newline)
        return True
    return False


def main(argv: list[str] | None = None) -> int:
    parser = argparse.ArgumentParser(description="Bump or verify synchronized version strings.")
    parser.add_argument("--version", help="Target semantic version (e.g. 3.7.0)")
    parser.add_argument("--check", action="store_true", help="Report detected version strings without modifying files")
    args = parser.parse_args(argv)

    root = Path(__file__).resolve().parent.parent
    csproj = root / "client" / "src" / "USBAnywhere" / "USBAnywhere.csproj"
    linux_csproj = root / "linux" / "src" / "USBAnywhere.Linux" / "USBAnywhere.Linux.csproj"
    ctl = root / "scripts" / "usbanywhere-ctl"
    pub = root / "client" / "Publish-Release.ps1"
    pkg_sh = root / "packaging" / "linux" / "build-linux-packages.sh"

    if args.check:
        for f in (csproj, linux_csproj, ctl, pub, pkg_sh):
            if f.is_file():
                txt = f.read_text(encoding="utf-8")
                m = re.search(r'(?:<Version>|VERSION\s*=\s*"|\$version\s*=\s*")([0-9]+\.[0-9]+\.[0-9]+)', txt)
                print(f"{f.relative_to(root).as_posix()}: {m.group(1) if m else '?'}")
        return 0

    if not args.version:
        print("Error: pass --version X.Y.Z or --check", file=sys.stderr)
        return 2

    try:
        ver = validate_version(args.version)
    except ValueError as exc:
        print(f"Error: {exc}", file=sys.stderr)
        return 2

    ver4 = f"{ver}.0"
    xml_patterns = [
        (re.compile(r"<Version>[^<]+</Version>"), f"<Version>{ver}</Version>"),
        (re.compile(r"<AssemblyVersion>[^<]+</AssemblyVersion>"), f"<AssemblyVersion>{ver4}</AssemblyVersion>"),
        (re.compile(r"<FileVersion>[^<]+</FileVersion>"), f"<FileVersion>{ver4}</FileVersion>"),
        (re.compile(r"<InformationalVersion>[^<]+</InformationalVersion>"), f"<InformationalVersion>{ver}</InformationalVersion>"),
    ]
    changed = []
    for target, pats, nl in [
        (csproj, xml_patterns, None),
        (linux_csproj, xml_patterns, "\n"),
        (ctl, [(re.compile(r'^VERSION\s*=\s*"[^"]+"', re.M), f'VERSION = "{ver}"')], "\n"),
        (pub, [(re.compile(r'^\$version\s*=\s*"[^"]+"', re.M), f'$version = "{ver}"')], None),
        (pkg_sh, [(re.compile(r'^VERSION="[^"]+"', re.M), f'VERSION="{ver}"')], "\n"),
    ]:
        if _apply_patterns(target, pats, nl):
            changed.append(target.relative_to(root).as_posix())

    print(f"Synchronized version {ver} ({len(changed)} file(s) updated).")
    return 0


if __name__ == "__main__":
    sys.exit(main())
