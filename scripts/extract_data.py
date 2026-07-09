#!/usr/bin/env python3
"""
Turn the AssetRipper-exported ScriptableObjects into a portable game database.

Reads:  unity-project/ExportedProject/Assets/Resources/**/*.asset  (Unity YAML)
Writes: derived/*.json                                             (one file per SO type)
        derived/recipes.md                                         (human-readable)

Serves either road: it's the balance/content spec for a rewrite, and a sanity
check on the Unity import. Output is gitignored -- it's Uken's content.
"""
import json
import pathlib
import re
import sys

import yaml

ROOT = pathlib.Path(__file__).resolve().parent.parent
ASSETS = ROOT / "unity-project/ExportedProject/Assets"
OUT = ROOT / "derived"

# Unity YAML preamble + per-document tags (!u!114 &11400000) aren't valid YAML.
DOC_TAG = re.compile(r"^--- !u!\d+ &\d+.*$", re.M)


def load_unity_yaml(path: pathlib.Path):
    text = path.read_text(errors="ignore")
    text = "\n".join(l for l in text.splitlines() if not l.startswith(("%YAML", "%TAG")))
    text = DOC_TAG.sub("---", text)
    for doc in yaml.safe_load_all(text):
        if isinstance(doc, dict) and "MonoBehaviour" in doc:
            return doc["MonoBehaviour"]
    return None


def resource_type_names() -> list[str]:
    """ResourceType has no explicit values, so ordinal == source order."""
    src = (ROOT / "decompiled/ResourceType.cs").read_text()
    body = src.split("{", 1)[1].rsplit("}", 1)[0]
    return [m.strip().rstrip(",") for m in body.splitlines() if m.strip().rstrip(",")]


def guid_to_script() -> dict[str, str]:
    out = {}
    for meta in ASSETS.rglob("*.cs.meta"):
        g = re.search(r"guid:\s*([0-9a-f]{32})", meta.read_text(errors="ignore"))
        if g:
            out[g.group(1)] = meta.name[:-8]
    return out


def main() -> int:
    if not ASSETS.exists():
        sys.exit(f"missing {ASSETS} -- run ./rebuild.sh first")

    rtypes = resource_type_names()
    g2s = guid_to_script()
    OUT.mkdir(exist_ok=True)

    by_type: dict[str, list] = {}
    for asset in sorted(ASSETS.rglob("*.asset")):
        mb = load_unity_yaml(asset)
        if not mb:
            continue
        guid = (mb.get("m_Script") or {}).get("guid", "")
        kind = g2s.get(guid)
        if not kind:
            continue
        # Drop Unity bookkeeping; keep the game's own fields.
        rec = {k: v for k, v in mb.items() if not k.startswith(("m_", "_"))}
        rec["_asset"] = str(asset.relative_to(ASSETS))
        rec["_name"] = mb.get("m_Name")
        by_type.setdefault(kind, []).append(rec)

    # ResourceType ordinals -> readable names, on the fields that are resource refs.
    def decode(v):
        return rtypes[v] if isinstance(v, int) and 0 <= v < len(rtypes) else v

    for job in by_type.get("JobData", []):
        job["outputItem"] = decode(job.get("outputItem"))
        for inp in job.get("inputItems") or []:
            if isinstance(inp, dict):
                inp["item"] = decode(inp.get("item"))

    # Prefer the designer-facing display name for resources where we have one.
    display = {j["outputItem"]: j.get("name") for j in by_type.get("JobData", []) if j.get("name")}

    for kind, recs in sorted(by_type.items()):
        (OUT / f"{kind}.json").write_text(json.dumps(recs, indent=2, default=str))
        print(f"  {kind:22s} {len(recs):3d} -> derived/{kind}.json")

    # Human-readable recipe table: the heart of the production game.
    lines = ["# Production recipes", "", "Decoded from `JobData` ScriptableObjects.", ""]
    for j in sorted(by_type.get("JobData", []), key=lambda x: str(x.get("_asset"))):
        out_name = j.get("name") or j["outputItem"]
        secs = j.get("baseTime")
        lines.append(f"### {out_name}  (`{j['outputItem']}`)")
        lines.append(f"- base time: **{secs}s**, rate {j.get('baseRate')}, cap {j.get('baseItemCap')}")
        inputs = j.get("inputItems") or []
        if inputs:
            parts = [f"{i['quantity']}× {display.get(i['item'], i['item'])}" for i in inputs if isinstance(i, dict)]
            lines.append(f"- inputs: {', '.join(parts)}")
        else:
            lines.append("- inputs: _none (primary resource)_")
        lines.append("")
    (OUT / "recipes.md").write_text("\n".join(lines))
    print(f"\n  recipes.md             {len(by_type.get('JobData', []))} jobs")
    return 0


if __name__ == "__main__":
    sys.exit(main())
