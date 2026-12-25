"""Tests of tools/build_wiki.py, which writes the wiki pages that have their source in the repository."""
import sys
import tempfile
import unittest
from pathlib import Path

sys.path.insert(0, str(Path(__file__).resolve().parents[2] / "tools"))
import build_wiki  # noqa: E402

BLOB = "https://github.com/sesantanajr/Intune-RebootManager/blob/main/"
RAW = "https://raw.githubusercontent.com/sesantanajr/Intune-RebootManager/main/"
PAGES = {
    "docs/en-US/GUIDE.md": ("wiki/en-US/The-Guide.md", "The guide"),
    "docs/pt-BR/GUIA.md": ("wiki/pt-BR/O-Guia.md", "O guia"),
}


class Wiki(unittest.TestCase):
    def setUp(self):
        folder = tempfile.TemporaryDirectory()
        self.addCleanup(folder.cleanup)
        self.root = Path(folder.name)
        for path, text in {
            "docs/en-US/GUIDE.md": "# Guide for the repository\n\nPortuguese: [Guia](../pt-BR/GUIA.md#fim)\n",
            "docs/pt-BR/GUIA.md": "# Guia\n",
            "docs/images/a.png": "",
            "docs/adr/0001.md": "",
            "wiki/en-US/Logs.md": "",
            "wiki/pt-BR/Inicio.md": "",
            "README.md": "",
        }.items():
            (self.root / path).parent.mkdir(parents=True, exist_ok=True)
            (self.root / path).write_text(text, encoding="utf-8")

    def convert(self, text):
        return build_wiki.convert(self.root, "docs/en-US/GUIDE.md", text, "The guide", PAGES)

    def test_links_work_in_the_wiki(self):
        for source, expected in {
            "[a](../../wiki/en-US/Logs.md#files)": "[a](Logs#files)",
            "[a](../pt-BR/GUIA.md#fim)": "[a](O-Guia#fim)",
            "![a](../images/a.png)": f"![a]({RAW}docs/images/a.png)",
            "[a](../../README.md#download)": f"[a]({BLOB}README.md#download)",
            "[a](../adr)": f"[a]({BLOB.replace('blob', 'tree')}docs/adr)",
            "[a](#here)": "[a](#here)",
            "[a](https://example.com/b.md)": "[a](https://example.com/b.md)",
            "`[a](../../README.md)`": "`[a](../../README.md)`",
            "```\n[a](../../README.md)\n```": "```\n[a](../../README.md)\n```",
        }.items():
            with self.subTest(source):
                self.assertEqual(f"# The guide\n\n{expected}\n", self.convert(f"# Guide for the repository\n\n{source}\n"))

    def test_check_finds_pages_that_are_not_up_to_date(self):
        self.assertEqual(["wiki/en-US/The-Guide.md", "wiki/pt-BR/O-Guia.md"], build_wiki.build(self.root, PAGES, check=True))
        self.assertFalse((self.root / "wiki/en-US/The-Guide.md").exists())
        self.assertEqual(["wiki/en-US/The-Guide.md", "wiki/pt-BR/O-Guia.md"], build_wiki.build(self.root, PAGES, check=False))
        self.assertEqual([], build_wiki.build(self.root, PAGES, check=True))
        self.assertIn("[Guia](O-Guia#fim)", (self.root / "wiki/en-US/The-Guide.md").read_text(encoding="utf-8"))

    def test_pages_of_this_repository_are_up_to_date(self):
        self.assertEqual([], build_wiki.build(Path(__file__).resolve().parents[2], build_wiki.PAGES, check=True))


if __name__ == "__main__":
    unittest.main()
