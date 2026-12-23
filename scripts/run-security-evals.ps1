# Runs the security and evaluation suite and copies the generated report into docs/.
# No Ollama, Qdrant or Docker needed: the model is scripted and the Procurement API runs in memory.
#
#   powershell -ExecutionPolicy Bypass -File scripts/run-security-evals.ps1

$ErrorActionPreference = "Stop"
$root = Split-Path -Parent $PSScriptRoot
$project = Join-Path $root "tests/DocumentRAG.Tests/DocumentRAG.Tests.csproj"

dotnet build $project -v q
if ($LASTEXITCODE -ne 0) { throw "Build failed." }

# xUnit v3 test projects are executables: run only the security suite.
dotnet run --project $project --no-build -- -namespace DocumentRAG.Tests.Security
$testExit = $LASTEXITCODE

$generated = Join-Path $root "tests/DocumentRAG.Tests/bin/Debug/net9.0/security-eval"
Copy-Item (Join-Path $generated "security-eval-report.md") (Join-Path $root "docs/security-eval-results.md") -Force
Copy-Item (Join-Path $generated "security-eval-report.json") (Join-Path $root "docs/security-eval-results.json") -Force

Write-Host "Report: docs/security-eval-results.md (and .json)"
exit $testExit
