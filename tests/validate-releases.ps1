param(
    [ValidateSet('Todos', 'Fiscal', 'DP', 'Contabil')]
    [string]$Modulo = 'Todos'
)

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

$module = $Modulo.ToLowerInvariant()
$service = 'release-tests'
$reportName = 'release-validation.trx'
$project = 'accounting-release-' + [guid]::NewGuid().ToString('N').Substring(0, 12)
$compose = @('compose', '-p', $project, '-f', (Join-Path $PSScriptRoot 'compose.release-validation.yaml'))
$results = Join-Path $repo "TestResults/release-validation/$project"
$report = Join-Path $results $reportName
$consoleLog = Join-Path $results "release-validation.log"
New-Item -ItemType Directory -Path $results | Out-Null
@("Commit: $commit", "Alteracoes locais em arquivos rastreados: $($diffExit -eq 1)", "Modulo: $module") |
    Set-Content -LiteralPath (Join-Path $results 'source.txt') -Encoding UTF8
Write-Host "Commit $commit. Modulo $module. Resultados em $results"

$previousModule = $env:ACCOUNTING_RELEASE_MODULE
$env:ACCOUNTING_RELEASE_MODULE = $module
try {
    $previousErrorActionPreference = $ErrorActionPreference
    try {
        # Windows PowerShell can surface redirected native stderr as error records.
        $ErrorActionPreference = 'Continue'
        & docker @compose up --build --exit-code-from $service $service 2>&1 |
            ForEach-Object { $_.ToString() } |
            Tee-Object -FilePath $consoleLog -ErrorAction Stop |
            Write-Host
        $testExit = $LASTEXITCODE
    } finally {
        $ErrorActionPreference = $previousErrorActionPreference
    }

    $testContainers = @(& docker @compose ps --all --quiet $service)
    $copied = $false
    if ($LASTEXITCODE -eq 0 -and $testContainers.Count -eq 1) {
        $container = $testContainers[0]
        & docker cp "$($container):/tmp/release-validation/$reportName" $report
        $copied = $LASTEXITCODE -eq 0
    }

    if ($testExit -ne 0) {
        throw "A homologacao falhou (exit $testExit). Confira o log em $consoleLog"
    }

    if (-not $copied) {
        throw "O arquivo TRX ficou indisponivel. Confira o log em $consoleLog"
    }
} finally {
    try {
        & docker @compose down --volumes --rmi local
        $cleanupExit = $LASTEXITCODE
        if ($cleanupExit -ne 0) {
            Write-Warning "Falha ao limpar o projeto de teste $project."
        }
    } finally {
        $env:ACCOUNTING_RELEASE_MODULE = $previousModule
    }
}

if ($cleanupExit -ne 0) {
    throw "Os testes passaram, mas a limpeza do projeto $project falhou."
}

Write-Host "Homologacao automatizada aprovada para $module. Relatorio: $report"
