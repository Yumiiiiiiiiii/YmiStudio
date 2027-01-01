"""公開中の GitHub Release の添付をすべて取得して検査し、SHA-256 を確かめる。gh コマンドが必要。

python scripts/verify_release_contents.py <owner/repo>
"""
import hashlib, os, subprocess, sys, tempfile
import audit_assets as audit


def gh(*args):
    return subprocess.run(["gh", *args], capture_output=True, check=True, text=True, encoding="utf-8").stdout


def main(argv):
    repo = argv[0]
    allowed, errors, count = audit.media_hashes(), [], 0
    with tempfile.TemporaryDirectory() as tmp:
        for tag in gh("api", f"repos/{repo}/releases", "--paginate", "--jq", ".[].tag_name").split():
            folder = os.path.join(tmp, tag)
            gh("release", "download", tag, "-R", repo, "-D", folder)
            for name in sorted(os.listdir(folder)):
                path = os.path.join(folder, name)
                with open(path, "rb") as f:
                    data = f.read()
                audit.check(f"{tag}/{name}", data, allowed, errors)
                count += 1
                if name.endswith(".zip") and not os.path.isfile(path + ".sha256"):
                    errors.append(f"SHA-256 の添付が無い: {tag}/{name}")
                elif os.path.isfile(path + ".sha256"):
                    with open(path + ".sha256", encoding="utf-8") as f:
                        if f.read().split()[0] != hashlib.sha256(data).hexdigest():
                            errors.append(f"SHA-256 が違う: {tag}/{name}")
    for e in errors:
        print("NG " + e)
    print(f"Release の添付 {count} 件を検査、問題 {len(errors)} 件")
    return 1 if errors else 0


if __name__ == "__main__":
    sys.exit(main(sys.argv[1:]))
