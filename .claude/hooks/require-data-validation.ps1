# require-data-validation.ps1 — PreToolUse 훅 (Bash|PowerShell)
#
# `git commit` 직전에, 스테이징된 CSV(Assets/_Project/Data/*.csv)가 있으면 "마지막 데이터 검증 결과"가
# 지금 CSV에 대한 통과 결과인지 확인하고, 아니면 커밋을 막는다(종료 코드 2). 명세: docs/specs/data-validator.md §6.
# Unity 는 실행하지 않는다 — Logs/data-validation/last-result.json(임포터가 매번 덮어씀)만 읽는다.
#
# 판정 순서
#  1) git commit 이 아니면 통과 (--dry-run 도 통과)
#  2) 스테이징된 변경(삭제 포함)에 Assets/_Project/Data/*.csv 가 없으면 통과
#  3) 결과 파일 없음 / 파싱 실패 / schema != 1  -> 차단 (fail closed)
#  4) passed != true  -> 차단 (오류 앞 5개 표시)
#  5) 지금 CSV 전체의 SHA-256 집합 != 결과의 csv 집합  -> 차단 (CSV 읽기 실패도 차단)
#  6) 스테이징된 CSV 중 스테이징 안 된 변경이 남은 파일  -> 차단 (검증한 내용 != 커밋될 내용)
#  7) 통과
# 안전장치: 훅 입력/git 을 읽지 못하면 막지 않는다(fail open). 결과 파일 문제는 막는다(fail closed).

$ErrorActionPreference = 'Stop'
try { [Console]::InputEncoding = New-Object System.Text.UTF8Encoding($false) } catch {}
try { [Console]::OutputEncoding = New-Object System.Text.UTF8Encoding($false) } catch {}

# git 은 CRLF 경고 같은 메시지를 stderr 로 낸다. ErrorActionPreference=Stop 에서는 그것이 예외가 되므로 호출 구간에서만 완화한다.
function Invoke-Git {
    $old = $ErrorActionPreference
    $ErrorActionPreference = 'Continue'
    try { & git @args 2>$null } finally { $ErrorActionPreference = $old }
}

function Block([string]$message) {
    [Console]::Error.WriteLine($message)
    exit 2
}

$csvPattern = '^Assets/_Project/Data/[^/]+\.csv$'
$hint = 'Editor 가 닫혀 있으면 CLI(-executeMethod FantasyManager.Editor.CsvToJsonImporter.ConvertAll), 열려 있으면 메뉴 FantasyManager/Data/Convert CSV → JSON 으로 변환을 다시 실행하세요. CSV 값은 사용자가 정합니다 — 직접 고치지 말고 사용자에게 알리세요.'

try {
    $raw = [Console]::In.ReadToEnd()
    if ([string]::IsNullOrWhiteSpace($raw)) { exit 0 }
    $in = $raw | ConvertFrom-Json

    # 1) git commit 명령인가
    $cmd = [string]$in.tool_input.command
    if ($cmd -notmatch '(?i)(^|[;&|(\s])git(\s+-C\s+("[^"]+"|\S+))?\s+commit(\s|$)') { exit 0 }
    if ($cmd -match '(?i)--dry-run') { exit 0 }

    $cwd = if ($in.cwd) { [string]$in.cwd } else { (Get-Location).Path }
    # 경로(Logs/, Assets/, pathspec)는 저장소 루트 기준 — cwd 가 하위 폴더여도 맞게.
    $root = @(Invoke-Git -C $cwd rev-parse --show-toplevel) | Select-Object -First 1
    if ($LASTEXITCODE -ne 0 -or [string]::IsNullOrWhiteSpace($root)) { exit 0 }   # git 실패 = fail open
    $root = ([string]$root).Trim()

    # 2) 스테이징된 CSV (추가/수정/이름변경/삭제)
    $stagedAll = @(Invoke-Git -C $root -c core.quotepath=false diff --cached --name-only --diff-filter=ACMRD)
    if ($LASTEXITCODE -ne 0) { exit 0 }   # git 실패 = fail open
    $stagedCsv = @($stagedAll | Where-Object { $_ -match $csvPattern })
    if ($stagedCsv.Count -eq 0) { exit 0 }

    # 3) 결과 파일
    $resultPath = Join-Path $root 'Logs\data-validation\last-result.json'
    if (-not (Test-Path -LiteralPath $resultPath -PathType Leaf)) {
        Block ("[커밋 차단] CSV가 바뀌었는데 데이터 검증 결과가 없습니다 (Logs/data-validation/last-result.json).`n" + $hint)
    }
    $result = $null
    try {
        $result = [IO.File]::ReadAllText($resultPath, [Text.Encoding]::UTF8) | ConvertFrom-Json
    } catch {
        Block ("[커밋 차단] 데이터 검증 결과 파일을 읽을 수 없습니다: $($_.Exception.Message)`n" + $hint)
    }
    if ($null -eq $result -or $result.schema -ne 1) {
        Block ("[커밋 차단] 데이터 검증 결과 파일의 schema 가 1이 아닙니다.`n" + $hint)
    }

    # 4) 통과 여부
    if ($result.passed -ne $true) {
        $errs = @($result.errors | Select-Object -First 5) -join "`n  - "
        $total = [int]$result.errorCount
        $more = if ($total -gt 5) { "`n  (총 $total 개 중 앞 5개)" } else { '' }
        Block ("[커밋 차단] 마지막 데이터 검증이 통과하지 못했습니다.`n  - $errs$more`n" + $hint)
    }

    # 5) CSV 해시 집합 비교
    $dataDir = Join-Path $root 'Assets\_Project\Data'
    $current = @{}
    try {
        foreach ($f in @(Get-ChildItem -LiteralPath $dataDir -File | Where-Object { $_.Extension -ieq '.csv' })) {
            $current[$f.Name] = (Get-FileHash -LiteralPath $f.FullName -Algorithm SHA256).Hash.ToLowerInvariant()
        }
    } catch {
        Block ("[커밋 차단] CSV 파일을 읽을 수 없습니다: $($_.Exception.Message)")
    }
    $recorded = @{}
    foreach ($e in @($result.csv)) {
        if ($null -ne $e -and $e.file) { $recorded[[string]$e.file] = ([string]$e.sha256).ToLowerInvariant() }
    }
    $changed = @()
    foreach ($name in $current.Keys) {
        if (-not $recorded.ContainsKey($name) -or $recorded[$name] -ne $current[$name]) { $changed += $name }
    }
    foreach ($name in $recorded.Keys) {
        if (-not $current.ContainsKey($name)) { $changed += $name }
    }
    if ($changed.Count -gt 0) {
        $list = (@($changed | Sort-Object -Unique) | Select-Object -First 8) -join ', '
        Block ("[커밋 차단] 마지막 검증 뒤 CSV가 바뀌었습니다: $list`n" + $hint)
    }

    # 6) 스테이징 안 된 변경이 남은 CSV
    $partial = @()
    foreach ($rel in $stagedCsv) {
        $unstaged = @(Invoke-Git -C $root -c core.quotepath=false diff --name-only -- $rel)
        if ($LASTEXITCODE -ne 0) { exit 0 }
        if ($unstaged.Count -gt 0) { $partial += $rel }
    }
    if ($partial.Count -gt 0) {
        $list = ($partial | Select-Object -First 8) -join ', '
        Block ("[커밋 차단] 검증은 작업 트리 기준인데, 스테이징 안 된 변경이 남은 CSV가 있습니다: $list`n그 파일을 전부 스테이징하거나 되돌린 뒤 다시 커밋하세요.")
    }

    # 7) 통과
    exit 0
}
catch {
    # 훅 자체의 오류는 커밋을 막지 않는다. 대신 기록을 남겨 조용히 무력화되는 일을 알 수 있게 한다.
    try {
        $logDir = if ($root) { Join-Path $root 'Logs' } else { $env:TEMP }
        New-Item -ItemType Directory -Force $logDir | Out-Null
        Add-Content -Path (Join-Path $logDir 'hook-require-data-validation-error.log') -Value ("{0:o} {1}" -f (Get-Date), $_.Exception.Message)
    } catch {}
    exit 0
}
