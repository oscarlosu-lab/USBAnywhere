#!/usr/bin/env python3
"""
Generate ``usb.ids.extra``: a supplement to the bundled ``usb.ids`` with
vendor/product names that the official database does not (yet) contain.

usb.ids ALWAYS wins: only IDs missing from it are written here, and the client
only consults this file after a miss in usb.ids.

Sources (in priority order when two of them name the same missing ID):
  gowdy     usb-ids.gowdy.us web database: entries approved after the usb.ids
            snapshot and pending (not yet approved) name proposals.
  usbif     USB-IF list of assigned Vendor IDs (official PDF, vendors only).
  linuxhw   linux-hardware.org ID collection (github.com/linuxhw/IDs):
            its usb.ids copy and the SIV usbdevs.txt list.
  driverstore
            Device names declared by Windows driver .inf files (DriverStore).

Every remote download is cached in --cache, so a second run with --offline
gives byte-identical output from the same inputs. The DriverStore source is
machine dependent by nature; pass --no-driverstore for host-independent output.

Requirements: Python 3.9+, no third-party packages. The USB-IF PDF is
converted with ``pdftotext`` (poppler) when available, otherwise with
``pypdf`` if installed; without either the usbif source is skipped.

Exit codes: 0 ok, 1 generation error, 2 bad arguments.
"""
from __future__ import annotations

import argparse
import concurrent.futures
import datetime
import hashlib
import html
import os
import re
import shutil
import subprocess
import sys
import threading
import time
import urllib.error
import urllib.request
from pathlib import Path

if hasattr(sys.stdout, "reconfigure"):
    sys.stdout.reconfigure(encoding="utf-8")

USER_AGENT = "usb-ids-extra-generator/1.0 (+https://github.com/oscarlosu-lab/USBAnywhere)"
USBIF_PAGE = "https://www.usb.org/developers"
LINUXHW_BASE = "https://raw.githubusercontent.com/linuxhw/IDs/master/"
GOWDY_BASE = "https://usb-ids.gowdy.us"

SOURCE_ORDER = ("gowdy", "usbif", "linuxhw", "driverstore")
HEX4 = re.compile(r"^[0-9a-f]{4}$")
PLACEHOLDER = re.compile(
    r"^(?:unknown.*|usb\s*device|usb\s*composite\s*device|device|generic.*|n/?a|none|null|"
    r"test|todo|tbd|reserved|unused|default|\?+|-+|\.+|x+|[0-9a-f]{4}(?::[0-9a-f]{4})?)$",
    re.IGNORECASE,
)
CONTROL = re.compile(r"[\x00-\x1f\x7f]")


# --------------------------------------------------------------------------- helpers

def clean_name(raw: str | None) -> str | None:
    """Normalise a candidate name; return None if it is not a usable name."""
    if raw is None:
        return None
    name = html.unescape(str(raw))
    name = CONTROL.sub(" ", name)
    name = re.sub(r"\s+", " ", name).strip().strip('"').strip()
    if len(name) < 2 or len(name) > 120:
        return None
    if "%" in name and re.search(r"%[A-Za-z0-9_.]+%", name):
        return None  # unresolved .inf string token
    if PLACEHOLDER.match(name):
        return None
    if not re.search(r"[A-Za-z0-9]", name):
        return None
    return name


def parse_usb_ids(text: str) -> tuple[dict[str, str], dict[str, str]]:
    """Parse usb.ids syntax: vendors {vid: name}, products {vid:pid: name}."""
    vendors: dict[str, str] = {}
    products: dict[str, str] = {}
    current = None
    for line in text.splitlines():
        if not line or line.startswith("#"):
            continue
        if line[0] not in "\t ":
            m = re.match(r"^([0-9a-fA-F]{4})\s+(.+)$", line)
            if m:
                current = m.group(1).lower()
                vendors[current] = m.group(2).strip()
            else:
                current = None  # other sections (C, AT, HID, ...)
        elif line.startswith("\t") and not line.startswith("\t\t") and current:
            m = re.match(r"^\t([0-9a-fA-F]{4})\s+(.+)$", line)
            if m:
                products[f"{current}:{m.group(1).lower()}"] = m.group(2).strip()
    return vendors, products


class Fetcher:
    """Cached, rate-limited HTTP GET."""

    def __init__(self, cache: Path, offline: bool, delay: float, timeout: int) -> None:
        self.cache = cache
        self.offline = offline
        self.delay = delay
        self.timeout = timeout
        self._lock = threading.Lock()
        self._last = 0.0
        self.requests = 0
        self.cache.mkdir(parents=True, exist_ok=True)

    def path_for(self, url: str) -> Path:
        safe = re.sub(r"[^A-Za-z0-9._-]+", "_", url.split("://", 1)[-1])[:80]
        digest = hashlib.sha256(url.encode("utf-8")).hexdigest()[:16]
        return self.cache / f"{safe}.{digest}"

    def get(self, url: str) -> bytes | None:
        target = self.path_for(url)
        if target.exists():
            return target.read_bytes()
        if self.offline:
            return None
        with self._lock:
            wait = self._last + self.delay - time.monotonic()
            if wait > 0:
                time.sleep(wait)
            self._last = time.monotonic()
        data = None
        for attempt in range(3):
            try:
                req = urllib.request.Request(url, headers={"User-Agent": USER_AGENT})
                with urllib.request.urlopen(req, timeout=self.timeout) as resp:
                    data = resp.read()
                break
            except urllib.error.HTTPError as exc:
                if exc.code == 404:
                    data = b""
                    break
                time.sleep(2 * (attempt + 1))
            except (urllib.error.URLError, TimeoutError, OSError):
                time.sleep(2 * (attempt + 1))
        if data is None:
            return None
        self.requests += 1
        tmp = target.with_suffix(target.suffix + ".tmp")
        tmp.write_bytes(data)
        os.replace(tmp, target)
        return data


# --------------------------------------------------------------------------- sources

def source_linuxhw(fetch: Fetcher) -> tuple[dict, dict, list[str]]:
    vendors: dict[str, str] = {}
    products: dict[str, str] = {}
    notes: list[str] = []
    raw = fetch.get(LINUXHW_BASE + "usb.ids")
    if raw:
        text = raw.decode("utf-8", errors="replace")
        ver = re.search(r"^# Version:\s*(\S+)", text, re.MULTILINE)
        notes.append(f"linuxhw usb.ids {ver.group(1) if ver else '?'}")
        v, p = parse_usb_ids(text)
        vendors.update(v)
        products.update(p)
    raw = fetch.get(LINUXHW_BASE + "usbdevs.txt")
    if raw:
        text = raw.decode("utf-8", errors="replace")
        head = re.search(r"^= Date (\S+) Version (\S+)", text, re.MULTILINE)
        notes.append(f"linuxhw usbdevs.txt {head.group(1) + ' v' + head.group(2) if head else '?'}")
        for line in text.splitlines():
            m = re.match(r"^([0-9A-Fa-f]{4})(?::([0-9A-Fa-f]{4}))?=(.*)$", line)
            if not m:
                continue
            vid = m.group(1).lower()
            if m.group(2):
                products.setdefault(f"{vid}:{m.group(2).lower()}", m.group(3))
            else:
                vendors.setdefault(vid, m.group(3))
    if not notes:
        notes.append("linuxhw unavailable")
    return vendors, products, notes


def _pdf_to_text(pdf: Path) -> str | None:
    exe = shutil.which("pdftotext")
    if exe:
        try:
            res = subprocess.run([exe, "-layout", "-enc", "UTF-8", str(pdf), "-"],
                                 capture_output=True, timeout=180, check=False)
            if res.returncode == 0 and res.stdout:
                return res.stdout.decode("utf-8", errors="replace")
        except (OSError, subprocess.TimeoutExpired):
            pass
    try:
        import pypdf  # type: ignore
    except ImportError:
        return None
    try:
        reader = pypdf.PdfReader(str(pdf))
        return "\n".join((page.extract_text(extraction_mode="layout") or "") for page in reader.pages)
    except Exception as exc:  # pypdf raises many distinct types
        print(f"[usbif] pypdf failed: {exc}", file=sys.stderr)
        return None


def source_usbif(fetch: Fetcher, url: str | None) -> tuple[dict, dict, list[str]]:
    vendors: dict[str, str] = {}
    if not url:
        page = fetch.get(USBIF_PAGE)
        if page:
            m = re.search(r'href="([^"]*/vendor_ids[^"]*\.pdf)"', page.decode("utf-8", "replace"), re.I)
            if m:
                url = m.group(1)
                if url.startswith("/"):
                    url = "https://www.usb.org" + url
    if not url:
        return vendors, {}, ["usbif unavailable (PDF link not found)"]
    data = fetch.get(url)
    if not data or not data.startswith(b"%PDF"):
        return vendors, {}, [f"usbif unavailable ({url})"]
    text = _pdf_to_text(fetch.path_for(url))
    if text is None:
        return vendors, {}, ["usbif skipped (no pdftotext/pypdf)"]
    for line in text.splitlines():
        m = re.match(r"^\s*(\S.*?\S)\s{2,}(\d{1,5})\s*$", line)
        if not m:
            continue
        vid = int(m.group(2))
        if 0 < vid <= 0xFFFF:
            vendors.setdefault(f"{vid:04x}", m.group(1))
    return vendors, {}, [f"usbif {url.rsplit('/', 1)[-1]}"]


_ROW = re.compile(r'<tr class="(item|unnamedItem)"><td><a href="(/read/UD/[^"]+)">([0-9a-fA-F]{4})</a><td>([^<]*)<td>')
_PROPOSAL = re.compile(r"Name:\s*([^<\n]+)")


def _gowdy_pending(fetch: Fetcher, href: str) -> str | None:
    raw = fetch.get(GOWDY_BASE + href)
    if not raw:
        return None
    text = raw.decode("utf-8", "replace")
    names = _PROPOSAL.findall(text)
    # The newest proposal is listed last in the discussion.
    for cand in reversed(names):
        name = clean_name(cand)
        if name:
            return name
    return None


def source_gowdy(fetch: Fetcher, base_vendors: dict, base_products: dict,
                 workers: int, products: bool) -> tuple[dict, dict, list[str]]:
    vendors: dict[str, str] = {}
    prods: dict[str, str] = {}
    index = fetch.get(GOWDY_BASE + "/read/UD/")
    if not index:
        return vendors, prods, ["gowdy unavailable"]
    rows = _ROW.findall(index.decode("utf-8", "replace"))
    pending_jobs: list[tuple[str, str]] = []
    vendor_ids: list[str] = []
    for cls, href, vid, name in rows:
        vid = vid.lower()
        vendor_ids.append(vid)
        if vid in base_vendors:
            continue
        if cls == "item" and clean_name(name):
            vendors[vid] = name
        else:
            pending_jobs.append((vid, href))

    def vendor_page(vid: str) -> list[tuple[str, str, str, str, str]]:
        raw = fetch.get(f"{GOWDY_BASE}/read/UD/{vid}")
        if not raw:
            return []
        return [(vid, c, h, p.lower(), n) for c, h, p, n in _ROW.findall(raw.decode("utf-8", "replace"))]

    if products:
        with concurrent.futures.ThreadPoolExecutor(max_workers=workers) as pool:
            for result in pool.map(vendor_page, vendor_ids):
                for vid, cls, href, pid, name in result:
                    key = f"{vid}:{pid}"
                    if key in base_products:
                        continue
                    if cls == "item" and clean_name(name):
                        prods[key] = name
                    else:
                        pending_jobs.append((key, href))

    with concurrent.futures.ThreadPoolExecutor(max_workers=workers) as pool:
        futures = {pool.submit(_gowdy_pending, fetch, href): key for key, href in pending_jobs}
        for fut in concurrent.futures.as_completed(futures):
            key = futures[fut]
            name = fut.result()
            if not name:
                continue
            if ":" in key:
                prods[key] = name
            else:
                vendors[key] = name
    scope = "vendors+products" if products else "vendors"
    return vendors, prods, [f"gowdy web database ({scope}, approved+pending)"]


_INF_HWID = re.compile(r"USB\\VID_([0-9A-Fa-f]{4})&PID_([0-9A-Fa-f]{4})(&MI_[0-9A-Fa-f]{2})?", re.IGNORECASE)
_GENERIC_MFG = re.compile(r"microsoft|standard|generic|compatible|\(|^usb$", re.IGNORECASE)


def _read_inf(path: Path) -> str | None:
    try:
        raw = path.read_bytes()
    except OSError:
        return None
    if raw.startswith(b"\xff\xfe") or raw.startswith(b"\xfe\xff") or b"\x00" in raw[:200]:
        return raw.decode("utf-16", errors="replace")
    if raw.startswith(b"\xef\xbb\xbf"):
        return raw[3:].decode("utf-8", errors="replace")
    try:
        return raw.decode("utf-8")
    except UnicodeDecodeError:
        return raw.decode("cp1252", errors="replace")


def _parse_inf(text: str) -> tuple[dict, dict]:
    sections: dict[str, list[str]] = {}
    current = ""
    for raw_line in text.splitlines():
        line = raw_line.split(";", 1)[0].strip() if '"' not in raw_line else raw_line.strip()
        if not line or line.startswith(";"):
            continue
        m = re.match(r"^\[([^\]]+)\]", line)
        if m:
            current = m.group(1).strip().lower()
            sections.setdefault(current, [])
            continue
        sections.setdefault(current, []).append(line)

    strings: dict[str, str] = {}
    for sec in ("strings", "strings.0409"):
        for line in sections.get(sec, []):
            m = re.match(r'^([^=]+?)\s*=\s*"?(.*?)"?\s*$', line)
            if m:
                strings[m.group(1).strip().lower()] = m.group(2)

    def resolve(token: str) -> str:
        token = token.strip()
        m = re.fullmatch(r"%([^%]+)%", token)
        if m:
            return strings.get(m.group(1).strip().lower(), token)
        return token.strip('"')

    model_mfg: dict[str, str] = {}
    for line in sections.get("manufacturer", []):
        if "=" not in line:
            continue
        left, right = line.split("=", 1)
        parts = [p.strip() for p in right.split(",") if p.strip()]
        if not parts:
            continue
        mfg = resolve(left)
        base = parts[0].lower()
        model_mfg[base] = mfg
        for decoration in parts[1:]:
            model_mfg[f"{base}.{decoration.lower()}"] = mfg

    vendors: dict[str, str] = {}
    products: dict[str, tuple[str, bool]] = {}
    for sec, lines in sections.items():
        mfg = model_mfg.get(sec)
        for line in lines:
            if "=" not in line or "USB\\" not in line.upper():
                continue
            left, right = line.split("=", 1)
            desc = clean_name(resolve(left))
            for vid, pid, mi in _INF_HWID.findall(right):
                vid, pid = vid.lower(), pid.lower()
                if desc:
                    key = f"{vid}:{pid}"
                    is_iface = bool(mi)
                    prev = products.get(key)
                    if prev is None or (prev[1] and not is_iface):
                        products[key] = (desc, is_iface)
                if mfg and not _GENERIC_MFG.search(mfg):
                    name = clean_name(mfg)
                    if name:
                        vendors.setdefault(vid, name)
    return vendors, products


def source_driverstore(root: Path) -> tuple[dict, dict, list[str]]:
    vendors: dict[str, str] = {}
    products: dict[str, tuple[str, bool]] = {}
    if not root.is_dir():
        return {}, {}, [f"driverstore unavailable ({root.name})"]
    infs = sorted(p for p in root.glob("*/*.inf"))
    for inf in infs:
        text = _read_inf(inf)
        if text is None or "USB\\VID_" not in text.upper():
            continue
        v, p = _parse_inf(text)
        for k, name in v.items():
            vendors.setdefault(k, name)
        for k, val in p.items():
            prev = products.get(k)
            if prev is None or (prev[1] and not val[1]):
                products[k] = val
    return vendors, {k: v[0] for k, v in products.items()}, [f"driverstore ({len(infs)} .inf files scanned)"]


# --------------------------------------------------------------------------- merge & write

def merge(base_v: dict, base_p: dict, sources: dict[str, tuple[dict, dict]]):
    out_v: dict[str, tuple[str, str]] = {}
    out_p: dict[str, tuple[str, str]] = {}
    for src in SOURCE_ORDER:
        if src not in sources:
            continue
        vendors, products = sources[src]
        for vid, name in vendors.items():
            vid = vid.lower()
            if not HEX4.match(vid) or vid in base_v or vid in out_v:
                continue
            name = clean_name(name)
            if name:
                out_v[vid] = (name, src)
        for key, name in products.items():
            key = key.lower()
            vid, _, pid = key.partition(":")
            if not (HEX4.match(vid) and HEX4.match(pid)) or key in base_p or key in out_p:
                continue
            name = clean_name(name)
            if name:
                out_p[key] = (name, src)
    return out_v, out_p


def render(base_version: str, base_v: dict, out_v: dict, out_p: dict,
           notes: list[str], generated: str) -> tuple[str, dict]:
    stats = {s: [0, 0] for s in SOURCE_ORDER}
    for _, src in out_v.values():
        stats[src][0] += 1
    for _, src in out_p.values():
        stats[src][1] += 1
    lines = [
        "#",
        "#\tusb.ids.extra - supplement to usb.ids (usb.ids always takes priority)",
        "#\tGenerated by scripts/generate-usb-ids-extra.py - do not edit by hand.",
        "#",
        f"# Base usb.ids version: {base_version}",
        f"# Generated: {generated}",
        f"# New vendors: {len(out_v)}",
        f"# New products: {len(out_p)}",
        "#",
        "# Contribution per source (vendors / products):",
    ]
    for src in SOURCE_ORDER:
        lines.append(f"#   {src:<12} {stats[src][0]:>6} / {stats[src][1]:>6}")
    lines.append("#")
    lines.append("# Inputs:")
    for note in notes:
        lines.append(f"#   {note}")
    lines += ["#", "# Syntax (same as usb.ids):", "# vendor  vendor_name", "#\tdevice  device_name", ""]

    by_vendor: dict[str, list[tuple[str, str]]] = {}
    for key, (name, _) in out_p.items():
        vid, pid = key.split(":")
        by_vendor.setdefault(vid, []).append((pid, name))
    for vid in sorted(set(out_v) | set(by_vendor)):
        vname = out_v[vid][0] if vid in out_v else base_v.get(vid, "Unknown vendor")
        lines.append(f"{vid}  {vname}")
        for pid, name in sorted(by_vendor.get(vid, [])):
            lines.append(f"\t{pid}  {name}")
    return "\n".join(lines) + "\n", stats


def main(argv: list[str] | None = None) -> int:
    here = Path(__file__).resolve().parent
    ap = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    ap.add_argument("--usb-ids", type=Path, help="base usb.ids (default: client project copy)")
    ap.add_argument("--out", type=Path, help="output usb.ids.extra (default: next to --usb-ids)")
    default_cache = Path(os.environ.get("XDG_CACHE_HOME") or Path.home() / ".cache") / "usb-ids-extra"
    ap.add_argument("--cache", type=Path, default=default_cache, help="download cache directory")
    ap.add_argument("--offline", action="store_true", help="use only cached downloads")
    ap.add_argument("--delay", type=float, default=0.25, help="minimum seconds between HTTP requests")
    ap.add_argument("--timeout", type=int, default=60, help="HTTP timeout in seconds")
    ap.add_argument("--workers", type=int, default=4, help="parallel HTTP workers (gowdy)")
    ap.add_argument("--date", default=datetime.date.today().isoformat(), help="date written in the header")
    ap.add_argument("--usbif-url", help="explicit URL of the USB-IF vendor ID PDF")
    ap.add_argument("--driverstore", type=Path,
                    default=Path(os.environ.get("SystemRoot", r"C:\Windows")) / "System32" / "DriverStore" / "FileRepository")
    ap.add_argument("--gowdy-vendors-only", action="store_true", help="skip the per-vendor product crawl")
    ap.add_argument("--include-driverstore", action="store_true", help="opt-in to scanning local Windows DriverStore (.inf) files")
    for src in SOURCE_ORDER:
        ap.add_argument(f"--no-{src}", action="store_true", help=f"skip the {src} source")
    args = ap.parse_args(argv)

    usb_ids = args.usb_ids
    if usb_ids is None:
        candidates = sorted((here.parent / "client" / "src").glob("*/usb.ids"))
        usb_ids = candidates[0] if candidates else None
    if usb_ids is None or not usb_ids.is_file():
        print("error: base usb.ids not found (use --usb-ids)", file=sys.stderr)
        return 2
    out = args.out or usb_ids.with_name("usb.ids.extra")

    base_text = usb_ids.read_text(encoding="utf-8", errors="replace")
    ver = re.search(r"^# Version:\s*(\S+)", base_text, re.MULTILINE)
    base_v, base_p = parse_usb_ids(base_text)
    print(f"[base] usb.ids {ver.group(1) if ver else '?'}: {len(base_v)} vendors, {len(base_p)} products")

    fetch = Fetcher(args.cache, args.offline, args.delay, args.timeout)
    sources: dict[str, tuple[dict, dict]] = {}
    notes: list[str] = []
    try:
        if not args.no_gowdy:
            v, p, n = source_gowdy(fetch, base_v, base_p, args.workers, not args.gowdy_vendors_only)
            sources["gowdy"] = (v, p); notes += n
        if not args.no_usbif:
            v, p, n = source_usbif(fetch, args.usbif_url)
            sources["usbif"] = (v, p); notes += n
        if not args.no_linuxhw:
            v, p, n = source_linuxhw(fetch)
            sources["linuxhw"] = (v, p); notes += n
        if args.include_driverstore and not args.no_driverstore:
            v, p, n = source_driverstore(args.driverstore)
            sources["driverstore"] = (v, p); notes += n
    except KeyboardInterrupt:
        print("interrupted", file=sys.stderr)
        return 1

    out_v, out_p = merge(base_v, base_p, sources)
    text, stats = render(ver.group(1) if ver else "?", base_v, out_v, out_p, notes, args.date)
    tmp = out.with_suffix(out.suffix + ".tmp")
    tmp.write_text(text, encoding="utf-8", newline="\n")
    os.replace(tmp, out)

    for note in notes:
        print(f"[input] {note}")
    for src in SOURCE_ORDER:
        print(f"[{src}] +{stats[src][0]} vendors, +{stats[src][1]} products")
    print(f"[total] +{len(out_v)} vendors, +{len(out_p)} products -> {out} ({fetch.requests} HTTP requests)")
    return 0


if __name__ == "__main__":
    sys.exit(main())
