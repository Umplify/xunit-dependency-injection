#!/usr/bin/env bash
# PostToolUse hook: keep edited C# files aligned with src/.editorconfig, and
# enforce XML documentation on the public surface of the two packages.
#
# They ship with GenerateDocumentationFile=true and deliberately do
# NOT suppress CS1591, so every public member in src/ must carry /// docs or the
# packed .xml that NuGet consumers rely on becomes incomplete.
#
# Reads the PostToolUse JSON payload on stdin. Needs nothing but bash, sed and the
# .NET SDK: Git for Windows has no jq, and without it this hook did nothing there.
# Exit 2 => stderr is fed back to Claude so it can fix the problem immediately.

set -uo pipefail

repo_root="${CLAUDE_PROJECT_DIR:-$(git rev-parse --show-toplevel 2>/dev/null)}"
[ -n "$repo_root" ] || exit 0
cd "$repo_root" || exit 0

# Windows sends C:\dir\file.cs, Git Bash says /c/dir/file.cs. Compare both as C:/dir/file.cs.
normalize() {
  printf '%s' "$1" | sed -E -e 's#\\+#/#g' -e 's#^/([A-Za-z])/#\1:/#' -e 's#^([a-z]):#\U\1:#'
}

# Quotes inside JSON strings are escaped, so this matches only a real key, never edited text.
file_path=$(tr -d '\r\n' | grep -oE '"file_path"[[:space:]]*:[[:space:]]*"[^"]*"' | head -n 1 | sed -E 's/^"file_path"[[:space:]]*:[[:space:]]*"(.*)"$/\1/')
[ -n "$file_path" ] || exit 0
file_path=$(normalize "$file_path")
file_path="${file_path#"$(normalize "$repo_root")"/}"
case "$file_path" in
  *.cs) ;;
  *) exit 0 ;;
esac
[ -f "$file_path" ] || exit 0

command -v dotnet >/dev/null 2>&1 || exit 0

solution="src/Xunit.Microsoft.DependencyInjection.sln"

# 1. Formatting - the .editorconfig here is unusual (tabs, CRLF), so never
#    hand-format; let dotnet format apply it.
dotnet format "$solution" --include "$file_path" --no-restore >/dev/null 2>&1

# 2. Public XML documentation - sources of the packages only. Tests and examples are
#    IsPackable=false and have no documentation requirement.
case "$file_path" in
  src/Xunit.Microsoft.DependencyInjection.AspNetCore/*)
    library="src/Xunit.Microsoft.DependencyInjection.AspNetCore/Xunit.Microsoft.DependencyInjection.AspNetCore.csproj" ;;
  src/*) library="src/Xunit.Microsoft.DependencyInjection.csproj" ;;
  *) exit 0 ;;
esac

missing_docs=$(dotnet build "$library" --no-restore -v q 2>&1 | grep 'CS1591' | sort -u | head -20)
if [ -n "$missing_docs" ]; then
  {
    echo "Missing XML documentation on the public API surface (CS1591)."
    echo "The packages contain their .xml docs for NuGet consumers - add /// <summary> comments:"
    echo "$missing_docs"
  } >&2
  exit 2
fi

exit 0
