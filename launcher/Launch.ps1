param([string]$GameRoot, [switch]$UpdateOnly, [switch]$NoUi, [switch]$WithoutMod,
      [Parameter(Position=0)][string]$GameExe,
      [Parameter(ValueFromRemainingArguments=$true)][string[]]$GameArguments)
$ErrorActionPreference='Stop'
# Steam can inherit PSModulePath from PowerShell 7 or another launcher. Restore
# this host's built-in module path before resolving Windows PowerShell cmdlets.
$nativeModules=Join-Path $PSHOME 'Modules'
$env:PSModulePath=$nativeModules+[IO.Path]::PathSeparator+$env:PSModulePath
Import-Module (Join-Path $nativeModules 'Microsoft.PowerShell.Management\Microsoft.PowerShell.Management.psd1') -ErrorAction Stop
Import-Module (Join-Path $nativeModules 'Microsoft.PowerShell.Utility\Microsoft.PowerShell.Utility.psd1') -ErrorAction Stop
. (Join-Path $PSScriptRoot 'Update.Core.ps1')
if(![Environment]::Is64BitProcess) {
    $host64=Join-Path $env:WINDIR 'Sysnative\WindowsPowerShell\v1.0\powershell.exe'
    $arguments=@('-NoProfile','-ExecutionPolicy','Bypass','-WindowStyle','Hidden','-File',$PSCommandPath)
    if($GameRoot) { $arguments+=@('-GameRoot',$GameRoot) }
    if($UpdateOnly) { $arguments+='-UpdateOnly' }
    if($NoUi) { $arguments+='-NoUi' }
    if($WithoutMod) { $arguments+='-WithoutMod' }
    if($GameExe) { $arguments+=@('-GameExe',$GameExe) }
    $arguments+=@($GameArguments)
    $start64=New-Object Diagnostics.ProcessStartInfo
    $start64.FileName=$host64; $start64.UseShellExecute=$false
    $start64.Arguments=($arguments | ForEach-Object { ConvertTo-DrArgument $_ }) -join ' '
    $process64=[Diagnostics.Process]::Start($start64)
    while(!$process64.WaitForExit(1000)) { }
    exit $process64.ExitCode
}
if(!$GameRoot) { $GameRoot=Split-Path $PSScriptRoot -Parent }
$GameRoot=[IO.Path]::GetFullPath($GameRoot)
$expectedExe=Get-DrInside $GameRoot 'EsportsManager.exe'
if(!$GameExe) { $GameExe=$expectedExe }
if([IO.Path]::GetFullPath($GameExe) -ne $expectedExe) { throw 'The launcher only starts its own Esports Manager installation.' }
$russian=[Globalization.CultureInfo]::CurrentUICulture.Name -like 'ru*'
$languageFile=Get-DrInside $GameRoot 'DualRoster\language.txt'
if(Test-Path -LiteralPath $languageFile) { $russian=(Get-Content -LiteralPath $languageFile -Raw).Trim() -eq 'ru' }
function Say([string]$Ru,[string]$En) { if($russian) { return $Ru } else { return $En } }
$form=$null; $label=$null; $progressBar=$null
if(!$NoUi) {
    Add-Type -AssemblyName System.Windows.Forms
    Add-Type -AssemblyName System.Drawing
    $form=New-Object Windows.Forms.Form
    $form.Text='Dual Roster'; $form.Width=600; $form.Height=160
    $form.StartPosition='CenterScreen'; $form.FormBorderStyle='FixedDialog'; $form.MaximizeBox=$false; $form.MinimizeBox=$false
    $label=New-Object Windows.Forms.Label; $label.Left=18; $label.Top=16; $label.Width=550; $label.Height=50
    $label.Text=(Say 'Проверка обновления Workshop…' 'Checking the Workshop update…')
    $form.Controls.Add($label)
    $progressBar=New-Object Windows.Forms.ProgressBar; $progressBar.Left=18; $progressBar.Top=75; $progressBar.Width=550; $progressBar.Style='Marquee'
    $form.Controls.Add($progressBar); $form.Show(); [Windows.Forms.Application]::DoEvents()
}
$logPath=Get-DrInside $GameRoot 'DualRoster\launcher.log'
New-Item -ItemType Directory -Path (Split-Path $logPath) -Force | Out-Null
function Log([string]$Message) {
    if((Test-Path -LiteralPath $logPath) -and (Get-Item -LiteralPath $logPath).Length -gt 262144) { Move-Item -LiteralPath $logPath -Destination ($logPath+'.previous') -Force }
    Add-Content -LiteralPath $logPath -Value ([DateTime]::UtcNow.ToString('o')+' '+$Message) -Encoding UTF8
}
function Pump {
    if($form) {
        [Windows.Forms.Application]::DoEvents()
        if($form.IsDisposed) { throw 'Update cancelled; the game was not started.' }
    }
}
function Get-WorkshopDirectory {
    if(-not ('DualRosterSteam' -as [type])) { Add-Type -Path (Join-Path $PSScriptRoot 'SteamBridge.cs') }
    $native=Get-DrInside $GameRoot 'EsportsManager_Data\Plugins\x86_64\steam_api64.dll'
    if([DualRosterSteam]::LoadLibrary($native) -eq [IntPtr]::Zero) { throw 'Cannot load the installed Steam API.' }
    $previousAppId=$env:SteamAppId
    $env:SteamAppId='2749950'
    $initialized=$false
    try {
        $initialized=[DualRosterSteam]::SteamAPI_Init()
        if(!$initialized) { return }
        $ugc=[DualRosterSteam]::SteamAPI_SteamUGC_v020()
        if($ugc -eq [IntPtr]::Zero) { throw 'Steam Workshop is unavailable.' }
        $item=[uint64]3819071177
        $deadline=[DateTime]::UtcNow.AddSeconds(120)
        $requested=$false
        while($true) {
            $state=[DualRosterSteam]::SteamAPI_ISteamUGC_GetItemState($ugc,$item)
            if(($state -band 1) -eq 0) { return }
            if(($state -band 4) -ne 0 -and ($state -band 56) -eq 0) {
                return [DualRosterSteam]::Folder($ugc,$item)
            }
            if(!$requested) { $requested=[DualRosterSteam]::SteamAPI_ISteamUGC_DownloadItem($ugc,$item,$true) }
            if([DateTime]::UtcNow -gt $deadline) { throw 'Steam download did not finish. Retry after Steam finishes downloading.' }
            Pump
            [DualRosterSteam]::SteamAPI_RunCallbacks()
            Start-Sleep -Milliseconds 250
        }
    } finally {
        if($initialized) { [DualRosterSteam]::SteamAPI_Shutdown() }
        $env:SteamAppId=$previousAppId
    }
}
function Get-CompatibleInstallation([string]$GameHash) {
    $receipt=Read-DrCompatibility $GameRoot
    if($receipt -and $receipt.PSObject.Properties['GameMetadataHash'] -and
        (Test-DrGameFingerprint $GameRoot $receipt $GameHash)) { return $receipt }
}
function Prepare-ModdedStart([IO.FileStream]$Lease) {
    $assembly=Get-DrInside $GameRoot 'GameAssembly.dll'
    $currentHash=Get-DrHash $assembly
    foreach($legacy in @('DualRosterLocalUpdate','DualRoster')) {
        if(Test-Path -LiteralPath (Get-DrInside $GameRoot "BepInEx\plugins\$legacy\DualRoster.dll")) {
            throw 'An unmanaged gameplay plugin is still in BepInEx/plugins. Migrate the local installation before updating.'
        }
    }
    $installed=Get-CompatibleInstallation $currentHash
    if($installed -and (Get-DrLocalVersion $GameRoot $currentHash)) {
        Log ("Ready: verified local runtime "+$installed.Version)
        return
    }

    $package=Get-WorkshopDirectory
    if($package) {
        if($label) { $label.Text=(Say 'Проверяю совместимость и сохраняю резервные копии…' 'Verifying compatibility and backing up files…') }
        Pump
        $result=Invoke-DrUpdate -Package $package -GameRoot $GameRoot -SaveRoot $saveRoot -UpdateLock $Lease -RequireMetadataIdentity -Progress {
            param($done,$total)
            if($progressBar) { $progressBar.Style='Continuous'; $progressBar.Value=[int](100*$done/$total) }
            Pump
        }
        Log ("Workshop: version="+$result.Version+' changed='+$result.Changed+' backup='+$result.Backup)
    }
    $installed=Get-CompatibleInstallation (Get-DrHash $assembly)
    if(!$installed -or $installed.PSObject.Properties['LocalGameplaySha256']) {
        throw 'No verified mod components for the installed game build.'
    }
    Log ("Ready: compatible Workshop components "+$installed.Version)
}
function Close-Progress {
    if($form -and !$form.IsDisposed) { $form.Close(); $form.Dispose() }
}

$saveRoot=Join-Path $env:USERPROFILE 'AppData\LocalLow\NeuronaGames\EsportsManager\Save'
$lease=$null
try {
    if($WithoutMod -and $UpdateOnly) { throw 'Choose either WithoutMod or UpdateOnly.' }
    if(@($GameArguments) -match '^(--?doorstop(?:[-_=]|$)|--?bepinex(?:[-_=]|$))') {
        throw 'Loader overrides are not accepted by the Dual Roster launcher.'
    }
    $lease=Enter-DrUpdateLock $GameRoot
    Assert-DrGameStopped $GameRoot
    $vanilla=[bool]$WithoutMod
    if(!$vanilla) {
        Repair-DrInterruptedUpdate $GameRoot -UpdateLock $lease
        try { Prepare-ModdedStart $lease }
        catch {
            Log ('Mod unavailable: '+$_.Exception.Message)
            if($NoUi -or $UpdateOnly -or ($form -and $form.IsDisposed)) { throw }
            Close-Progress
            $question=Say 'Совместимый мод сейчас недоступен. Запустить игру без мода? Перед запуском будет создана копия сохранений. Игра по-прежнему увидит текущие карьеры.' 'The compatible mod is currently unavailable. Start without the mod? A backup is made before launch. The game still sees your current careers.'
            $choice=[Windows.Forms.MessageBox]::Show($question,'Dual Roster','YesNo','Warning','Button2')
            if($choice -ne 'Yes') { exit 0 }
            $vanilla=$true
        }
    }
    if($UpdateOnly) {
        Close-Progress
        Write-Output 'Dual Roster compatibility verified; game was not started.'
        exit 0
    }
    if($vanilla) {
        if($label -and !$form.IsDisposed) { $label.Text=(Say 'Создаю копию карьеры перед запуском…' 'Backing up careers before launch…') }
        $backup=Get-DrInside $GameRoot ('DualRosterBackups\vanilla-'+[DateTime]::UtcNow.ToString('yyyyMMdd-HHmmss-fff')+'-'+[guid]::NewGuid().ToString('N')+'\Save')
        $snapshot=Copy-DrCareerSnapshot $saveRoot $backup -SkipHistoricalBackups -Progress {
            if($form -and !$form.IsDisposed) { Pump }
        }
        Log ("Ready: unmodded launch, "+$snapshot.Files+" career files copied to "+$snapshot.Path)
    }

    Close-Progress
    Assert-DrGameStopped $GameRoot
    $start=New-Object Diagnostics.ProcessStartInfo
    $start.FileName=$GameExe; $start.WorkingDirectory=$GameRoot; $start.UseShellExecute=$false
    foreach($name in @($start.EnvironmentVariables.Keys)) {
        if($name -match '^(DUALROSTER_|DOORSTOP_)') { $start.EnvironmentVariables.Remove($name) }
    }
    $start.EnvironmentVariables['SteamAppId']='2749950'
    $arguments=@($GameArguments | Where-Object { $null -ne $_ })
    if($vanilla) {
        $start.EnvironmentVariables['DOORSTOP_DISABLE']='TRUE'
        $arguments+=@('--doorstop-enabled','false')
    }
    $start.Arguments=($arguments | ForEach-Object { ConvertTo-DrArgument $_ }) -join ' '
    $process=[Diagnostics.Process]::Start($start)
    try {
        while(!$process.WaitForExit(1000)) { }
        exit $process.ExitCode
    } finally { $process.Dispose() }
} catch {
    if($lease) { Log ('Failed: '+$_.Exception.Message) }
    Close-Progress
    if(!$NoUi) {
        $message=Say 'Игра не запущена. Подробности в журнале загрузчика.' 'The game was not started. See the launcher log for details.'
        [Windows.Forms.MessageBox]::Show(($message+[Environment]::NewLine+$logPath),'Dual Roster','OK','Warning') | Out-Null
    }
    Write-Error $_
    exit 1
} finally {
    Close-Progress
    if($lease) { $lease.Dispose() }
}
