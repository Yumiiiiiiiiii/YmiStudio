"""すべてのリリースの zip から VPM の index.json を作る(過去の版を消さない)。

python scripts/build_listing.py <zipを置いたフォルダ> <出力する index.json>
"""
import argparse, hashlib, json, os, sys, zipfile

# 一覧に載せるパッケージと、その zip を配る GitHub リポジトリ。ほかのツールはここに足す。
PACKAGES = {
    "com.ymii.ymi-studio": "Yumiiiiiiiiii/YmiStudio",
    "com.ymi.hair-fitter": "Yumiiiiiiiiii/YmiHairFitter",
}

LISTING = {
    "name": "Ymi VPM Repository",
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
        repo = PACKAGES.get(manifest.get("name"))
        if repo is None:
            raise SystemExit(f"{name}: 一覧に載せる対象ではありません: {manifest.get('name')}")
        if not manifest["url"].startswith(f"https://github.com/{repo}/releases/download/"):
            raise SystemExit(f"{name}: url が {repo} のReleaseではありません")
        versions = packages.setdefault(manifest["name"], {"versions": {}})["versions"]
        if manifest["version"] in versions:
            raise SystemExit(f"同じ版が2つあります: {manifest['version']}")
        versions[manifest["version"]] = manifest
    if not packages:
        raise SystemExit("zip がありません")
    return dict(LISTING, packages=packages)


def verify(listing, previous, allow_removal=False):
    """公開中の版が1つも消えたり変わったりしていないことを確かめる。allow_removal は取り下げだけを許す。"""
    errors = []
    for key in ("id", "url"):
        if previous and previous.get(key) != listing[key]:
            errors.append(f"一覧の {key} が変わっています")
    for name, package in (previous or {}).get("packages", {}).items():
        for version, old in package["versions"].items():
            new = listing["packages"].get(name, {}).get("versions", {}).get(version)
            if new is None:
                if not allow_removal:
                    errors.append(f"公開中の版が消えます: {name} {version}")
            elif (new["url"], new["zipSHA256"]) != (old["url"], old["zipSHA256"]):
                errors.append(f"公開中の版が書き換わります: {name} {version}")
    return errors


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("folder")
    parser.add_argument("output")
    parser.add_argument("--previous", help="公開中の index.json")
    parser.add_argument("--allow-removal", action="store_true", help="版の取り下げを意図している場合だけ")
    args = parser.parse_args()
    listing = build(args.folder)
    previous = None
    if args.previous:
        with open(args.previous, encoding="utf-8") as f:
            previous = json.load(f)
    errors = verify(listing, previous, args.allow_removal)
    if errors:
        raise SystemExit("\n".join(errors))
    with open(args.output, "w", encoding="utf-8", newline="\n") as f:
        json.dump(listing, f, ensure_ascii=False, indent=2)
    print({k: list(v["versions"]) for k, v in listing["packages"].items()})


if __name__ == "__main__":
    main()
