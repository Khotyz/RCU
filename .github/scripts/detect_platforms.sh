#!/usr/bin/env bash
set -euo pipefail

version="$1"
force="${2:-auto}"

windows=false
linux=false
reason=""

case "$force" in
  windows) windows=true; reason="forced: windows" ;;
  linux) linux=true; reason="forced: linux" ;;
  all) windows=true; linux=true; reason="forced: all" ;;
  *)
    prev=$(git tag --list --sort=-v:refname | grep -vxF "$version" | grep -vxF "v$version" | head -n1 || true)
    if [ -z "$prev" ]; then
      windows=true
      linux=true
      reason="no previous tag"
    else
      reason="changes since $prev"
      changed=$(git diff --name-only "$prev" HEAD || true)

      patterns=$(grep -ohE 'RedControlUtility[\\/][A-Za-z0-9_./\\*-]*' linux/*/*.csproj | tr '\\' '/' | sed -E 's#/[^/]*\*[^/]*$#/#' | sort -u)
      patterns="$patterns"$'\n'"RedControlUtility/locales/"

      real_change() {
        git diff -U0 "$prev" HEAD -- "$1" | grep -E '^[+-]' | grep -vE '^(\+\+\+|---)' | grep -vE 'Version|pkgver|pkgrel|placeholder' | grep -q .
      }

      while IFS= read -r f; do
        [ -z "$f" ] && continue
        case "$f" in
          linux/*)
            if real_change "$f"; then linux=true; fi
            ;;
          windows/RcuWin.Shots/*) ;;
          installer/*|windows/*)
            if real_change "$f"; then windows=true; fi
            ;;
          RedControlUtility/*) windows=true ;;
        esac
        while IFS= read -r p; do
          [ -z "$p" ] && continue
          case "$p" in
            */) [[ "$f" == "$p"* ]] && linux=true ;;
            *) [ "$f" = "$p" ] && linux=true ;;
          esac
        done <<< "$patterns"
      done <<< "$changed"
    fi
    ;;
esac

echo "Platforms to release: windows=$windows linux=$linux ($reason)"
{
  echo "windows=$windows"
  echo "linux=$linux"
} >> "${GITHUB_OUTPUT:-/dev/stdout}"
