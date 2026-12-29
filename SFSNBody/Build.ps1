param(
    [string]$GameDir = "${env:ProgramFiles(x86)}\Steam\steamapps\common\Spaceflight Simulator\Spaceflight Simulator Game",
    [switch]$Test,
    [switch]$TestPacks,
    [string]$TestDir = (Join-Path $PSScriptRoot "test-bin")
)
$ErrorActionPreference = "Stop"
$managed = Join-Path $GameDir "Spaceflight Simulator_Data\Managed"
$sdk = (dotnet --list-sdks | Select-Object -Last 1)
if ($sdk -notmatch '^([^ ]+) \[(.+)\]') { throw "Instale o SDK .NET." }
$roslyn = Join-Path $Matches[2] "$($Matches[1])\Roslyn\bincore"
$compiler = Join-Path $roslyn "csc.dll"
$libs = "mscorlib","System","System.Core","netstandard","Assembly-CSharp","0Harmony",
        "UnityEngine.CoreModule","UnityEngine.IMGUIModule","UnityEngine.InputLegacyModule",
        "UnityEngine.Physics2DModule","UnityEngine.TextRenderingModule","UnityEngine.UIModule",
        "UnityEngine.UI","Unity.TextMeshPro"
$options = @("/noconfig","/nostdlib+","/deterministic+","/optimize+","/langversion:9","/nologo","/utf8output")
$options += $libs | ForEach-Object { "/reference:$managed\$_.dll" }
$output = Join-Path $PSScriptRoot "bin\SFSNBody"
New-Item -ItemType Directory -Force -Path $output | Out-Null
$dll = Join-Path $output "SFSNBody.dll"
$sources = (Get-ChildItem -Path "$PSScriptRoot\src\*.cs").FullName
dotnet $compiler @options /target:library "/out:$dll" @sources
if ($LASTEXITCODE) { throw "Falha na compilacao" }
Copy-Item -LiteralPath "$PSScriptRoot\art\N-Body-Eclipse-512.png" -Destination "$output\NBodyIcon.png" -Force
Write-Output $dll
if ($Test -or $TestPacks) {
    New-Item -ItemType Directory -Force -Path $TestDir | Out-Null
    $exe = Join-Path $TestDir "NBodyTests.dll"
    dotnet $compiler @options /target:exe "/out:$exe" "/reference:$dll" "$PSScriptRoot\tests\NBodyTests.cs"
    if ($LASTEXITCODE) { throw "Falha ao compilar testes" }
    Copy-Item -LiteralPath $dll -Destination $TestDir -Force
    Copy-Item -LiteralPath "$output\NBodyIcon.png" -Destination $TestDir -Force
    Copy-Item -LiteralPath "$roslyn\csc.runtimeconfig.json" -Destination "$TestDir\NBodyTests.runtimeconfig.json" -Force
    function Export-OrbitTestData([string]$folder,[string]$destination) {
        Get-ChildItem -LiteralPath $folder -Filter "*.txt" | ForEach-Object {
            $p = Get-Content -LiteralPath $_.FullName -Raw | ConvertFrom-Json
            $b = $p.BASE_DATA
            $o = $p.ORBIT_DATA
            $values = $_.BaseName,$b.radius,$b.gravity,$o.parent,$o.semiMajorAxis,$o.eccentricity,$o.argumentOfPeriapsis,$o.direction
            ($values | ForEach-Object { [Convert]::ToString($_, [cultureinfo]::InvariantCulture) }) -join "`t"
        } | Set-Content -LiteralPath $destination -Encoding UTF8
    }
    $systems=Join-Path $GameDir "Spaceflight Simulator_Data\Custom Solar Systems"
    $example=Join-Path $systems "Example\Planet Data"
    $data=Join-Path $TestDir "example.tsv"
    if (Test-Path -LiteralPath $example) {
        Export-OrbitTestData $example $data
    } else { $data = "-" }
    $packs=@()
    if ($TestPacks) {
        foreach ($pack in (Get-ChildItem -LiteralPath $systems -Directory)) {
            $folder=Join-Path $pack.FullName "Planet Data"
            if ($pack.Name -eq "Example" -or !(Test-Path -LiteralPath $folder)) { continue }
            $sample=Join-Path $TestDir ($pack.Name+".tsv")
            Export-OrbitTestData $folder $sample
            $packs+=$sample
        }
    }
    dotnet $exe $managed $data @packs
    if ($LASTEXITCODE) { throw "Falha nos testes" }
}
