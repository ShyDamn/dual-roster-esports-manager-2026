param([Parameter(Mandatory)][string]$WorkRoot)
$ErrorActionPreference='Stop'
$root=Join-Path ([IO.Path]::GetFullPath($WorkRoot)) ('launcher-fallback-'+[Guid]::NewGuid().ToString('N'))
$game=Join-Path $root 'game'
$profile=Join-Path $root 'profile'
$save=Join-Path $profile 'AppData\LocalLow\NeuronaGames\EsportsManager\Save\123'
$launcher=Join-Path $PSScriptRoot '..\launcher\Launch.ps1'
$windowsPowerShell=Join-Path $env:WINDIR 'System32\WindowsPowerShell\v1.0\powershell.exe'
$compiler=Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
New-Item -ItemType Directory -Path $game,$save | Out-Null
[IO.File]::WriteAllText((Join-Path $game 'GameAssembly.dll'),'Future Steam build fixture')
[IO.File]::WriteAllText((Join-Path $save 'SlotData.mpack'),'Original career')
$child=Join-Path $root 'Child.cs'
@'
using System;
using System.IO;
class Fixture
{
    static void Main(string[] args)
    {
        File.WriteAllLines(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "launched.txt"),
            new [] { Environment.GetEnvironmentVariable("DOORSTOP_DISABLE"),
                Environment.GetEnvironmentVariable("DUALROSTER_TEST_SAVE"),
                string.Join("|", args) });
    }
}
'@ | Set-Content -LiteralPath $child -Encoding UTF8
& $compiler /nologo "/out:$(Join-Path $game 'EsportsManager.exe')" $child
if($LASTEXITCODE -ne 0) { throw 'Launcher child fixture failed to compile.' }

function Check([bool]$Condition,[string]$Description) {
    if(!$Condition) { throw $Description }
    Write-Output "PASS $Description"
}

$originalProfile=$env:USERPROFILE
$originalTestSave=$env:DUALROSTER_TEST_SAVE
try {
    $env:USERPROFILE=$profile
    $env:DUALROSTER_TEST_SAVE='must not reach a production child'
    $launchRecord=Join-Path $game 'launched.txt'
    & $windowsPowerShell -NoProfile -ExecutionPolicy Bypass -File $launcher -GameRoot $game -NoUi -UpdateOnly 2>$null
    Check ($LASTEXITCODE -ne 0 -and !(Test-Path -LiteralPath $launchRecord)) 'Unknown builds stop under unattended launch'
    & $windowsPowerShell -NoProfile -ExecutionPolicy Bypass -File $launcher -GameRoot $game -NoUi -WithoutMod
    Check ($LASTEXITCODE -eq 0 -and (Test-Path -LiteralPath $launchRecord)) 'Explicit fallback starts the unmodded child'
    $seen=@(Get-Content -LiteralPath $launchRecord)
    Check ($seen[0] -eq 'TRUE' -and $seen[2] -eq '--doorstop-enabled|false') 'Fallback disables the Windows preloader for the child'
    Check ([string]::IsNullOrEmpty($seen[1])) 'Production child does not inherit isolated test environment variables'
    $snapshot=@(Get-ChildItem -LiteralPath (Join-Path $game 'DualRosterBackups') -Recurse -File -Filter 'SlotData.mpack')
    Check ($snapshot.Count -eq 1 -and [IO.File]::ReadAllText($snapshot[0].FullName) -eq 'Original career') 'Careers are backed up before fallback'
    Check ([IO.File]::ReadAllText((Join-Path $save 'SlotData.mpack')) -eq 'Original career') 'The launcher leaves the original career intact'

    [IO.File]::Delete($launchRecord)
    $receipt=@{Schema=1; LocalRuntimeLayout=1; Version='0.9.10'; GameHash=(Get-FileHash (Join-Path $game 'GameAssembly.dll')).Hash}
    $files=@{
        GameMetadataHash='EsportsManager_Data\il2cpp_data\Metadata\global-metadata.dat'
        LocalGameplaySha256='DualRoster\local-runtime\runtime\DualRoster.dll'
        LocalManifestSha256='DualRoster\local-runtime\runtime\workshop-loader.json'
        LocalLoaderSha256='BepInEx\plugins\DualRosterWorkshop\DualRoster.Workshop.dll'
        LocalInteropSha256='BepInEx\interop\EsportsManager.dll'
    }
    foreach($key in $files.Keys) {
        $path=Join-Path $game $files[$key]
        [void][IO.Directory]::CreateDirectory((Split-Path $path -Parent))
        [IO.File]::WriteAllText($path,$key)
        $receipt[$key]=(Get-FileHash -LiteralPath $path).Hash
    }
    $receipt | ConvertTo-Json | Set-Content -LiteralPath (Join-Path $game 'DualRoster\compatibility.json') -Encoding UTF8
    & $windowsPowerShell -NoProfile -ExecutionPolicy Bypass -File $launcher -GameRoot $game -NoUi
    Check ($LASTEXITCODE -eq 0 -and (Test-Path -LiteralPath $launchRecord) -and
        [string]::IsNullOrWhiteSpace([IO.File]::ReadAllText($launchRecord))) 'Verified local install starts normally without disable flags'

    [IO.File]::Delete($launchRecord)
    $legacy=Join-Path $game 'BepInEx\plugins\DualRosterLocalUpdate\DualRoster.dll'
    [void][IO.Directory]::CreateDirectory((Split-Path $legacy -Parent))
    [IO.File]::WriteAllText($legacy,'Legacy plugin left behind during migration')
    & $windowsPowerShell -NoProfile -ExecutionPolicy Bypass -File $launcher -GameRoot $game -NoUi 2>$null
    Check ($LASTEXITCODE -ne 0 -and !(Test-Path -LiteralPath $launchRecord)) 'A leftover directly loaded plugin blocks the modded start'
} finally {
    $env:USERPROFILE=$originalProfile
    $env:DUALROSTER_TEST_SAVE=$originalTestSave
}
