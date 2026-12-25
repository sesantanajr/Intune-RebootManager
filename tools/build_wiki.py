"""Writes the wiki pages that have their source in the repository, so that no text is kept twice.

Wiki pages cannot use paths of the repository: links to files become links to GitHub, links to wiki pages use the page name, and
images come from the main branch.

    python tools/build_wiki.py           writes the pages
    python tools/build_wiki.py --check   fails when a page is not up to date (used in CI)
"""
from __future__ import annotations

import posixpath
import re
import sys
from pathlib import Path

REPOSITORY = "sesantanajr/Intune-RebootManager"
PAGES = {
    "ARCHITECTURE.md": ("wiki/en-US/Architecture.md", "Architecture"),
    "docs/pt-BR/ARQUITETURA.md": ("wiki/pt-BR/Arquitetura.md", "Arquitetura"),
    "docs/en-US/DEPLOYMENT-GUIDE.md": ("wiki/en-US/Intune-Deployment-Step-by-Step.md", "Intune deployment step by step"),
    "docs/pt-BR/GUIA-DE-IMPLANTACAO.md": ("wiki/pt-BR/Implantacao-no-Intune-Passo-a-Passo.md", "Implantação no Intune passo a passo"),
    "KNOWN_LIMITATIONS.md": ("wiki/en-US/Known-Limitations.md", "Known Limitations"),
    "docs/pt-BR/LIMITACOES-CONHECIDAS.md": ("wiki/pt-BR/Limitacoes-Conhecidas.md", "Limitações conhecidas"),
    "docs/en-US/SECURITY-MODEL.md": ("wiki/en-US/Security-Model.md", "Security Model"),
    "docs/pt-BR/MODELO-DE-SEGURANCA.md": ("wiki/pt-BR/Modelo-de-Seguranca.md", "Modelo de segurança"),
}
LINK = re.compile(r"(!?)\[([^\]]*)\]\(([^)\s]+)\)")
CODE = re.compile(r"(```.*?```|`[^`\n]*`)", re.S)


def convert(root: Path, source: str, text: str, title: str, pages: dict) -> str:
    names = {path: Path(page).stem for path, (page, _) in pages.items()}

    def link(match: re.Match) -> str:
        image, label, target = match.groups()
        address, hash_mark, anchor = target.partition("#")
        if not address or re.match(r"[a-z][a-z0-9+.-]*:", address):
            return match.group(0)
        path = posixpath.normpath(posixpath.join(posixpath.dirname(source), address))
        if image:
            address = f"https://raw.githubusercontent.com/{REPOSITORY}/main/{path}"
        elif path.startswith("wiki/") and path.endswith(".md"):
            address = Path(path).stem
        elif path in names:
            address = names[path]
        else:
            kind = "tree" if (root / path).is_dir() else "blob"
            address = f"https://github.com/{REPOSITORY}/{kind}/main/{path}"
        return f"{image}[{label}]({address}{hash_mark}{anchor})"

    parts = CODE.split(text)
    body = "".join(part if i % 2 else LINK.sub(link, part) for i, part in enumerate(parts))
    return re.sub(r"\A# .*", lambda _: f"# {title}", body)


def build(root: Path, pages: dict, check: bool) -> list[str]:
    """Returns the pages that were written or, with check, the pages that are not up to date."""
    changed = []
    for source, (page, title) in pages.items():
        text = convert(root, source, (root / source).read_text(encoding="utf-8"), title, pages)
        file = root / page
        if file.exists() and file.read_text(encoding="utf-8") == text:
            continue
        changed.append(page)
        if not check:
            file.write_text(text, encoding="utf-8", newline="\n")
    return changed


def main() -> int:
    check = "--check" in sys.argv[1:]
    changed = build(Path(__file__).resolve().parents[1], PAGES, check)
    for page in changed:
        print(f"{'Not up to date' if check else 'Written'}: {page}")
    if check and changed:
        print("Run: python tools/build_wiki.py")
        return 1
    print("Wiki pages from the repository are up to date.")
    return 0


if __name__ == "__main__":
    sys.exit(main())
