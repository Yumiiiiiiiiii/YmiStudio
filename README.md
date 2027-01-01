# Ymi Studio

A Unity-based photo, video and MMD studio for VRChat avatars with MCP integration.

- Photos and videos of one or two humanoid avatars inside the Unity editor, using copies so the originals are not modified
- MMD motion (VMD / VPD), face, lip, camera and light files, retargeted to Humanoid avatars
- PMX / PMD preview with Ymi Motion Physics, an original C# rigid-body solver (no Bullet; does not behave identically to MMD)
- A built-in MCP server (Streamable HTTP, localhost only, off by default) so AI clients can operate the studio
- Distributed as a VPM package for VCC and ALCOM

![Frames from a render made with this tool](site/media/sheet.jpg)

## Install
Add this repository to VCC or ALCOM, then add **Ymi Studio** to your project (Unity 2022.3):

```
https://yumiiiiiiiiii.github.io/YmiStudio/index.json
```

Page: https://yumiiiiiiiiii.github.io/YmiStudio/

The UI and most documentation are in Japanese.

## Documentation
| | |
|---|---|
| User manual (Japanese) | [package README](Packages/com.ymii.ymi-studio/README.md), [manual](Packages/com.ymii.ymi-studio/Documentation~/MANUAL.md), [video](Packages/com.ymii.ymi-studio/Documentation~/VIDEO_MANUAL.md) |
| MMD support table | [docs/MMD_COMPATIBILITY.md](docs/MMD_COMPATIBILITY.md) |
| Asset provenance and audit | [docs/ASSET_PROVENANCE.md](docs/ASSET_PROVENANCE.md), [docs/ASSET_AUDIT_REPORT.md](docs/ASSET_AUDIT_REPORT.md) |
| MCP setup / specification | [docs/MCP_SETUP.md](docs/MCP_SETUP.md), [docs/MCP_SPECIFICATION.md](docs/MCP_SPECIFICATION.md) |
| Design | [docs/ARCHITECTURE.md](docs/ARCHITECTURE.md) |
| Test results / known issues | [docs/TEST_RESULTS.md](docs/TEST_RESULTS.md), [docs/KNOWN_ISSUES.md](docs/KNOWN_ISSUES.md) |
| Release | [docs/VPM_SETUP.md](docs/VPM_SETUP.md), [docs/RELEASE_CHECKLIST.md](docs/RELEASE_CHECKLIST.md) |

## Development
```
python scripts/build_package.py --check-only
python -m unittest discover -s scripts -p "test_*.py"
```
Unity tests are in `Packages/com.ymii.ymi-studio/Tests` (add the package to `testables` in a project's manifest).

## License
MIT for the code. No avatar data, models, motions, audio or third-party shaders are included. The demo video and images under `site/media` show the avatar [Yueno by ChipieRupi](https://chipierupi.booth.pm/items/9475368) (©ChipieRupi), which is not made by the author of this tool; they are **not** covered by the MIT license and may not be reused. Not affiliated with VRChat.
