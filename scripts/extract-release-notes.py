#!/usr/bin/env python3
"""Copy one CHANGELOG.md version section into release notes.

Headings must be exactly ``## <version>`` (see CHANGELOG.md). The next ``## `` heading ends the section.

``--format nuget`` (default) writes NuGet ``PackageReleaseNotes``, which nuget.org shows as plain text: a link to the
version's section, the titles of its ``### New features`` and its ``### Breaking changes``. Markdown is stripped.
A section without ``###`` subsections (versions up to 1.0.0-Prerelease07) is written whole, as plain text.

``--format markdown`` writes the whole section with a link to the changelog, for the GitHub release.

``--unreleased-ref <branch>`` uses ``## Unreleased`` when the version has no section yet (a manual pack of a version
that is not released, which only publishing names), linking to it on that branch.

``--check`` only validates ``## Unreleased`` (CI): its subsections and bullets, as a release would read them, plus
their order and that each has entries. An empty section passes (a release opens one).
"""

from __future__ import annotations

import argparse
import re
from pathlib import Path

REPO_URL = "https://github.com/rafalka/MauiSkiaUi"
UNRELEASED = "Unreleased"
CHANGELOG_URL = f"{REPO_URL}/blob/master/CHANGELOG.md"

FEATURES = "New features"
BREAKING = "Breaking changes"
SUBSECTIONS = (FEATURES, BREAKING, "Fixes", "Other")

NOTHING_NEW = "No new features or breaking changes. Fixes and other changes are in the full release notes."


def has_section(markdown: str, version: str) -> bool:
    heading = f"## {version}"
    return any(line.strip() == heading for line in markdown.splitlines())


def extract(markdown: str, version: str) -> str:
    heading = f"## {version}"
    lines = markdown.splitlines()
    start = next((i + 1 for i, line in enumerate(lines) if line.strip() == heading), None)
    if start is None:
        raise SystemExit(f"No changelog section {heading!r}")
    body: list[str] = []
    for line in lines[start:]:
        if line.startswith("## "):
            break
        body.append(line)
    section = "\n".join(body).strip()
    if not section:
        raise SystemExit(f"Changelog section {heading!r} is empty")
    return section


def markdown_notes(section: str) -> str:
    return f"{section}\n\nFull changelog: {CHANGELOG_URL}\n"


def nuget_notes(section: str, version: str, unreleased_ref: str | None = None) -> str:
    if unreleased_ref is None:
        link = f"Full release notes: {REPO_URL}/blob/v{version}/CHANGELOG.md#{github_anchor(version)}"
    else:
        link = f"Full release notes: {REPO_URL}/blob/{unreleased_ref}/CHANGELOG.md#{github_anchor(UNRELEASED)}"
    groups = subsections(section)
    if groups is None:
        return f"{link}\n\n{plain_text(section)}\n"
    blocks = []
    features = [f"- {feature_title(item[0])}" for item in bullets(groups.get(FEATURES, []))]
    if features:
        blocks.append("\n".join([FEATURES, *features]))
    breaking = [breaking_text(item) for item in bullets(groups.get(BREAKING, []))]
    if breaking:
        blocks.append("\n".join([BREAKING, *breaking]))
    return "\n\n".join([link, *(blocks or [NOTHING_NEW])]) + "\n"


def github_anchor(heading: str) -> str:
    """GitHub's id for a Markdown heading: lowercase, punctuation other than '-' and '_' dropped, spaces to '-'."""
    return re.sub(r"[^\w\- ]", "", heading.strip().lower()).replace(" ", "-")


def subsections(section: str) -> dict[str, list[str]] | None:
    """The section's lines by ``### `` heading, or None when it has none (a section from before the subsections)."""
    groups: dict[str, list[str]] = {}
    current: list[str] | None = None
    preamble: list[str] = []
    for line in section.splitlines():
        if line.startswith("### "):
            name = line[4:].strip()
            if name not in SUBSECTIONS:
                raise SystemExit(f"Unknown changelog subsection {line!r}; use one of: {', '.join(SUBSECTIONS)}")
            if name in groups:
                raise SystemExit(f"Changelog subsection {line!r} appears twice in one version")
            current = groups[name] = []
        elif current is None:
            preamble.append(line)
        else:
            current.append(line)
    if not groups:
        return None
    if any(line.strip() for line in preamble):
        raise SystemExit("Changelog text before the first ### subsection would be dropped; move it into one")
    return groups


def bullets(lines: list[str]) -> list[list[str]]:
    """Top-level bullets, each as its lines (the bullet, then nested bullets and continuation lines)."""
    items: list[list[str]] = []
    for line in lines:
        if not line.strip():
            continue
        if line.startswith("- "):
            items.append([line])
        elif items:
            items[-1].append(line)
        else:
            raise SystemExit(f"Changelog line outside a bullet: {line!r}")
    return items


def feature_title(bullet: str) -> str:
    """A feature bullet's title: its text up to the first ': ' or '; ' outside code and parentheses."""
    text = bullet[2:].strip().replace(":**", "**:", 1)
    depth = 0
    in_code = False
    for i, ch in enumerate(text):
        if ch == "`":
            in_code = not in_code
        elif in_code:
            continue
        elif ch in "([":
            depth += 1
        elif ch in ")]":
            depth -= 1
        elif ch in ":;" and depth == 0 and text[i + 1:i + 2] in ("", " "):
            text = text[:i]
            break
    return plain_text(text).rstrip(" .,")


def breaking_text(item: list[str]) -> str:
    first = re.sub(r"^- \*\*Breaking(?: changes?)?:?\*\*:?\s*", "- ", item[0])
    return plain_text("\n".join([first, *item[1:]]))


def plain_text(markdown: str) -> str:
    # "([Doc.md](docs/Doc.md))" / "([A.md](…), [B.md](…))" pointers into the repo
    text = re.sub(r"\s*\((?:\[[^\]]*\]\([^)]*\)(?:,\s*|\s+and\s+)?)+\)", "", markdown)
    text = re.sub(r"\[([^\]]*)\]\([^)]*\)", r"\1", text)
    return text.replace("**", "").replace("__", "").replace("`", "")


def check_unreleased(markdown: str) -> None:
    if not has_section(markdown, UNRELEASED):
        raise SystemExit(f"No changelog section '## {UNRELEASED}'")
    lines = markdown.splitlines()
    start = next(i + 1 for i, line in enumerate(lines) if line.strip() == f"## {UNRELEASED}")
    body = "\n".join(next((lines[start:start + n] for n, line in enumerate(lines[start:]) if line.startswith("## ")),
                          lines[start:])).strip()
    if not body:
        print(f"'## {UNRELEASED}' is empty")
        return
    groups = subsections(body)
    if groups is None:
        raise SystemExit(f"'## {UNRELEASED}' has no ### subsections; use: {', '.join(SUBSECTIONS)}")
    for name, lines_of in groups.items():
        if not bullets(lines_of):
            raise SystemExit(f"Changelog subsection '### {name}' has no entries; leave it out")
    names = list(groups)
    if names != sorted(names, key=SUBSECTIONS.index):
        raise SystemExit(f"Changelog subsections out of order: {', '.join(names)}; use: {', '.join(SUBSECTIONS)}")
    feature_count = len(bullets(groups.get(FEATURES, [])))
    print(f"'## {UNRELEASED}' is valid: {', '.join(names)} ({feature_count} new features)")


def main() -> None:
    parser = argparse.ArgumentParser(description=__doc__.splitlines()[0])
    parser.add_argument("--check", action="store_true", help=f"only validate '## {UNRELEASED}' (CHANGELOG as the one argument)")
    parser.add_argument("version", nargs="?")
    parser.add_argument("changelog", type=Path, nargs="?")
    parser.add_argument("output", type=Path, nargs="?")
    parser.add_argument("--format", choices=("nuget", "markdown"), default="nuget")
    parser.add_argument("--unreleased-ref", metavar="BRANCH",
                        help=f"use '## {UNRELEASED}' when the version has no section, linking to it on BRANCH")
    args = parser.parse_args()
    if args.check:
        if args.version is None or args.changelog is not None:
            parser.error("--check takes only the changelog path")
        check_unreleased(Path(args.version).read_text(encoding="utf-8"))
        return
    if args.output is None:
        parser.error("version, changelog and output are required")
    markdown = args.changelog.read_text(encoding="utf-8")
    unreleased_ref = None
    if args.unreleased_ref and not has_section(markdown, args.version):
        print(f"No changelog section '## {args.version}'; using '## {UNRELEASED}'")
        unreleased_ref = args.unreleased_ref
    section = extract(markdown, UNRELEASED if unreleased_ref else args.version)
    notes = markdown_notes(section) if args.format == "markdown" else nuget_notes(section, args.version, unreleased_ref)
    args.output.parent.mkdir(parents=True, exist_ok=True)
    args.output.write_text(notes, encoding="utf-8")
    print(f"Wrote {args.format} release notes for {args.version} ({len(notes)} chars) to {args.output}")


if __name__ == "__main__":
    main()
