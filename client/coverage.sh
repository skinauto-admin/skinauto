#!/usr/bin/env bash
# Runs the client test suites with coverage, merges the per-suite Cobertura reports into one, and enforces a
# line+branch threshold. Merging is required because the integration suite and the unit suite each instrument a
# different subset — only their union reflects true coverage.
set -euo pipefail

THRESHOLD="${1:-80}"
# Run from the repo root with relative paths — reportgenerator's ** glob mishandles Git-Bash /c/ MSYS paths.
cd "$(dirname "${BASH_SOURCE[0]}")/.."

PROJECTS=(
  "client/tests/SkinAuto.Client.Application.Tests/SkinAuto.Client.Application.Tests.csproj"
  "client/tests/SkinAuto.Client.Integration.Tests/SkinAuto.Client.Integration.Tests.csproj"
)

rm -rf cov coverage-report
dotnet tool restore

for proj in "${PROJECTS[@]}"; do
  echo "==> $proj"
  dotnet test "$proj" --nologo --settings client/coverlet.runsettings \
    --collect:"XPlat Code Coverage" --results-directory cov
done

dotnet reportgenerator "-reports:cov/**/coverage.cobertura.xml" \
  "-targetdir:coverage-report" "-reporttypes:Html;TextSummary;Cobertura"

sed -n '1,40p' coverage-report/Summary.txt

# Cobertura root carries line-rate/branch-rate as 0..1 fractions on the first <coverage ...> element.
read_rate() { grep -m1 -oE "$1=\"[0-9.]+\"" coverage-report/Cobertura.xml | grep -oE '[0-9.]+'; }
LINE=$(awk "BEGIN{printf \"%.1f\", $(read_rate line-rate)*100}")
BRANCH=$(awk "BEGIN{printf \"%.1f\", $(read_rate branch-rate)*100}")

echo ""
echo "Merged client coverage - line ${LINE}% / branch ${BRANCH}% (threshold ${THRESHOLD}%)"

if awk "BEGIN{exit !($LINE < $THRESHOLD || $BRANCH < $THRESHOLD)}"; then
  echo "FAIL: below ${THRESHOLD}% threshold."
  exit 1
fi
echo "PASS"
