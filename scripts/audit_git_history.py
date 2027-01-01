"""全ブランチ・全タグの全 blob を audit_assets と同じ規則で検査する。

python scripts/audit_git_history.py [リポジトリ]
画像・動画は、台帳の media と history_media のどちらにも無いものを失敗にする。
"""
import subprocess, sys
import audit_assets as audit


def main(argv):
    repo = argv[0] if argv else audit.ROOT
    def git(*args, **kw):
        return subprocess.run(["git", "-C", repo, *args], capture_output=True, check=True, **kw).stdout
    manifest = audit.manifest()
    allowed = {m["sha256"] for m in manifest["media"] + manifest.get("history_media", [])}
    # 同じ内容が別の名前でも置かれるので、すべてのコミットの (内容, 名前) の組を調べる
    entries = set()
    for commit in git("rev-list", "--all").decode().split():
        for record in git("ls-tree", "-r", "-z", commit).decode("utf-8").split("\0"):
            if record:
                meta, path = record.split("\t", 1)
                if meta.split()[1] == "blob":
                    entries.add((meta.split()[2], path))
    errors, contents = [], {}
    for obj, path in sorted(entries):
        if obj not in contents:
            contents[obj] = git("cat-file", "blob", obj)
        audit.check(path, contents[obj], allowed, errors)
    count = len(contents)
    for e in errors:
        print("NG " + e)
    print(f"履歴の blob {count} 件を検査、問題 {len(errors)} 件")
    return 1 if errors else 0


if __name__ == "__main__":
    sys.exit(main(sys.argv[1:]))
