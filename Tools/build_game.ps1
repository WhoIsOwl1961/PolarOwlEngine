# Сборка готовой игры для выпуска (Windows x64).
#   .\Tools\build_game.ps1                  — собрать Sandbox
#   .\Tools\build_game.ps1 -Project MyGame  — собрать свою игру (папка MyGame\MyGame.csproj)
# Результат: Build\<Project>\ (можно запускать и раздавать) и Build\<Project>-win-x64.zip.
# Внутри: один .exe (библиотеки игры и .NET зашиты в него — игроку ничего ставить не нужно),
# нативные .dll (окно, звук, физика), Assets, project.owl, NOTICE.txt и LICENSES.
param(
    [string]$Project = "Sandbox",
    [string]$Output = "Build"
)

$ErrorActionPreference = "Stop"
$root = Split-Path -Parent $PSScriptRoot
$projectFile = Join-Path $root "$Project\$Project.csproj"
$outDir = Join-Path $root "$Output\$Project"
$zip = Join-Path $root "$Output\$Project-win-x64.zip"

if (-not (Test-Path $projectFile)) { throw "Не найден проект: $projectFile" }
if (Test-Path $outDir) { Remove-Item $outDir -Recurse -Force }

Write-Host "Сборка $Project (Release, win-x64, .NET внутри)..." -ForegroundColor Cyan
dotnet publish $projectFile -c Release -r win-x64 --self-contained true -p:DebugType=none -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=false -p:GenerateDocumentationFile=false -p:AllowedReferenceRelatedFileExtensions=.pdb -o $outDir
if ($LASTEXITCODE -ne 0) { throw "dotnet publish завершился с ошибкой ($LASTEXITCODE)" }

# Проверка того, что требуют лицензии BRUTAL и сторонних библиотек.
$problems = @()
if (-not (Test-Path (Join-Path $outDir "NOTICE.txt"))) { $problems += "нет NOTICE.txt" }
if (-not (Test-Path (Join-Path $outDir "LICENSES"))) { $problems += "нет папки LICENSES" }
$logo = Join-Path $root "Engine\Resources\BrutalLogo.png"
if (-not (Test-Path $logo)) {
    $problems += "нет официального логотипа BRUTAL (Engine\Resources\BrutalLogo.png с ahwoo.com/brutal-branding) — заставка покажет только значок"
}
foreach ($p in $problems) { Write-Warning $p }

if (Test-Path $zip) { Remove-Item $zip -Force }
Compress-Archive -Path (Join-Path $outDir "*") -DestinationPath $zip
$size = [math]::Round(((Get-ChildItem $outDir -Recurse | Measure-Object Length -Sum).Sum / 1MB), 1)
Write-Host "Готово: $outDir ($size МБ)" -ForegroundColor Green
Write-Host "Архив:  $zip" -ForegroundColor Green
