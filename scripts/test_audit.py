import contextlib, io, os, subprocess, sys, tempfile, unittest, zipfile
import audit_assets as audit
import audit_git_history as history


def problems(name, data):
    errors = []
    audit.check(name, data, set(), errors)
    return errors


def zipped(name, data):
    buffer = io.BytesIO()
    with zipfile.ZipFile(buffer, "w") as z:
        z.writestr(name, data)
    return buffer.getvalue()


class AuditTest(unittest.TestCase):
    def test_allows_source_and_license(self):
        self.assertEqual([], problems("a.zip", zipped("LICENSE", b"MIT")))
        self.assertEqual([], problems("Editor/A.cs", b"class A {}"))

    def test_rejects_purchased_kinds_even_renamed_or_nested(self):
        clip = b"%YAML 1.1\n--- !u!74 &7400000\nAnimationClip:\n"
        for name, data in [("a.anim", b"x"), ("pose.txt", clip), ("m.json", b"Vocaloid Motion Data 0002"),
                           ("x.cs", b"PMX \x00"), ("p.jpg", b"\xff\xd8\xff"), ("blob.cs", b'"' + b"A" * 2000 + b'"')]:
            self.assertTrue(problems(name, data), name)
        self.assertTrue(problems("a.zip", zipped("inner.zip", zipped("m.fbx", b"x"))))

    def test_rejects_disguised_text(self):
        clip = b"--- !u!74 &7400000\nAnimationClip:\n"
        wrapped = b"".join(b"A" * 76 + b"\n" for _ in range(30))
        for name, data in [("a.txt", b"\xef\xbb\xbf\n%YAML 1.1\n" + clip), ("b.md", b"# memo\n" + clip),
                           ("e.json", b"AnimationClip:\n  m_EditorCurves:\n"), ("x.meta", b"# memo\n" + clip),
                           ("c.py", b'D = "' + b"A" * 2000 + b'"'), ("d.txt", wrapped)]:
            self.assertTrue(problems(name, data), name)
        self.assertEqual([], problems("A.cs.meta", b"fileFormatVersion: 2\nguid: 0\n"))

    def test_history_checks_every_name_of_the_same_content(self):
        with tempfile.TemporaryDirectory() as repo:
            def git(*args):
                subprocess.run(["git", "-C", repo, "-c", "user.name=t", "-c", "user.email=t@t", *args], check=True, capture_output=True)
            git("init")
            for name in ("a.txt", "a.anim"):
                with open(os.path.join(repo, name), "wb") as f:
                    f.write(b"same")
            git("add", ".")
            git("commit", "-m", "x")
            with contextlib.redirect_stdout(io.StringIO()) as out:
                self.assertEqual(1, history.main([repo]))
            self.assertIn("a.anim", out.getvalue())


if __name__ == "__main__":
    unittest.main()
