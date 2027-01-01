"""パッケージを検査して、VPM用のzip(ルートに package.json)と SHA-256 を作る。

python scripts/build_package.py [--tag v0.5.0] [--check-only]
"""
import argparse, hashlib, json, os, re, subprocess, sys, zipfile

import audit_assets

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
ID = "com.ymii.ymi-studio"
PACKAGE = os.path.join(ROOT, "Packages", ID)
REPO = "Yumiiiiiiiiii/YmiStudio"
FORBIDDEN = {".vmd", ".vpd", ".pmx", ".pmd", ".pmm", ".wav", ".mp3", ".ogg", ".fbx", ".blend", ".unitypackage",
             ".dll", ".exe", ".zip", ".psd", ".log", ".env", ".pem", ".key", ".pfx"}
FORBIDDEN_DIRS = {"library", "temp", "logs", "obj", "usersettings", "ymiphotos", "ymiphotostudiodata"}
PATTERNS = {
    "GitHub token": r"gh[pousr]_[A-Za-z0-9]{30,}|github_pat_[A-Za-z0-9_]{30,}",
    "API key": r"sk-[A-Za-z0-9_\-]{24,}|AKIA[0-9A-Z]{16}|AIza[0-9A-Za-z_\-]{30,}",
    "private key": r"-----BEGIN [A-Z ]*PRIVATE KEY-----",
    "local user path": r"[A-Za-z]:[\\/]+Users[\\/]+[A-Za-z0-9]|/home/[a-z][a-z0-9_-]+/|/Users/[A-Za-z]+/",
    "personal mail": r"[A-Za-z0-9._%+-]+@(gmail|yahoo|outlook|hotmail|icloud)\.[a-z.]+",
}


def files(folder):
    for base, dirs, names in os.walk(folder):
        dirs[:] = sorted(d for d in dirs if d != "__pycache__")
        for name in sorted(names):
            full = os.path.join(base, name)
            yield full, os.path.relpath(full, folder).replace(os.sep, "/")


def published_files():
    """git 管理下(まだ無ければ全ファイルから除外指定を引いたもの)。"""
    try:
        out = subprocess.run(["git", "-C", ROOT, "ls-files", "-co", "--exclude-standard", "-z"], capture_output=True, check=True).stdout
        return [p for p in out.decode("utf-8").split("\0") if p]
    except (OSError, subprocess.CalledProcessError):
        return [r for _, r in files(ROOT) if not r.startswith(("_verify/", "internal-docs/", "dist/", ".git/"))]


def validate(tag=None):
    errors = []
    with open(os.path.join(PACKAGE, "package.json"), encoding="utf-8") as f:
        manifest = json.load(f)
    for key in ("name", "displayName", "version", "unity", "description", "author", "license", "dependencies"):
        if not manifest.get(key):
            errors.append(f"package.json: {key} がありません")
    if manifest.get("name") != ID:
        errors.append("package.json: name が違います")
    version = manifest.get("version", "")
    if not re.fullmatch(r"\d+\.\d+\.\d+(-[0-9A-Za-z.-]+)?", version):
        errors.append(f"package.json: version が SemVer ではありません: {version}")
    if tag and tag != "v" + version:
        errors.append(f"タグ {tag} と package.json の version {version} が一致しません")
    for name, value in manifest.get("dependencies", {}).items():
        if not re.fullmatch(r"\d+\.\d+\.\d+", value):
            errors.append(f"dependencies は版を固定してください: {name} {value}")
    with open(os.path.join(PACKAGE, "CHANGELOG.md"), encoding="utf-8") as f:
        if f"## {version}" not in f.read():
            errors.append(f"CHANGELOG.md に {version} の項目がありません")

    guids = {}
    for full, rel in files(PACKAGE):
        parts = rel.split("/")
        hidden = any(p.endswith("~") or p.startswith(".") for p in parts)
        if rel.endswith(".meta"):
            if not os.path.exists(full[:-5]):
                errors.append("本体の無い .meta: " + rel)
            with open(full, encoding="utf-8") as f:
                found = re.search(r"^guid: ([0-9a-f]{32})", f.read(), re.M)
            if not found:
                errors.append("GUID が読めません: " + rel)
            elif found[1] in guids:
                errors.append(f"GUID の重複: {rel} / {guids[found[1]]}")
            else:
                guids[found[1]] = rel
        elif not hidden:
            path = full
            while path != PACKAGE:
                if not os.path.exists(path + ".meta"):
                    errors.append(".meta がありません: " + os.path.relpath(path, PACKAGE))
                path = os.path.dirname(path)
        if rel.endswith((".asmdef", ".json")):
            try:
                with open(full, encoding="utf-8-sig") as f:
                    json.load(f)
            except ValueError as e:
                errors.append(f"JSON が壊れています: {rel}: {e}")

    # Markdown の相対リンク切れ
    for rel in published_files():
        if rel.endswith(".md") and os.path.isfile(os.path.join(ROOT, rel)):
            with open(os.path.join(ROOT, rel), encoding="utf-8") as f:
                for link in re.findall(r"\]\(([^)#?]+)[^)]*\)", f.read()):
                    if "://" not in link and not os.path.exists(os.path.join(ROOT, os.path.dirname(rel), link.replace("%20", " "))):
                        errors.append(f"リンク切れ: {rel} -> {link}")

    for rel in published_files():
        full = os.path.join(ROOT, rel)
        if not os.path.isfile(full):
            continue
        parts = rel.lower().split("/")
        if os.path.splitext(rel)[1].lower() in FORBIDDEN or set(parts[:-1]) & FORBIDDEN_DIRS:
            errors.append("公開してはいけない種類のファイル: " + rel)
        if os.path.getsize(full) > 8 << 20:
            errors.append("大きすぎるファイル: " + rel)
            continue
        with open(full, "rb") as f:
            text = f.read().decode("utf-8", "ignore")
        for label, pattern in PATTERNS.items():
            if re.search(pattern, text):
                errors.append(f"{label} らしき文字列: {rel}")
    return manifest, sorted(set(errors))


def build(manifest):
    version = manifest["version"]
    dist = os.path.join(ROOT, "dist")
    os.makedirs(dist, exist_ok=True)
    name = f"{ID}-{version}.zip"
    url = f"https://github.com/{REPO}/releases/download/v{version}/{name}"
    released = dict(manifest, url=url)
    target = os.path.join(dist, name)
    # git が無視しているファイルは、パッケージのフォルダにあっても入れない
    published = {os.path.normcase(os.path.join(ROOT, p)) for p in published_files()}
    with zipfile.ZipFile(target, "w", zipfile.ZIP_DEFLATED) as z:
        for full, rel in files(PACKAGE):
            if os.path.normcase(full) not in published:
                continue
            # テストは配らない(テスト機能の無いプロジェクトでコンパイルに失敗しないように)
            if rel == "Tests.meta" or rel.startswith("Tests/"):
                continue
            if rel == "package.json":
                data = (json.dumps(released, ensure_ascii=False, indent=2) + "\n").encode()
            else:
                with open(full, "rb") as f:
                    data = f.read()
                if not rel.endswith((".png", ".jpg")):
                    data = data.replace(b"\r\n", b"\n")
            info = zipfile.ZipInfo(rel, (2020, 1, 1, 0, 0, 0))
            info.compress_type = zipfile.ZIP_DEFLATED
            info.external_attr = 0o644 << 16
            z.writestr(info, data)
    with open(target, "rb") as f:
        archive = f.read()
    problems = []
    audit_assets.check(name, archive, audit_assets.media_hashes(), problems)
    if problems:
        os.remove(target)
        raise SystemExit("\n".join("ERROR " + p for p in problems))
    digest = hashlib.sha256(archive).hexdigest()
    with open(target + ".sha256", "w", newline="\n") as f:
        f.write(f"{digest}  {name}\n")
    with zipfile.ZipFile(target) as z:
        assert z.testzip() is None and json.loads(z.read("package.json"))["url"] == url
    print(f"{target}\nsha256 {digest}")


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("--tag")
    parser.add_argument("--check-only", action="store_true")
    args = parser.parse_args()
    manifest, errors = validate(args.tag)
    for e in errors:
        print("ERROR", e)
    if errors:
        sys.exit(1)
    print("検査OK")
    if not args.check_only:
        build(manifest)


if __name__ == "__main__":
    sys.stdout.reconfigure(encoding="utf-8")
    main()
