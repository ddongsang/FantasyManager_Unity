# require-end-of-day.ps1 — PreToolUse 훅 (Bash|PowerShell)
#
# `git commit` 직전에, 마지막 `end-of-day` 스킬 호출 이후에 바뀐 파일이 있으면 커밋을 막는다(종료 코드 2).
# 막힌 사유는 stderr로 Claude에게 전달되고, Claude는 end-of-day를 실행한 뒤 다시 커밋한다.
#
# 판정 기준
#  - 기준 시각 = 이 세션의 마지막 end-of-day 실행 시각(없으면 세션 시작 시각).
#    Claude 의 Skill 도구 호출과, 사용자가 직접 입력한 `/end-of-day` 둘 다 인식한다.
#  - 바뀐 파일 = `git diff --name-only HEAD`(스테이징 포함) + 추적되지 않는 새 파일.
#  - 파일 수정 시각이 기준 시각보다 늦으면 "마무리 이후 변경"이다. Edit/Write뿐 아니라 PowerShell로 쓴 파일도 잡는다.
# 예외(통과)
#  - 루프 중(Logs/loop/session.json 의 status 가 running): 루프는 끝날 때만 마무리한다.
#  - end-of-day 가 직접 고치는 파일(docs/, CLAUDE.md, .claude/rules/)과 Editor 가 만드는 *.meta 는 비교에서 뺀다.
#    (Logs/ 는 .gitignore 대상이라 git 목록에 나오지 않는다.)
# 안전장치: 입력/기록/git 을 읽지 못하면 막지 않는다(fail open).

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

try {
    $raw = [Console]::In.ReadToEnd()
    if ([string]::IsNullOrWhiteSpace($raw)) { exit 0 }
    $in = $raw | ConvertFrom-Json

    # 1) git commit 명령인가
    $cmd = [string]$in.tool_input.command
    if ($cmd -notmatch '(?i)(^|[;&|(\s])git(\s+-C\s+("[^"]+"|\S+))?\s+commit(\s|$)') { exit 0 }
    if ($cmd -match '(?i)--dry-run') { exit 0 }

    $root = if ($in.cwd) { [string]$in.cwd } else { (Get-Location).Path }

    # 2) 루프 중이면 통과
    $sessionJson = Join-Path $root 'Logs\loop\session.json'
    if (Test-Path $sessionJson) {
        try {
            $s = Get-Content $sessionJson -Raw | ConvertFrom-Json
            if ($s.status -eq 'running') { exit 0 }
        } catch {}
    }

    # 3) 기준 시각: 마지막 end-of-day 호출, 없으면 세션 시작
    $tp = [string]$in.transcript_path
    if ([string]::IsNullOrWhiteSpace($tp) -or -not (Test-Path $tp)) { exit 0 }
    $baseline = $null
    $sessionStart = $null
    foreach ($line in [IO.File]::ReadLines($tp)) {
        if ($null -eq $sessionStart -and $line -match '"timestamp":"([^"]+)"') {
            $sessionStart = [datetime]::Parse($Matches[1], [Globalization.CultureInfo]::InvariantCulture, [Globalization.DateTimeStyles]::RoundtripKind).ToUniversalTime()
        }
        if ($line.Contains('"type":"assistant"') -and $line.Contains('"name":"Skill"') -and $line.Contains('end-of-day')) {
            $o = $line | ConvertFrom-Json
            foreach ($c in $o.message.content) {
                if ($c.type -eq 'tool_use' -and $c.name -eq 'Skill' -and ([string]$c.input.skill) -match '(^|:)end-of-day$') {
                    $baseline = [datetime]::Parse([string]$o.timestamp, [Globalization.CultureInfo]::InvariantCulture, [Globalization.DateTimeStyles]::RoundtripKind).ToUniversalTime()
                }
            }
        }
        # 사용자가 /end-of-day 를 직접 입력한 경우 (tool_result 는 제외, 본문 텍스트만)
        # ('<' 가 < 로 이스케이프된 기록도 잡도록 태그 문자를 빼고 거른 뒤, 파싱한 본문에서 정확히 확인한다)
        if ($line.Contains('"type":"user"') -and $line.Contains('command-name') -and $line.Contains('end-of-day')) {
            $o = $line | ConvertFrom-Json
            $texts = if ($o.message.content -is [string]) { @($o.message.content) }
                     else { @($o.message.content | Where-Object { $_.type -eq 'text' } | ForEach-Object { $_.text }) }
            foreach ($t in $texts) {
                if ($t -match '<command-name>/?([\w-]+:)?end-of-day</command-name>') {
                    $baseline = [datetime]::Parse([string]$o.timestamp, [Globalization.CultureInfo]::InvariantCulture, [Globalization.DateTimeStyles]::RoundtripKind).ToUniversalTime()
                }
            }
        }
    }
    if ($null -eq $baseline) { $baseline = $sessionStart }
    if ($null -eq $baseline) { exit 0 }

    # 4) 바뀐 파일
    $changed = @(Invoke-Git -C $root -c core.quotepath=false diff --name-only HEAD) +
               @(Invoke-Git -C $root -c core.quotepath=false ls-files --others --exclude-standard)
    $changed = @($changed | Where-Object { $_ } | Sort-Object -Unique)

    # end-of-day 가 직접 쓰는 파일(docs/, CLAUDE.md, .claude/rules/) + Editor 가 만드는 .meta
    $ignore = @('^docs/', '^CLAUDE\.md$', '^\.claude/rules/', '\.meta$')
    $relevant = @($changed | Where-Object { $p = $_; -not ($ignore | Where-Object { $p -match $_ }) })
    if ($relevant.Count -eq 0) { exit 0 }

    # 5) 기준 시각보다 늦게 바뀐 파일
    $limit = $baseline.AddSeconds(2)
    $stale = @()
    foreach ($rel in $relevant) {
        $full = Join-Path $root ($rel -replace '/', '\')
        if (Test-Path -LiteralPath $full -PathType Leaf) {
            if ((Get-Item -LiteralPath $full).LastWriteTimeUtc -gt $limit) { $stale += $rel }
        }
    }
    if ($stale.Count -eq 0) { exit 0 }

    $list = ($stale | Select-Object -First 6) -join ', '
    $more = if ($stale.Count -gt 6) { " 외 $($stale.Count - 6)개" } else { '' }
    $where = if ($baseline -eq $sessionStart) { '이 세션에서 end-of-day(마무리 스킬)를 아직 실행하지 않았습니다.' } else { '마지막 end-of-day(마무리 스킬) 이후에 바뀐 파일이 있습니다.' }
    Block ("[커밋 차단] $where`n변경: $list$more`n먼저 end-of-day 스킬을 실행해 progress.md를 갱신한 뒤 커밋하세요. (docs/·CLAUDE.md·.claude/rules/ 만 바뀐 커밋은 이 검사를 통과합니다)")
}
catch {
    # 훅 자체의 오류는 커밋을 막지 않는다. 대신 기록을 남겨 조용히 무력화되는 일을 알 수 있게 한다.
    try {
        $logDir = if ($root) { Join-Path $root 'Logs' } else { $env:TEMP }
        New-Item -ItemType Directory -Force $logDir | Out-Null
        Add-Content -Path (Join-Path $logDir 'hook-require-end-of-day-error.log') -Value ("{0:o} {1}" -f (Get-Date), $_.Exception.Message)
    } catch {}
    exit 0
}