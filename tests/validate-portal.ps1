$ErrorActionPreference = 'Stop'
$PSNativeCommandUseErrorActionPreference = $false

Get-Command docker -ErrorAction Stop | Out-Null
$repo = Split-Path -Parent $PSScriptRoot
$commit = & git -C $repo rev-parse HEAD
if ($LASTEXITCODE -ne 0) {
    throw 'Falha ao identificar o commit do checkout.'
}

& git -C $repo diff --quiet HEAD --
$diffExit = $LASTEXITCODE
if ($diffExit -gt 1) {
    throw 'Falha ao verificar o estado do checkout.'
}

$project = 'accounting-portal-' + [guid]::NewGuid().ToString('N').Substring(0, 12)
$compose = @('compose', '-p', $project, '-f', (Join-Path $PSScriptRoot 'compose.portal-validation.yaml'))
$results = Join-Path $repo "TestResults/portal-validation/$project"
$report = Join-Path $results 'portal-validation.trx'
New-Item -ItemType Directory -Path $results | Out-Null
@("Commit: $commit", "Alteracoes locais em arquivos rastreados: $($diffExit -eq 1)") |
    Set-Content -LiteralPath (Join-Path $results 'source.txt') -Encoding UTF8
Write-Host "Commit $commit. Resultados em $results"

try {
    & docker @compose up --build --exit-code-from portal-tests portal-tests
    $testExit = $LASTEXITCODE

    $testContainers = @(& docker @compose ps --all --quiet portal-tests)
    $copied = $false
    if ($LASTEXITCODE -eq 0 -and $testContainers.Count -eq 1) {
        $container = $testContainers[0]
        & docker cp "$($container):/tmp/portal-validation/portal-validation.trx" $report
        $copied = $LASTEXITCODE -eq 0
    }

    if ($testExit -ne 0) {
        throw "A rodada do portal falhou (exit $testExit). Confira os logs e os resultados em $results"
    }

    if (-not $copied) {
        throw "O arquivo de resultados dos testes ficou indisponivel em $results"
    }
} finally {
    & docker @compose down --volumes --rmi local
    $cleanupExit = $LASTEXITCODE
    if ($cleanupExit -ne 0) {
        Write-Warning "Falha ao limpar o projeto de teste $project."
    }
}

if ($cleanupExit -ne 0) {
    throw "Os testes passaram, mas a limpeza do projeto $project falhou."
}

Write-Host "Portal validado. Relatorio: $report"
