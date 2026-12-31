"""すべてのリリースの zip から VPM の index.json を作る(過去の版を消さない)。

python scripts/build_listing.py <zipを置いたフォルダ> <出力する index.json>
"""
import hashlib, json, os, sys, zipfile

LISTING = {
    "name": "Ymi Studio",
    "id": "com.ymii.vpm",
    "url": "https://yumiiiiiiiiii.github.io/YmiStudio/index.json",
    "author": "Ymii",
}


def build(folder):
    packages = {}
    for name in sorted(os.listdir(folder)):
        if not name.endswith(".zip"):
            continue
        path = os.path.join(folder, name)
        with zipfile.ZipFile(path) as z:
            manifest = json.loads(z.read("package.json"))
        with open(path, "rb") as f:
            manifest["zipSHA256"] = hashlib.sha256(f.read()).hexdigest()
        if not manifest.get("url", "").endswith("/" + name):
            raise SystemExit(f"{name}: package.json の url がファイル名と一致しません")
        versions = packages.setdefault(manifest["name"], {"versions": {}})["versions"]
        if manifest["version"] in versions:
            raise SystemExit(f"同じ版が2つあります: {manifest['version']}")
        versions[manifest["version"]] = manifest
    if not packages:
        raise SystemExit("zip がありません")
    return dict(LISTING, packages=packages)


if __name__ == "__main__":
    listing = build(sys.argv[1])
    with open(sys.argv[2], "w", encoding="utf-8", newline="\n") as f:
        json.dump(listing, f, ensure_ascii=False, indent=2)
    print({k: list(v["versions"]) for k, v in listing["packages"].items()})
