"""配布してよいファイルだけが入っているかを検査する(許可リスト方式。zip / tar の中も開く)。

python scripts/audit_assets.py            作業ツリー(git 管理下と未追跡)
python scripts/audit_assets.py --staged   ステージした内容
python scripts/audit_assets.py a.zip ...  配布物
"""
import hashlib, io, json, os, re, subprocess, sys, tarfile, zipfile

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
TEXT = {".cs", ".meta", ".md", ".json", ".asmdef", ".shader", ".cginc", ".hlsl", ".uss", ".uxml", ".py", ".yml",
        ".yaml", ".html", ".css", ".js", ".txt", ".sha256"}
TEXT_NAMES = {"LICENSE", ".gitignore", ".gitattributes", ".nojekyll"}
MEDIA = {".jpg", ".png", ".mp4"}   # 由来の台帳に SHA-256 があるものだけ
MAGIC = {b"Vocaloid Motion Data": "VMD", b"Vocaloid Pose Data": "VPD", b"PMX ": "PMX", b"Pmd": "PMD",
         b"Kaydara FBX Binary": "FBX", b"UnityFS": "AssetBundle", b"version https://git-lfs": "Git LFS ポインタ",
         b"%YAML": "Unity のシリアライズ資産", b"HIERARCHY": "BVH", b"glTF": "glTF / VRM"}


def manifest():
    with open(os.path.join(ROOT, "docs", "asset_provenance.json"), encoding="utf-8") as f:
        return json.load(f)


def media_hashes():
    return {m["sha256"] for m in manifest()["media"]}


# 先頭の BOM や空行、コメントの後に置いても、行の形で見つける
UNITY_YAML = re.compile(rb"^[ \t]*(%YAML|--- !u!\d|m_(EditorCurves|RotationCurves|PositionCurves|FloatCurves):)", re.M)
BASE64 = re.compile(rb"[A-Za-z0-9+/]{1500,}|(?:^[ \t\"']*[A-Za-z0-9+/]{60,}={0,2}[\"'+,; \t]*\r?\n){20,}", re.M)


def check(name, data, allowed, errors):
    base = name.replace("\\", "/").replace("!", "/").split("/")[-1]
    ext = os.path.splitext(base)[1].lower()
    head = data[3:] if data.startswith(b"\xef\xbb\xbf") else data
    head = head.lstrip()
    for magic, label in MAGIC.items():
        if head.startswith(magic):
            errors.append(f"{label}: {name}")
            return
    if data[:2] == b"PK" or ext in (".tar", ".gz", ".unitypackage"):
        if ext not in (".zip", ".tar", ".gz"):
            errors.append("許可していないアーカイブ: " + name)
        walk_archive(name, data, allowed, errors)
    elif ext in MEDIA:
        if hashlib.sha256(data).hexdigest() not in allowed:
            errors.append("由来の台帳に無い画像・動画: " + name)
    elif ext not in TEXT and base not in TEXT_NAMES:
        errors.append("許可していない種類: " + name)
    elif b"\0" in data:
        errors.append("テキストのはずがバイナリ: " + name)
    elif UNITY_YAML.search(head):
        errors.append("Unity のシリアライズ資産: " + name)
    elif BASE64.search(data):
        errors.append("埋め込みデータの疑い: " + name)


def walk_archive(name, data, allowed, errors):
    try:
        if data[:2] == b"PK":
            with zipfile.ZipFile(io.BytesIO(data)) as z:
                for n in z.namelist():
                    if not n.endswith("/"):
                        check(f"{name}!{n}", z.read(n), allowed, errors)
        else:
            with tarfile.open(fileobj=io.BytesIO(data)) as t:
                for m in t.getmembers():
                    if m.isfile():
                        check(f"{name}!{m.name}", t.extractfile(m).read(), allowed, errors)
    except (zipfile.BadZipFile, tarfile.TarError):
        errors.append("開けないアーカイブ: " + name)


def git(*args):
    return subprocess.run(["git", "-C", ROOT, *args], capture_output=True, check=True).stdout


def main(argv):
    allowed, errors = media_hashes(), []
    if argv and argv != ["--staged"]:
        for path in argv:
            with open(path, "rb") as f:
                check(os.path.basename(path), f.read(), allowed, errors)
        count = len(argv)
    else:
        staged = argv == ["--staged"]
        out = git("diff", "--cached", "--name-only", "--diff-filter=ACMR", "-z") if staged else git("ls-files", "-co", "--exclude-standard", "-z")
        names = [n for n in out.decode("utf-8").split("\0") if n]
        count = 0
        for n in names:
            full = os.path.join(ROOT, n)
            if not staged and not os.path.isfile(full):
                continue
            if staged:
                data = git("show", ":" + n)
            else:
                with open(full, "rb") as f:
                    data = f.read()
            check(n, data, allowed, errors)
            count += 1
    for e in errors:
        print("NG " + e)
    print(f"{count} 件を検査、問題 {len(errors)} 件")
    return 1 if errors else 0


if __name__ == "__main__":
    sys.exit(main(sys.argv[1:]))
