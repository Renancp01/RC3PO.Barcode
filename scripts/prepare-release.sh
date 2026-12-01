#!/usr/bin/env bash
# Prepares a release in the working tree: moves [Unreleased] to the new version in CHANGELOG.md (heading and footer
# links) and sets <Version> in Directory.Build.props. It commits nothing: review the diff, then open the pull request.
#
# Usage: scripts/prepare-release.sh <version> [yyyy-mm-dd]     e.g. scripts/prepare-release.sh 0.1.1
set -euo pipefail

root=$(cd "$(dirname "$0")/.." && pwd)
changelog="$root/CHANGELOG.md"
props="$root/Directory.Build.props"
repo="https://github.com/Renancp01/RC3PO.Barcode"

fail() { echo "error: $*" >&2; exit 1; }

version=${1:-}
date=${2:-$(date +%Y-%m-%d)}
[[ "$version" =~ ^[0-9]+\.[0-9]+\.[0-9]+(-[0-9A-Za-z.-]+)?$ ]] || fail "usage: $0 <semver, e.g. 0.1.1> [yyyy-mm-dd]"
[[ "$date" =~ ^[0-9]{4}-[0-9]{2}-[0-9]{2}$ ]] || fail "date '$date' is not yyyy-mm-dd"

grep -q '^## \[Unreleased\]' "$changelog" || fail "CHANGELOG.md has no '## [Unreleased]' section"
grep -q '^\[Unreleased\]:' "$changelog" || fail "CHANGELOG.md has no '[Unreleased]:' link at the bottom"
grep -q "^## \[$version\]" "$changelog" && fail "CHANGELOG.md already has a section for $version"
grep -q '<Version>.*</Version>' "$props" || fail "Directory.Build.props has no <Version>"

# Something must be waiting to be released.
pending=$(awk '/^## \[Unreleased\]/ { f = 1; next } /^## \[/ { f = 0 } f' "$changelog" | grep -v '^\[.*\]: ' | grep -c '[^[:space:]]' || true)
[[ "$pending" -gt 0 ]] || fail "nothing under [Unreleased]: add the changes first"

# shortcut: sort -V orders pre-release tags (1.0.0-rc.1) roughly; fine for a maintainer-run script, tighten if it bites.
prev=$(sed -n 's/^## \[\([0-9][^]]*\)\].*/\1/p' "$changelog" | head -n 1)
if [[ -n "$prev" && "$(printf '%s\n%s\n' "$prev" "$version" | sort -V | tail -n 1)" != "$version" ]]; then
  fail "$version is not newer than the last release ($prev)"
fi

tmp=$(mktemp)
awk -v v="$version" -v d="$date" -v prev="$prev" -v repo="$repo" '
  /^## \[Unreleased\]/ { print; print ""; print "## [" v "] - " d; next }
  /^\[Unreleased\]:/ {
    print "[Unreleased]: " repo "/compare/v" v "...HEAD"
    print "[" v "]: " repo (prev != "" ? "/compare/v" prev "...v" v : "/releases/tag/v" v)
    next
  }
  { print }
' "$changelog" > "$tmp" && mv "$tmp" "$changelog"

tmp=$(mktemp)
sed "s#<Version>.*</Version>#<Version>$version</Version>#" "$props" > "$tmp" && mv "$tmp" "$props"

echo "Prepared ${prev:+$prev -> }$version ($date). Next: review 'git diff', then open the pull request."
