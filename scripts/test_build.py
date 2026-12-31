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

    def test_wrong_tag_is_rejected(self):
        self.assertTrue(build_package.validate("v9.9.9")[1])

    @staticmethod
    def version():
        with open(os.path.join(build_package.PACKAGE, "package.json"), encoding="utf-8") as f:
            return json.load(f)["version"]


if __name__ == "__main__":
    unittest.main()
