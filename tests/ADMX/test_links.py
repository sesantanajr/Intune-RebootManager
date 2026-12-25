"""Tests of tools/check_links.py with a small repository of its own."""
import importlib.util
import tempfile
import unittest
from pathlib import Path

TOOL = Path(__file__).resolve().parents[2] / "tools" / "check_links.py"
SPEC = importlib.util.spec_from_file_location("check_links", TOOL)
check_links = importlib.util.module_from_spec(SPEC)
SPEC.loader.exec_module(check_links)

REPO = "https://github.com/sesantanajr/Intune-RebootManager"


class Links(unittest.TestCase):
    def errors(self, text, name="README.md"):
        with tempfile.TemporaryDirectory() as folder:
            root = Path(folder)
            for path, content in {
                "Directory.Build.props": "<Project><PropertyGroup><RmVersion>2.1.0</RmVersion></PropertyGroup></Project>",
                "docs/guide.md": "# Guide\n\n## What's new in 2.0?\n\n## Início rápido (Intune)\n\n```\n## Not a heading\n```\n\n## Again\n\n## Again\n",
                "docs/images/a.png": "",
                "wiki/en-US/Some-Page.md": "# Some page\n\n## Part `one`\n",
                name: text,
            }.items():
                (root / path).parent.mkdir(parents=True, exist_ok=True)
                (root / path).write_text(content, encoding="utf-8")
            return check_links.check_repository(root)

    def test_good_links(self):
        self.assertEqual([], self.errors(f"""# Title
[file](docs/guide.md) [folder](docs) ![picture](docs/images/a.png) [top](#title) <a href="docs/guide.md">html</a>
[heading](docs/guide.md#whats-new-in-20) [accents](docs/guide.md#início-rápido-intune) [second](docs/guide.md#again-1)
[wiki]({REPO}/wiki/Some-Page#part-one) [start]({REPO}/wiki) [on GitHub]({REPO}/blob/main/docs/guide.md#again)
![raw](https://raw.githubusercontent.com/sesantanajr/Intune-RebootManager/main/docs/images/a.png)
[download]({REPO}/releases/download/v2.1.0/Intune-RebootManager-2.1.0.intunewin) [sums]({REPO}/releases/download/v2.1.0/SHA256SUMS.txt)
[elsewhere](https://example.com/x) `[code](missing.md)`
"""))

    def test_every_kind_of_broken_link(self):
        for target in (
            "missing.md", "#nowhere", "docs/guide.md#nowhere", "docs/guide.md#not-a-heading",
            f"{REPO}/wiki/Other-Page", f"{REPO}/wiki/Some-Page#nowhere", f"{REPO}/blob/main/docs/missing.md",
            "https://raw.githubusercontent.com/sesantanajr/Intune-RebootManager/main/docs/images/b.png",
            f"{REPO}/releases/download/v2.0.0/Intune-RebootManager-2.0.0.intunewin",
            f"{REPO}/releases/download/v2.1.0/Intune-RebootManager-2.1.0-x64.intunewin",
        ):
            with self.subTest(target):
                self.assertEqual(1, len(self.errors(f"# Title\n[x]({target})\n")), target)
        self.assertEqual(1, len(self.errors('<img src="docs/images/b.png">')))

    def test_history_keeps_links_to_old_versions(self):
        old = f"[1.0.0]({REPO}/releases/download/v1.0.0/Intune-RebootManager-1.0.0-ARM64.intunewin)"
        self.assertEqual([], self.errors(old, "CHANGELOG.md"))
        self.assertEqual([], self.errors(old, "VALIDATION.md"))

    def test_wiki_pages_link_to_each_other_by_name(self):
        self.assertEqual([], self.errors("[x](Some-Page#part-one)", "wiki/en-US/Home.md"))
        self.assertEqual(1, len(self.errors("[x](Other-Page)", "wiki/en-US/Home.md")))


if __name__ == "__main__":
    unittest.main()
