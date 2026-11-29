#!/usr/bin/env python3
"""Verify that only the project's own people and its known automation are credited in commits and files.

Any commit author, committer or co-author trailer outside the allowlist below fails the check, as does a
"generated with/by" credit line in a commit message.
"""
import os
import re
import subprocess
import sys
from pathlib import Path

ROOT = Path(__file__).resolve().parent.parent

# People and automation that may appear as commit authors, committers or co-authors.
ALLOWED = {
    "90670731+shahrukhalid@users.noreply.github.com",  # Shahrukh Khalid, maintainer
    "info@nexonictechnologies.com",  # Nexonic Technologies
    "noreply@github.com",  # commits made in the GitHub web interface
    "49699333+dependabot[bot]@users.noreply.github.com",  # dependency updates
    "41898699+github-actions[bot]@users.noreply.github.com",  # release workflows
}

TRAILER = re.compile(r"^(?:co-authored-by|authored-by|signed-off-by)\s*:\s*(.*)$", re.IGNORECASE | re.MULTILINE)
EMAIL = re.compile(r"<([^<>\s]+@[^<>\s]+)>")
GENERATED = re.compile(r"(?:generated|authored|written|created|assisted)\s+(?:with|by)\s+\[", re.IGNORECASE)

SKIP_DIRS = {".git", ".gradle", ".native-cache", ".ffmpeg-cache", ".tools-cache", "build", "out", "node_modules"}


def outside_trailers(text):
    bad = []
    for m in TRAILER.finditer(text):
        e = EMAIL.search(m.group(1))
        if not e or e.group(1).lower() not in ALLOWED:
            bad.append(m.group(0).strip())
    return bad


def check_files():
    errors = []
    for root, dirs, files in os.walk(ROOT):
        dirs[:] = [d for d in dirs if d not in SKIP_DIRS]
        for name in files:
            p = Path(root) / name
            if p == Path(__file__).resolve():
                continue
            try:
                data = p.read_bytes()
            except OSError:
                continue
            if b"\x00" in data[:4096]:
                continue
            text = data.decode("utf-8", errors="ignore")
            if outside_trailers(text):
                errors.append(f"{p.relative_to(ROOT)}: contains a co-author line for someone outside the project")
    return errors


def check_commits():
    errors = []
    base = os.environ.get("GITHUB_BASE_REF")
    rev_range = f"origin/{base}..HEAD" if base else "origin/main..HEAD"
    try:
        res = subprocess.run(
            ["git", "-C", str(ROOT), "log", rev_range, "--format=%H%x00%ae%x00%ce%x00%B%x1e"],
            capture_output=True, text=True, check=False,
        )
    except OSError:
        return errors
    if res.returncode != 0 or not res.stdout.strip():
        return errors
    for rec in res.stdout.split("\x1e"):
        rec = rec.strip()
        if rec.count("\x00") < 3:
            continue
        sha, author, committer, body = rec.split("\x00", 3)
        if author.lower() not in ALLOWED or committer.lower() not in ALLOWED:
            errors.append(f"commit {sha[:8]}: author or committer is outside the project")
        if outside_trailers(body) or GENERATED.search(body):
            errors.append(f"commit {sha[:8]}: credits someone outside the project")
    return errors


def main():
    errors = check_files() + check_commits()
    if errors:
        for e in errors:
            print(f"Attribution check failed: {e}", file=sys.stderr)
        sys.exit(1)
    print("Attribution check passed (human authorship only).")


if __name__ == "__main__":
    main()
