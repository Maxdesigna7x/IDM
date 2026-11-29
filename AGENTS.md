# Project Rules

## Authorship & Attribution Policy (Strict)

This repository enforces **human-only authorship and attribution**:

1. **No Tool Co-Authors**: NEVER include any assistant, model, bot, or automated coding agent in git `Co-Authored-By:` / `Co-authored-by:` trailers or commit author/committer fields.
2. **No AI Contributors or Credits**: NEVER add or mention any AI tool, model, or coding agent as a contributor, author, or code generator in source files, comments, docstrings, README, CHANGELOG, manifests, notices, or pull request descriptions.
3. **CI Enforcement**: `scripts/check-attribution.py` runs in CI and rejects any author, committer or co-author outside the project's allowlist. Run `python3 scripts/check-attribution.py` before pushing.
