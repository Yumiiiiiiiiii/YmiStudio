"""由来の台帳を確かめる。

python scripts/check_asset_provenance.py
    台帳の画像・動画の SHA-256 と、ポーズや表情を定義するソースが台帳にあることを確認する。
python scripts/check_asset_provenance.py --local <Unityプロジェクト>
    手元の購入素材と、内容(SHA-256)と GUID が一致するファイルが無いことを確認する。CI では使わない。
"""
import hashlib, os, re, sys
import audit_assets as audit

# ポーズ・動き・表情・カメラ・テンプレートらしい数値定義を持つソースの名前
# 名前が違っても、数値を直接並べた定義が多いソースは台帳に載せる
LITERAL = re.compile(rb"(?:new (?:Vector3|Quaternion|Keyframe)|\bV)\(\s*-?\d")
MANY = 30
PRESET = re.compile(r"(Pose|Hand|Expression|Motion|Performance|Content|Duo|Face|Preset|Library|Mannequin|MmdSample)[\w.]*\.cs$")
OWN = ("com.ymii.ymi-studio", "com.ymi.hair-fitter")


def read(path):
    with open(path, "rb") as f:
        return f.read()


def published():
    return [n for n in audit.git("ls-files", "-co", "--exclude-standard", "-z").decode("utf-8").split("\0")
            if n and os.path.isfile(os.path.join(audit.ROOT, n))]


def local(project):
    hashes, guids = {}, {}
    roots = [os.path.join(project, "Assets")] + [os.path.join(project, "Packages", d)
             for d in os.listdir(os.path.join(project, "Packages")) if d not in OWN]
    for root in roots:
        for base, _, names in os.walk(root):
            for name in names:
                path = os.path.join(base, name)
                data = read(path)
                if name.endswith(".meta"):
                    m = re.search(rb"^guid: ([0-9a-f]{32})", data, re.M)
                    if m:
                        guids[m[1]] = path
                elif data:
                    hashes[hashlib.sha256(data).hexdigest()] = path
    errors = []
    for n in published():
        data = read(os.path.join(audit.ROOT, n))
        if data and hashlib.sha256(data).hexdigest() in hashes:
            errors.append(f"手元の素材と同じ内容: {n}")
        errors += [f"手元の素材の GUID: {n}" for g in re.findall(rb"guid: ([0-9a-f]{32})", data) if g in guids]
    print(f"照合元: ファイル {len(hashes)}、GUID {len(guids)}")
    return errors


def main(argv):
    if argv[:1] == ["--local"]:
        errors = local(argv[1])
    else:
        manifest = audit.manifest()
        errors = []
        listed = {s for a in manifest["assets"] for s in a["sources"]}
        for n in published():
            if n.startswith("Packages/") and "/Editor/" in n and "/Tests/" not in n and n.endswith(".cs") and n not in listed \
                    and (PRESET.search(n) or len(LITERAL.findall(read(os.path.join(audit.ROOT, n)))) >= MANY):
                errors.append("台帳に無い定義ソース: " + n)
        errors += ["台帳のソースが無い: " + s for s in sorted(listed) if not os.path.isfile(os.path.join(audit.ROOT, s))]
        for m in manifest["media"]:
            path = os.path.join(audit.ROOT, m["path"])
            if not os.path.isfile(path) or hashlib.sha256(read(path)).hexdigest() != m["sha256"]:
                errors.append("台帳と違う画像・動画: " + m["path"])
        errors += ["配布しない分類が台帳にある: " + a["name"] for a in manifest["assets"] if a["class"] not in ("A", "C")]
    for e in errors:
        print("NG " + e)
    print(f"問題 {len(errors)} 件")
    return 1 if errors else 0


if __name__ == "__main__":
    sys.exit(main(sys.argv[1:]))
