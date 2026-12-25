"""Checks the links in README files, docs/, wiki/ and .github/ (standard library only, nothing is fetched from the internet).

* Files and folders of the repository, also when the address starts with github.com/<this repository>/blob/main or
  raw.githubusercontent.com, and the headings that a link points to.
* Wiki pages, by name inside the wiki and by address everywhere else.
* Downloads: the version must be the current one (RmVersion in Directory.Build.props) and the file one that the release has.
  CHANGELOG.md and VALIDATION.md may point to older versions.
"""
from __future__ import annotations

import re
import sys
from functools import lru_cache
from pathlib import Path
from urllib.parse import unquote

REPOSITORY = "sesantanajr/Intune-RebootManager"
HISTORY = {"CHANGELOG.md", "VALIDATION.md"}
LINK = re.compile(r"!?\[[^\]]*\]\(([^)\s]+)(?:\s+\"[^\"]*\")?\)|(?:href|src)=\"([^\"]+)\"")
NESTED = re.compile(r"\[!\[[^\]]*\]\(([^)\s]+)\)\]\(([^)\s]+)\)")
CODE = re.compile(r"```.*?```|`[^`\n]*`", re.S)
FENCE = re.compile(r"```.*?```", re.S)
HEADING = re.compile(r"^#{1,6}\s+(.+?)\s*#*\s*$", re.M)


@lru_cache(maxsize=None)
def anchors(file: Path) -> frozenset[str]:
    """The names that GitHub gives to the headings of a file."""
    text = file.read_text(encoding="utf-8")
    names: dict[str, int] = {}
    result = set(re.findall(r"(?:id|name)=\"([^\"]+)\"", text))
    for heading in HEADING.findall(FENCE.sub("", text)):
        plain = re.sub(r"!?\[([^\]]*)\]\([^)]*\)", r"\1", heading)
        name = re.sub(r"[^\w\- ]", "", plain.replace("`", "").replace("*", "").lower()).replace(" ", "-")
        count = names.get(name, 0)
        names[name] = count + 1
        result.add(f"{name}-{count}" if count else name)
    return frozenset(result)


class Checker:
    def __init__(self, root: Path) -> None:
        self.root = root
        self.pages = {p.stem: p for p in (root / "wiki").rglob("*.md")}
        self.version = re.search(r"<RmVersion[^>]*>([^<]+)<", (root / "Directory.Build.props").read_text(encoding="utf-8")).group(1).strip()
        name = f"Intune-RebootManager-{self.version}"
        self.assets = {f"{name}.intunewin", f"{name}-Intune-files.zip", f"{name}-Package.zip", "SHA256SUMS.txt"}

    def file_problem(self, path: Path, anchor: str) -> str | None:
        if not path.exists():
            return "broken link"
        if anchor and path.suffix == ".md" and unquote(anchor) not in anchors(path):
            return "no such heading"
        return None

    def page_problem(self, name: str, anchor: str) -> str | None:
        return self.file_problem(self.pages[name], anchor) if name in self.pages else "wiki page not found"

    def problem(self, file: Path, target: str) -> str | None:
        address, _, anchor = target.partition("#")
        for prefix in (f"https://github.com/{REPOSITORY}/blob/main/", f"https://github.com/{REPOSITORY}/tree/main/",
                       f"https://raw.githubusercontent.com/{REPOSITORY}/main/"):
            if address.startswith(prefix):
                return self.file_problem(self.root / unquote(address[len(prefix):]), anchor)
        wiki = f"https://github.com/{REPOSITORY}/wiki/"
        if address.startswith(wiki):
            return self.page_problem(unquote(address[len(wiki):]), anchor)
        download = f"https://github.com/{REPOSITORY}/releases/download/"
        if address.startswith(download) and file.name not in HISTORY:
            version, _, asset = address[len(download):].partition("/")
            return None if version == f"v{self.version}" and asset in self.assets else f"not a file of version {self.version}"
        if re.match(r"[a-z][a-z0-9+.-]*:", target):
            return None
        if not address:
            return self.file_problem(file, anchor)
        if self.root / "wiki" in file.parents and "/" not in address and "." not in address:
            return self.page_problem(address, anchor)
        return self.file_problem((file.parent / unquote(address)).resolve(), anchor)

    def check(self, file: Path) -> list[str]:
        text = CODE.sub("", file.read_text(encoding="utf-8"))
        targets = [t for pair in NESTED.findall(text) for t in pair]
        targets += [a or b for a, b in LINK.findall(NESTED.sub("", text))]
        found = ((t, self.problem(file, t)) for t in targets)
        return [f"{file.relative_to(self.root).as_posix()}: {p}: {t}" for t, p in found if p]


def files(root: Path) -> list[Path]:
    return [*root.glob("*.md"), *(f for folder in ("docs", "wiki", ".github") for f in (root / folder).rglob("*.md"))]


def check_repository(root: Path) -> list[str]:
    checker = Checker(root.resolve())
    return [e for f in files(checker.root) for e in checker.check(f)]


def main() -> int:
    root = Path(__file__).resolve().parents[1]
    errors = check_repository(root)
    for e in errors:
        print(e)
    print(f"{len(files(root))} Markdown files checked, {len(errors)} broken links.")
    return 1 if errors else 0


if __name__ == "__main__":
    sys.exit(main())
