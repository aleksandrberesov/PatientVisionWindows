"""Merge string catalogs (shared/i18n/<lang>.json) by key union.

Usage:
    python tools/merge_i18n.py TARGET_I18N_DIR SOURCE_I18N_DIR [SOURCE_I18N_DIR ...]

Keys missing from the target are added; keys whose text differs are reported and the target wins
(pass --prefer-source to take the source text instead). Output keeps keys sorted for stable diffs.
"""
import json
import os
import sys


def load(path):
    if not os.path.exists(path):
        return {}
    with open(path, encoding="utf-8-sig") as f:
        return json.load(f)


def main(argv):
    prefer_source = "--prefer-source" in argv
    args = [a for a in argv if not a.startswith("--")]
    if len(args) < 2:
        print(__doc__)
        return 2
    target, sources = args[0], args[1:]
    langs = set()
    for d in [target] + sources:
        if os.path.isdir(d):
            langs |= {f[:-5] for f in os.listdir(d) if f.endswith(".json")}
    conflicts = 0
    for lang in sorted(langs):
        tpath = os.path.join(target, lang + ".json")
        merged = load(tpath)
        added = 0
        for src in sources:
            for k, v in load(os.path.join(src, lang + ".json")).items():
                if k not in merged:
                    merged[k] = v
                    added += 1
                elif merged[k] != v:
                    conflicts += 1
                    print(f"conflict [{lang}] {k}: target={merged[k]!r} source={v!r}")
                    if prefer_source:
                        merged[k] = v
        with open(tpath, "w", encoding="utf-8", newline="\n") as f:
            json.dump(dict(sorted(merged.items())), f, ensure_ascii=False, indent=2)
            f.write("\n")
        print(f"{lang}: {len(merged)} keys ({added} added)")
    return 1 if conflicts and not prefer_source else 0


if __name__ == "__main__":
    sys.exit(main(sys.argv[1:]))
