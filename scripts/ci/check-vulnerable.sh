#!/usr/bin/env bash
# Fails if any of the given projects has a package (direct or transitive) with a known vulnerability.
#   scripts/ci/check-vulnerable.sh <project-dir-or-file>...
set -euo pipefail

if [[ $# -eq 0 ]]; then
    echo "usage: $0 <project>..." >&2
    exit 2
fi

found=0
for project in "$@"; do
    echo "::group::Vulnerable packages in $project"
    output="$(dotnet list "$project" package --vulnerable --include-transitive 2>&1)"
    echo "$output"
    echo "::endgroup::"
    if grep -q "has the following vulnerable packages" <<<"$output"; then
        echo "::error::$project has vulnerable packages (see the log above)."
        found=1
    fi
done

exit "$found"
