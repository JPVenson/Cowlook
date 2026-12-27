#!/usr/bin/env python3
"""Check the static first-load budget in a Release publish (client architecture §13.1)."""

from collections import Counter
from pathlib import Path
import sys

BUDGET = 4_718_592  # 4.5 MiB
if len(sys.argv) != 2:
    sys.exit("Usage: scripts/ci-size.py <published wwwroot>")

root = Path(sys.argv[1])
framework = root / "_framework"
for pattern in ("dotnet.native*.wasm.br", "icudt*.dat.br", "blazor.web.js.br", "Cowlook.Client.*wasm.br"):
    if not any(framework.glob(pattern)):
        sys.exit(f"Missing published startup asset: {framework / pattern}")

# The client currently loads all WebAssembly assemblies and full ICU. Count all
# locales conservatively. Do not count debug maps, gzip copies or Blazor Server.
groups = Counter()
for asset in framework.rglob("*.br"):
    if asset.name == "blazor.server.js.br" or not asset.name.endswith((".wasm.br", ".js.br", ".dat.br")):
        continue
    group = "cowlook assemblies" if asset.name.startswith("Cowlook.") else "runtime, libraries and cultures"
    groups[group] += asset.stat().st_size

for name in ("app.css", "mark.svg"):
    # The SDK may omit a compressed variant of a small asset.
    asset = root / (name + ".br")
    if not asset.is_file():
        asset = root / name
    groups["styles and icon"] += asset.stat().st_size

for group, amount in sorted(groups.items()):
    print(f"{group:32} {amount:10,} bytes")
print(f"Static startup set: {groups.total():,} / {BUDGET:,} bytes")
if groups.total() > BUDGET:
    sys.exit("The Brotli first-load budget was exceeded.")
