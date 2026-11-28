# Runs the main DocumentRAG scenarios against a running API and prints PASS/FAIL.
#   .\scripts\run-scenarios.ps1                      # all groups
#   .\scripts\run-scenarios.ps1 -Groups Search       # only one group
#   .\scripts\run-scenarios.ps1 -BaseUrl http://localhost:5099
param(
    [string]$BaseUrl = 'http://localhost:5017',
    [string[]]$Groups = @('Health', 'Search', 'SK', 'Evaluation')
)

$results = [System.Collections.Generic.List[object]]::new()

function Invoke-Scenario($group, $name, [scriptblock]$call, [scriptblock]$check) {
    $sw = [Diagnostics.Stopwatch]::StartNew()
    try {
        $r = & $call
        $ok = [bool](& $check $r)
        $detail = if ($r.answer) { ($r.answer -replace '\s+', ' ') } else { ($r | ConvertTo-Json -Depth 3 -Compress) }
    } catch {
        $ok = $false; $detail = $_.Exception.Message
    }
    $line = [pscustomobject]@{
        Group = $group; Result = if ($ok) { 'PASS' } else { 'FAIL' }
        Sec = [math]::Round($sw.Elapsed.TotalSeconds, 1); Scenario = $name
        Detail = $detail.Substring(0, [math]::Min(140, $detail.Length))
    }
    $results.Add($line)
    $color = if ($ok) { 'Green' } else { 'Red' }
    Write-Host ("[{0}] {1,5}s  {2}" -f $line.Result, $line.Sec, $name) -ForegroundColor $color
    if (-not $ok) { Write-Host "        $($line.Detail)" -ForegroundColor DarkGray }
}

function Post($path, $body) {
    Invoke-RestMethod "$BaseUrl$path" -Method Post -ContentType 'application/json' -TimeoutSec 900 `
        -Body ($body | ConvertTo-Json -Depth 5)
}

# Expects a 4xx status from a request.
function Expect-BadRequest($path, $body) {
    try { Post $path $body | Out-Null; return @{ status = 200 } }
    catch { return @{ status = [int]$_.Exception.Response.StatusCode } }
}

# ---------------------------------------------------------------- Health
if ('Health' -in $Groups) {
    Invoke-Scenario Health 'All dependencies reachable' { Invoke-RestMethod "$BaseUrl/health" -TimeoutSec 30 } { param($r) $r.status -in 'Healthy', 'Degraded' }
}

# ---------------------------------------------------------------- Search
if ('Search' -in $Groups) {
    # question, expected answerMode, regex the answer must match (optional)
    $search = @(
        @('What is the mileage rate if I drive my own car for work?', 'UploadedDocuments', '12'),
        @('What is the minimum password length?', 'UploadedDocuments', '14'),
        @('Is 2FA required?', 'UploadedDocuments', 'mandatory|required|yes'),
        @('what about wfh?', 'UploadedDocuments', ''),
        @('Can I plug my pen drive into my work laptop?', 'UploadedDocuments', 'prohibit|not|no'),
        @('I lost my work laptop. What do I do?', 'UploadedDocuments', '4357|2 hours|Service Desk'),
        @('Who approves an international trip and how early must I request it?', 'UploadedDocuments', '14'),
        @("Can I give my password to the colleague covering for me while I'm on leave?", 'UploadedDocuments', 'never|not|no'),
        @('What is the hotel limit per night in London?', 'UploadedDocuments', '200'),
        @('Who do I tell if the attendance system is down?', 'UploadedDocuments', 'manager'),
        @('How to apply leave?', 'UploadedDocuments', ''),
        @('What is the company dress code?', 'DocumentNotFound', ''),
        @('How many weeks of maternity leave do employees get?', 'DocumentNotFound', ''),
        @('What is the notice period when resigning?', 'DocumentNotFound', ''),
        @('What is the capital of France?', 'GeneralKnowledge', 'Paris'),
        @('What is a good way to learn Python?', 'GeneralKnowledge', ''),
        @('How should I plan a weekend trip to the mountains?', 'GeneralKnowledge', '')
    )
    foreach ($s in $search) {
        $q, $mode, $pattern = $s
        Invoke-Scenario Search "$mode <- $q" { Post '/documents/search' @{ question = $q } } {
            param($r) $r.answerMode -eq $mode -and ($pattern -eq '' -or $r.answer -match $pattern)
        }
    }

    Invoke-Scenario Search 'Diagnostics returned' { Post '/documents/search' @{ question = 'Can I fly business class?'; includeDiagnostics = $true } } { param($r) $null -ne $r.diagnostics }
    Invoke-Scenario Search 'TopK = 1 returns one source' { Post '/documents/search' @{ question = 'How much is the daily food allowance on a domestic trip?'; topK = 1 } } { param($r) @($r.sources).Count -le 1 }
    foreach ($m in 'Baseline', 'LLM', 'CrossEncoder') {
        Invoke-Scenario Search "Reranker $m" { Post '/documents/search' @{ question = 'Do I need a receipt for small expenses?'; rerankingMode = $m } } { param($r) $r.answer -match '500' }
    }

    Invoke-Scenario Search 'Cache HIT on repeat question' {
        $body = @{ question = 'What is the mileage rate if I drive my own car for work?' } | ConvertTo-Json
        $resp = Invoke-WebRequest "$BaseUrl/documents/search" -Method Post -ContentType 'application/json' -Body $body -TimeoutSec 900
        @{ cache = "$($resp.Headers['X-Cache'])" }
    } { param($r) $r.cache -eq 'HIT' }

    Invoke-Scenario Search 'Empty question -> 400' { Expect-BadRequest '/documents/search' @{ question = '' } } { param($r) $r.status -eq 400 }
}

# ---------------------------------------------------------------- Semantic Kernel
if ('SK' -in $Groups) {
    Invoke-Scenario SK 'Plugins registered' { @{ names = (Invoke-RestMethod "$BaseUrl/sk/plugins").name -join ',' } } { param($r) $r.names -match 'Documents' -and $r.names -match 'DocumentPrompts' }

    foreach ($inv in 'auto', 'manual') {
        Invoke-Scenario SK "Function calling ($inv) searches + answers" { Post '/sk/ask' @{ question = 'What is the mileage rate if I drive my own car for work?'; invocation = $inv } } {
            param($r) (@($r.toolCalls).function -contains 'search_documents') -and $r.answer -match '12'
        }
    }
    Invoke-Scenario SK 'No tool for general question' { Post '/sk/ask' @{ question = 'What is the capital of France?'; invocation = 'auto' } } { param($r) @($r.toolCalls).Count -eq 0 -and $r.answer -match 'Paris' }
    Invoke-Scenario SK 'Pipeline answer with citation' { Post '/sk/answer' @{ question = 'How long does it take to get reimbursed after my claim is approved?' } } { param($r) $r.answer -match '10' }
    Invoke-Scenario SK 'Classify policy question' { Post '/sk/classify' @{ question = 'Is 2FA required?' } } { param($r) $r.parsed -and $r.classification.category -eq 'CompanyPolicy' }
    Invoke-Scenario SK 'Classify general question' { Post '/sk/classify' @{ question = 'What is the capital of France?' } } { param($r) $r.parsed -and $r.classification.category -eq 'GeneralKnowledge' }
    Invoke-Scenario SK 'Bad invocation -> 400' { Expect-BadRequest '/sk/ask' @{ question = 'x'; invocation = 'magic' } } { param($r) $r.status -eq 400 }
}

# ---------------------------------------------------------------- Evaluation
if ('Evaluation' -in $Groups) {
    Invoke-Scenario Evaluation 'Dataset labels resolve' { Invoke-RestMethod "$BaseUrl/evaluation/dataset/validate" -TimeoutSec 120 } { param($r) @($r.issues).Count -eq 0 }
    Invoke-Scenario Evaluation 'Retrieval benchmark CrossEncoder Recall@3 >= 0.93' {
        $rep = Post '/evaluation/compare' @{ rerankingModes = @('CrossEncoder'); retrievalOnly = $true }
        $s = $rep.summaries[0]; @{ answer = "Recall=$($s.averageRecallAtK) MRR=$($s.meanReciprocalRank)"; recall = $s.averageRecallAtK }
    } { param($r) $r.recall -ge 0.93 }
    Invoke-Scenario Evaluation 'Unanswerable cases abstain' {
        $rep = Post '/evaluation/run' @{ rerankingMode = 'CrossEncoder'; testCaseIds = @(48, 49, 50, 51) }
        $rep | ConvertTo-Json -Depth 2 | Out-File "$env:TEMP\rag-eval-unanswerable.json"
        @{ answer = "Full report: $env:TEMP\rag-eval-unanswerable.json"; ok = ($rep | ConvertTo-Json -Depth 8) -match '"correctAbstentionRate":\s*100' }
    } { param($r) $r.ok }
}

# ---------------------------------------------------------------- Summary
$pass = @($results | Where-Object Result -eq 'PASS').Count
Write-Host "`n$pass / $($results.Count) passed" -ForegroundColor $(if ($pass -eq $results.Count) { 'Green' } else { 'Yellow' })
$results | Where-Object Result -eq 'FAIL' | Format-Table Group, Scenario, Detail -Wrap
