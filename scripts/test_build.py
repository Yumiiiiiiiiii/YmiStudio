import json, os, shutil, sys, tempfile, unittest, zipfile
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import build_listing, build_package


class BuildTests(unittest.TestCase):
    def test_package_passes_validation_and_zip_has_manifest_at_root(self):
        manifest, errors = build_package.validate("v" + self.version())
        self.assertEqual([], errors)
        build_package.build(manifest)
        path = os.path.join(build_package.ROOT, "dist", f"{build_package.ID}-{manifest['version']}.zip")
        with zipfile.ZipFile(path) as z:
            names = z.namelist()
        self.assertIn("package.json", names)
        self.assertFalse([n for n in names if n.startswith("Tests")])
        self.assertIn("Editor/Ymi.PhotoStudio.Editor.asmdef", names)
        folder = tempfile.mkdtemp()
        try:
            shutil.copy(path, folder)
            listing = build_listing.build(folder)
        finally:
            shutil.rmtree(folder)
        entry = listing["packages"][build_package.ID]["versions"][manifest["version"]]
        self.assertEqual(64, len(entry["zipSHA256"]))

    def test_listing_refuses_to_lose_or_rewrite_published_versions(self):
        def listing(**versions):
            return {"id": "i", "url": "u", "packages": {
                name: {"versions": {v: {"url": "z", "zipSHA256": h} for v, h in found.items()}}
                for name, found in versions.items()}}
        studio, hair = "com.ymii.ymi-studio", "com.ymi.hair-fitter"
        old = listing(**{studio: {"1.0.0": "a"}, hair: {"1.0.0": "b"}})
        self.assertEqual([], build_listing.verify(old, old))
        self.assertEqual([], build_listing.verify(listing(**{studio: {"1.0.0": "a", "1.1.0": "c"}, hair: {"1.0.0": "b"}}), old))
        self.assertTrue(build_listing.verify(listing(**{studio: {"1.0.0": "a"}}), old))
        self.assertTrue(build_listing.verify(listing(**{studio: {"1.1.0": "c"}, hair: {"1.0.0": "b"}}), old))
        self.assertTrue(build_listing.verify(listing(**{studio: {"1.0.0": "x"}, hair: {"1.0.0": "b"}}), old))
        self.assertTrue(build_listing.verify(dict(old, id="other"), old))
        # 取り下げは許可できるが、書き換えは許可しても通さない。まだ公開前のパッケージは妨げない
        self.assertEqual([], build_listing.verify(listing(**{studio: {"1.0.0": "a"}}), old, True))
        self.assertTrue(build_listing.verify(listing(**{studio: {"1.0.0": "x"}}), old, True))
        self.assertEqual([], build_listing.verify(listing(**{studio: {"1.0.0": "a"}}), listing(**{studio: {"1.0.0": "a"}})))

    def test_wrong_tag_is_rejected(self):
        self.assertTrue(build_package.validate("v9.9.9")[1])

    @staticmethod
    def version():
        with open(os.path.join(build_package.PACKAGE, "package.json"), encoding="utf-8") as f:
            return json.load(f)["version"]


if __name__ == "__main__":
    unittest.main()
