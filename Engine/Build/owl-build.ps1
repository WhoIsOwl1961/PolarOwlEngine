# NightOwl Engine — сборка проекта игры из командной строки.
# Одна команда: dotnet build проекта, ошибки — в build-errors.txt рядом с .csproj.
#
#   build.cmd                          — в папке проекта игры (Debug)
#   build.cmd -Configuration Release
#   Tools\owl-build.cmd Sandbox        — из папки движка: папка проекта или путь к .csproj
#
# build-errors.txt: по строке на ошибку — «файл:строка: код текст» (файл — относительно проекта).
# Пустой файл — ошибок нет. Код выхода: 0 — без ошибок, 1 — есть ошибки.
param(
    [Parameter(Position = 0)]
    [string]$Project = "",
    [string]$Configuration = "Debug"
)

$ErrorActionPreference = "Stop"
try { [Console]::OutputEncoding = [System.Text.Encoding]::UTF8 } catch { }

if ($Project -eq "") { $Project = (Get-Location).Path }
if (-not (Test-Path $Project)) { Write-Host "Не найдено: $Project" -ForegroundColor Red; exit 1 }
$Project = (Resolve-Path $Project).Path

if (Test-Path $Project -PathType Container) {
    $found = Get-ChildItem -Path $Project -Filter *.csproj | Sort-Object Name | Select-Object -First 1
    if (-not $found) { Write-Host "В папке нет .csproj: $Project" -ForegroundColor Red; exit 1 }
    $csproj = $found.FullName
} else {
    $csproj = $Project
}

$projectDir = Split-Path -Parent $csproj
$projectName = Split-Path -Leaf $csproj
$errorsFile = Join-Path $projectDir "build-errors.txt"
$log = Join-Path ([System.IO.Path]::GetTempPath()) ("owl-build-" + [guid]::NewGuid().ToString("N") + ".log")

Write-Host "dotnet build $projectName ($Configuration)..." -ForegroundColor Cyan
& dotnet build "$csproj" -c $Configuration -nologo -v:minimal "-flp:LogFile=$log;Encoding=UTF-8;ErrorsOnly;NoSummary"
$exitCode = $LASTEXITCODE

$errors = New-Object System.Collections.Generic.List[string]
$seen = @{}
$withPlace = '^(?<file>.+?)\((?<line>\d+)(,\d+)*\)\s*:\s*error\s+(?<code>[A-Za-z]+\d+)\s*:\s*(?<msg>.*?)(\s+\[[^\]]+\])?$'
$withoutPlace = '^(?<file>.+?)\s*:\s*error\s+(?<code>[A-Za-z]+\d+)\s*:\s*(?<msg>.*?)(\s+\[[^\]]+\])?$'

function Get-RelativePath([string]$path) {
    if ($path.StartsWith($projectDir, [System.StringComparison]::OrdinalIgnoreCase)) {
        return $path.Substring($projectDir.Length).TrimStart('\', '/')
    }
    return $path
}

if (Test-Path $log) {
    foreach ($raw in [System.IO.File]::ReadAllLines($log, [System.Text.Encoding]::UTF8)) {
        $text = $raw.Trim()
        if ($text -eq "") { continue }
        $entry = $null
        $m = [regex]::Match($text, $withPlace)
        if ($m.Success) {
            $entry = "{0}:{1}: {2} {3}" -f (Get-RelativePath $m.Groups['file'].Value), $m.Groups['line'].Value, $m.Groups['code'].Value, $m.Groups['msg'].Value
        } else {
            $m = [regex]::Match($text, $withoutPlace)
            if ($m.Success) {
                $entry = "{0}:0: {1} {2}" -f (Get-RelativePath $m.Groups['file'].Value), $m.Groups['code'].Value, $m.Groups['msg'].Value
            } elseif ($text -match 'error') {
                $entry = "{0}:0: {1}" -f $projectName, $text
            }
        }
        if ($entry -and -not $seen.ContainsKey($entry)) {
            $seen[$entry] = $true
            $errors.Add($entry)
        }
    }
    Remove-Item $log -Force -ErrorAction SilentlyContinue
}

if ($exitCode -ne 0 -and $errors.Count -eq 0) {
    $errors.Add(("{0}:0: dotnet build завершился с кодом {1}" -f $projectName, $exitCode))
}

[System.IO.File]::WriteAllLines($errorsFile, [string[]]$errors.ToArray(), (New-Object System.Text.UTF8Encoding($false)))

if ($errors.Count -eq 0) {
    Write-Host "Сборка без ошибок. $errorsFile — пустой." -ForegroundColor Green
    exit 0
}
Write-Host ("Ошибок: {0}. Список в {1}:" -f $errors.Count, $errorsFile) -ForegroundColor Red
foreach ($e in $errors) { Write-Host "  $e" }
exit 1
