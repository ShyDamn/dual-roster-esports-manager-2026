Set-StrictMode -Version 2
$ErrorActionPreference='Stop'

function Get-DrHash([string]$Path) { return (Get-FileHash -LiteralPath $Path -Algorithm SHA256).Hash }
function ConvertTo-DrArgument([AllowEmptyString()][string]$Value) {
    if($Value.Length -and $Value -notmatch '[\s"]') { return $Value }
    $escaped=[regex]::Replace($Value,'(\\*)"','$1$1\"')
    $escaped=[regex]::Replace($escaped,'(\\+)$','$1$1')
    return '"'+$escaped+'"'
}
function Assert-DrNoLinkedPath([string]$Path) {
    $cursor=[IO.Path]::GetFullPath($Path)
    $volume=[IO.Path]::GetPathRoot($cursor)
    if($cursor.Length -gt $volume.Length) { $cursor=$cursor.TrimEnd('\') }
    while($cursor) {
        try {
            if([IO.File]::GetAttributes($cursor) -band [IO.FileAttributes]::ReparsePoint) {
                throw 'Reparse points are not allowed in update paths.'
            }
        } catch [IO.FileNotFoundException] {
        } catch [IO.DirectoryNotFoundException] {
        }
        $parent=[IO.Directory]::GetParent($cursor)
        if(!$parent) { return }
        $cursor=$parent.FullName
    }
}
function Get-DrInside([string]$Root,[string]$Relative) {
    if([string]::IsNullOrEmpty($Relative) -or [IO.Path]::IsPathRooted($Relative)) { throw 'An update path must be relative.' }
    foreach($part in ($Relative -split '[\\/]')) {
        if(!$part -or $part -match '[<>:"|?*\x00-\x1f]|[ .]$' -or
            $part -match '^(CON|CONIN\$|CONOUT\$|PRN|AUX|NUL|COM[1-9\u00b9\u00b2\u00b3]|LPT[1-9\u00b9\u00b2\u00b3])(?: *\.|$)') {
            throw 'Invalid Windows path segment.'
        }
    }
    $base=[IO.Path]::GetFullPath($Root).TrimEnd('\')+'\'
    $path=[IO.Path]::GetFullPath((Join-Path $base $Relative))
    if(!$path.StartsWith($base,[StringComparison]::OrdinalIgnoreCase)) { throw 'Package path escapes its root.' }
    Assert-DrNoLinkedPath $path
    return $path
}
function Test-DrAllowed([string]$Path) {
    return $Path -match '^(BepInEx\\(interop\\[A-Za-z0-9._-]+|core\\(Il2CppInterop\.Runtime|TerraFX\.Interop\.Windows)\.dll|plugins\\DualRosterWorkshop\\DualRoster\.Workshop\.dll)|DualRoster\\(Launch\.ps1|Update\.Core\.ps1|SteamBridge\.cs|compatibility\.json))$'
}
function Read-DrJson([string]$Path,[int]$Limit) {
    $stream=[IO.File]::Open($Path,[IO.FileMode]::Open,[IO.FileAccess]::Read,[IO.FileShare]::Read)
    try {
        if($stream.Length -eq 0 -or $stream.Length -gt $Limit) { throw 'Invalid update JSON size.' }
        $reader=New-Object IO.StreamReader($stream)
        try { return (ConvertFrom-Json -InputObject $reader.ReadToEnd() -ErrorAction Stop) }
        finally { $reader.Dispose() }
    } finally { $stream.Dispose() }
}
function Test-DrHash([object]$Value) {
    return $Value -is [string] -and $Value -match '^[A-Fa-f0-9]{64}\z'
}
function Test-DrReceipt([object]$Receipt) {
    $version=[version]'0.0'
    return $Receipt -is [pscustomobject] -and $Receipt.PSObject.Properties['Schema'] -and
        $Receipt.PSObject.Properties['GameHash'] -and $Receipt.PSObject.Properties['Version'] -and
        ($Receipt.Schema -is [int] -or $Receipt.Schema -is [long]) -and $Receipt.Schema -eq 1 -and (Test-DrHash $Receipt.GameHash) -and
        $Receipt.Version -is [string] -and [version]::TryParse($Receipt.Version,[ref]$version)
}
function Read-DrCompatibility([string]$GameRoot) {
    $path=Get-DrInside $GameRoot 'DualRoster\compatibility.json'
    if(!(Test-Path -LiteralPath $path -PathType Leaf)) { return }
    try { $receipt=Read-DrJson $path 262144 }
    catch { return }
    if(Test-DrReceipt $receipt) { return $receipt }
}
function Test-DrGameFingerprint([string]$GameRoot,[object]$Receipt,[string]$GameHash) {
    if(!$Receipt -or $Receipt.GameHash -ne $GameHash) { return $false }
    $metadata=$Receipt.PSObject.Properties['GameMetadataHash']
    if(!$metadata) { return $true }
    $path=Get-DrInside $GameRoot 'EsportsManager_Data\il2cpp_data\Metadata\global-metadata.dat'
    return (Test-DrHash $metadata.Value) -and (Test-Path -LiteralPath $path -PathType Leaf) -and
        (Get-DrHash $path) -eq $metadata.Value
}
function Get-DrLocalVersion([string]$GameRoot,[string]$GameHash) {
    $receipt=Read-DrCompatibility $GameRoot
    if(!(Test-DrGameFingerprint $GameRoot $receipt $GameHash) -or !$receipt.PSObject.Properties['LocalGameplaySha256']) { return }
    $files=@{
        LocalGameplaySha256='BepInEx\plugins\DualRosterLocalUpdate\DualRoster.dll'
        LocalLoaderSha256='BepInEx\plugins\DualRosterWorkshop\DualRoster.Workshop.dll'
        LocalInteropSha256='BepInEx\interop\EsportsManager.dll'
    }
    $layout=$receipt.PSObject.Properties['LocalRuntimeLayout']
    if($layout -and $layout.Value -eq 1) {
        $files.LocalGameplaySha256='DualRoster\local-runtime\runtime\DualRoster.dll'
        $files.LocalManifestSha256='DualRoster\local-runtime\runtime\workshop-loader.json'
    } elseif($layout -and $layout.Value -ne 0) { return }
    foreach($name in $files.Keys) {
        $property=$receipt.PSObject.Properties[$name]
        if(!$property -or !(Test-DrHash $property.Value)) { return }
        $target=Get-DrInside $GameRoot $files[$name]
        if(!(Test-Path -LiteralPath $target -PathType Leaf) -or (Get-DrHash $target) -ne $property.Value) { return }
    }
    $components=$receipt.PSObject.Properties['LocalComponents']
    if($components) {
        if($components.Value -isnot [array] -or !$components.Value.Count -or $components.Value.Count -gt 1024) { return }
        $seen=@{}
        foreach($entry in $components.Value) {
            if($entry -isnot [pscustomobject] -or !$entry.PSObject.Properties['Path'] -or !$entry.PSObject.Properties['Hash']) { return }
            $relative=([string]$entry.Path).Replace('/','\')
            if((!(Test-DrAllowed $relative) -and $relative -notin $files.Values) -or
                $seen.ContainsKey($relative) -or !(Test-DrHash $entry.Hash)) { return }
            $seen[$relative]=$true
            $target=Get-DrInside $GameRoot $relative
            if(!(Test-Path -LiteralPath $target -PathType Leaf) -or (Get-DrHash $target) -ne $entry.Hash) { return }
        }
    }
    return $receipt.Version
}
function Read-DrPackage([string]$Package,[string]$GameRoot) {
    $manifestPath=Get-DrInside $Package 'runtime\workshop-loader.json'
    $manifest=Read-DrJson $manifestPath 16384
    $gameHash=Get-DrHash (Get-DrInside $GameRoot 'GameAssembly.dll')
    if(!(Test-DrReceipt $manifest) -or $manifest.LoaderApi -ne 1 -or $manifest.WorkshopId -ne 3819071177 -or
        $manifest.BootstrapApi -ne 1 -or !(Test-DrGameFingerprint $GameRoot $manifest $gameHash)) {
        throw 'No compatible published package for this game build.'
    }
    if(!(Test-DrHash $manifest.Sha256) -or $manifest.Sha256 -ne (Get-DrHash (Get-DrInside $Package 'runtime\DualRoster.dll'))) {
        throw 'Gameplay package checksum mismatch.'
    }
    $fileManifest=Get-DrInside $Package 'payload-manifest.json'
    $entries=@(Read-DrJson $fileManifest 1048576)
    if(!$entries.Count -or $entries.Count -gt 1024) { throw 'Invalid payload entry count.' }
    $seen=@{}
    foreach($entry in $entries) {
        $relative=([string]$entry.Path).Replace('/','\')
        if(!(Test-DrAllowed $relative) -or $seen.ContainsKey($relative) -or !(Test-DrHash $entry.Hash)) { throw "Invalid payload entry: $relative" }
        $seen[$relative]=$true
        $source=Get-DrInside $Package ('payload\'+$relative)
        $null=Get-DrInside $GameRoot $relative
        if(!(Test-Path -LiteralPath $source -PathType Leaf) -or (Get-DrHash $source) -ne $entry.Hash) { throw "Payload checksum mismatch: $relative" }
        if($relative -ieq 'DualRoster\compatibility.json') {
            $receipt=Read-DrJson $source 16384
            if(!(Test-DrReceipt $receipt) -or !(Test-DrGameFingerprint $GameRoot $receipt $gameHash) -or
                $receipt.Version -ne $manifest.Version -or $receipt.PSObject.Properties['LocalGameplaySha256']) {
                throw 'The package compatibility receipt does not match its manifest.'
            }
            $expectedMetadata=$manifest.PSObject.Properties['GameMetadataHash']
            if($expectedMetadata -and (!$receipt.PSObject.Properties['GameMetadataHash'] -or
                $receipt.GameMetadataHash -ne $expectedMetadata.Value)) {
                throw 'The package compatibility receipt does not contain its metadata fingerprint.'
            }
        }
        $entry.Path=$relative
    }
    return [pscustomobject]@{ Manifest=$manifest; Entries=$entries }
}
function Enter-DrUpdateLock([string]$GameRoot) {
    $path=Get-DrInside $GameRoot 'DualRoster\update.lock'
    [void][IO.Directory]::CreateDirectory((Split-Path $path -Parent))
    $path=Get-DrInside $GameRoot 'DualRoster\update.lock'
    try { return [IO.File]::Open($path,[IO.FileMode]::OpenOrCreate,[IO.FileAccess]::ReadWrite,[IO.FileShare]::None) }
    catch [IO.IOException] { throw 'Cannot acquire the installation lock. Check whether another Dual Roster launch or update is already in progress.' }
}
function Assert-DrUpdateLock([string]$GameRoot,[IO.FileStream]$UpdateLock) {
    if(!$UpdateLock.CanWrite -or $UpdateLock.Name -ne (Get-DrInside $GameRoot 'DualRoster\update.lock')) {
        throw 'The installation lock is not held for this game directory.'
    }
}
function Assert-DrGameStopped([string]$GameRoot) {
    $exe=Get-DrInside $GameRoot 'EsportsManager.exe'
    if(@(Get-Process EsportsManager -ErrorAction SilentlyContinue | Where-Object { !$_.Path -or $_.Path -eq $exe }).Count) {
        throw 'Close the game before updating its components.'
    }
}
function Get-DrTargetHash([string]$Path) {
    if(Test-Path -LiteralPath $Path -PathType Leaf) { return Get-DrHash $Path }
    if(Test-Path -LiteralPath $Path) { throw "Expected a component file at $Path." }
    return ''
}
function Write-DrUpdateRecord([string]$Path,[object]$Record) {
    $temporary=$Path+'.'+[guid]::NewGuid().ToString('N')+'.tmp'
    try {
        $bytes=[Text.Encoding]::UTF8.GetBytes((ConvertTo-Json -InputObject $Record -Depth 6))
        $stream=[IO.File]::Open($temporary,[IO.FileMode]::CreateNew,[IO.FileAccess]::Write,[IO.FileShare]::None)
        try {
            $stream.Write($bytes,0,$bytes.Length)
            $stream.Flush($true)
        } finally { $stream.Dispose() }
        if(Test-Path -LiteralPath $Path) { [IO.File]::Replace($temporary,$Path,[NullString]::Value) }
        else { [IO.File]::Move($temporary,$Path) }
    } finally {
        if(Test-Path -LiteralPath $temporary -PathType Leaf) { Remove-Item -LiteralPath $temporary -Force }
    }
}
function Copy-DrStreamToNewFile([IO.FileStream]$Source,[string]$Target) {
    $output=[IO.File]::Open($Target,[IO.FileMode]::CreateNew,[IO.FileAccess]::Write,[IO.FileShare]::None)
    try {
        $Source.CopyTo($output)
        $output.Flush($true)
    } finally { $output.Dispose() }
}
function Copy-DrVerifiedFile([string]$Source,[string]$Target,[string]$SourceHash,[string]$ExpectedTargetHash,[string]$ChecksumError='Component checksum mismatch') {
    [void][IO.Directory]::CreateDirectory((Split-Path $Target -Parent))
    $temporary=$Target+'.dr-'+[guid]::NewGuid().ToString('N')+'.tmp'
    try {
        $inputStream=[IO.File]::Open($Source,[IO.FileMode]::Open,[IO.FileAccess]::Read,[IO.FileShare]::Read)
        try { Copy-DrStreamToNewFile $inputStream $temporary }
        finally { $inputStream.Dispose() }
        if((Get-DrHash $temporary) -ne $SourceHash) { throw "${ChecksumError}: $Source" }
        if((Get-DrTargetHash $Target) -ne $ExpectedTargetHash) { throw "Component changed outside the updater: $Target" }
        if($ExpectedTargetHash) { [IO.File]::Replace($temporary,$Target,[NullString]::Value) }
        else { [IO.File]::Move($temporary,$Target) }
    } finally {
        if(Test-Path -LiteralPath $temporary -PathType Leaf) { Remove-Item -LiteralPath $temporary -Force }
    }
}
function Read-DrUpdateRecord([string]$GameRoot,[string]$Backup) {
    $record=Read-DrJson (Get-DrInside $Backup 'update.json') 1048576
    if($record -isnot [pscustomobject] -or $record.Product -isnot [string] -or $record.Product -ne 'DualRoster' -or
        $record.GameRoot -isnot [string] -or $record.GameRoot -ne [IO.Path]::GetFullPath($GameRoot) -or
        $record.State -isnot [string] -or $record.State -notin @('Applying','Complete','RolledBack') -or
        $record.Changes -isnot [array] -or !$record.Changes.Count -or $record.Changes.Count -gt 1024) {
        throw 'Invalid recovery record.'
    }
    return $record
}
function Restore-DrUpdate([string]$GameRoot,[string]$Backup) {
    $record=Read-DrUpdateRecord $GameRoot $Backup
    if($record.State -ne 'Applying') { return }
    $seen=@{}
    $restore=@(foreach($entry in $record.Changes) {
        if(!(Test-DrAllowed $entry.Path) -or $seen.ContainsKey($entry.Path) -or !(Test-DrHash $entry.Hash) -or
            $entry.Existed -isnot [bool] -or ($entry.Existed -and !(Test-DrHash $entry.OldHash)) -or
            (!$entry.Existed -and $entry.OldHash -cne '')) { throw 'Invalid recovery entry.' }
        $seen[$entry.Path]=$true
        $target=Get-DrInside $GameRoot $entry.Path
        $current=Get-DrTargetHash $target
        if($current -eq $entry.OldHash) { continue }
        if($current -ne $entry.Hash) { throw "Update recovery found an externally changed file: $($entry.Path)" }
        $source=$null
        if($entry.Existed) {
            $source=Get-DrInside $Backup ('original\'+$entry.Path)
            if((Get-DrTargetHash $source) -ne $entry.OldHash) { throw 'Backup checksum mismatch.' }
        }
        [pscustomobject]@{Target=$target;Source=$source;Entry=$entry}
    })
    foreach($item in $restore) {
        if($item.Source) {
            Copy-DrVerifiedFile $item.Source $item.Target $item.Entry.OldHash $item.Entry.Hash
        } else {
            if((Get-DrTargetHash $item.Target) -ne $item.Entry.Hash) {
                throw "Update recovery found an externally changed file: $($item.Entry.Path)"
            }
            [IO.File]::Delete($item.Target)
        }
    }
    $record.State='RolledBack'
    Write-DrUpdateRecord (Get-DrInside $Backup 'update.json') $record
}
function Repair-DrInterruptedUpdate([string]$GameRoot,[IO.FileStream]$UpdateLock) {
    $ownsLock=$null -eq $UpdateLock
    if($ownsLock) { $UpdateLock=Enter-DrUpdateLock $GameRoot }
    try {
        Assert-DrUpdateLock $GameRoot $UpdateLock
        $root=Get-DrInside $GameRoot 'DualRosterBackups'
        if(!(Test-Path -LiteralPath $root)) { return }
        foreach($directory in Get-ChildItem -LiteralPath $root -Directory -Filter 'update-*' -Force) {
            $record=Get-DrInside $root ($directory.Name+'\update.json')
            if((Test-Path -LiteralPath $record) -and
                (Read-DrUpdateRecord $GameRoot $directory.FullName).State -eq 'Applying') {
                Assert-DrGameStopped $GameRoot
                Restore-DrUpdate $GameRoot $directory.FullName
            }
        }
    } finally { if($ownsLock) { $UpdateLock.Dispose() } }
}
function Copy-DrCareerSnapshot([string]$SaveRoot,[string]$Destination,[switch]$SkipHistoricalBackups,[scriptblock]$Progress) {
    $sourceBase=[IO.Path]::GetFullPath($SaveRoot).TrimEnd('\')+'\'
    $destinationBase=[IO.Path]::GetFullPath($Destination).TrimEnd('\')+'\'
    if($sourceBase.StartsWith($destinationBase,[StringComparison]::OrdinalIgnoreCase) -or
        $destinationBase.StartsWith($sourceBase,[StringComparison]::OrdinalIgnoreCase)) {
        throw 'The career snapshot must be outside the save directory.'
    }
    Assert-DrNoLinkedPath $sourceBase
    Assert-DrNoLinkedPath $destinationBase
    if(!(Test-Path -LiteralPath $sourceBase -PathType Container)) {
        if(Test-Path -LiteralPath $SaveRoot) { throw 'The save directory is not a directory.' }
        return [pscustomobject]@{Path=$Destination;Files=0}
    }
    if(Test-Path -LiteralPath $Destination) {
        if(!(Test-Path -LiteralPath $Destination -PathType Container) -or
            @(Get-ChildItem -LiteralPath $Destination -Force | Select-Object -First 1).Count) {
            throw 'The career snapshot directory must be empty.'
        }
    }
    [void][IO.Directory]::CreateDirectory($destinationBase)
    $pending=New-Object 'Collections.Generic.Stack[string]'
    $pending.Push($sourceBase)
    $copied=0
    while($pending.Count) {
        $parent=$pending.Pop()
        Assert-DrNoLinkedPath $parent
        foreach($item in Get-ChildItem -LiteralPath $parent -Force) {
            if($item.Attributes -band [IO.FileAttributes]::ReparsePoint) { throw 'Career snapshot contains a reparse point.' }
            if($item.PSIsContainer -and $SkipHistoricalBackups -and $item.Name -eq 'Backups') { continue }
            $relative=$item.FullName.Substring($sourceBase.Length)
            $target=Get-DrInside $destinationBase $relative
            if($item.PSIsContainer) {
                [void][IO.Directory]::CreateDirectory($target)
                $pending.Push($item.FullName)
                continue
            }
            Assert-DrNoLinkedPath $item.FullName
            $source=[IO.File]::Open($item.FullName,[IO.FileMode]::Open,[IO.FileAccess]::Read,[IO.FileShare]::Read)
            try {
                Copy-DrStreamToNewFile $source $target
                $source.Position=0
                $sha=[Security.Cryptography.SHA256]::Create()
                try { $expected=[BitConverter]::ToString($sha.ComputeHash($source)).Replace('-','') }
                finally { $sha.Dispose() }
                if((Get-DrHash $target) -ne $expected) { throw "Career snapshot checksum mismatch: $relative" }
            } finally { $source.Dispose() }
            $copied++
            if($Progress) { & $Progress }
        }
    }
    return [pscustomobject]@{Path=$Destination;Files=$copied}
}
function Invoke-DrUpdate([string]$Package,[string]$GameRoot,[string]$SaveRoot,[scriptblock]$BeforeWrite,[scriptblock]$Progress,
    [IO.FileStream]$UpdateLock,[switch]$RequireMetadataIdentity) {
    $GameRoot=[IO.Path]::GetFullPath($GameRoot)
    $ownsLock=$null -eq $UpdateLock
    if($ownsLock) { $UpdateLock=Enter-DrUpdateLock $GameRoot }
    try {
        Assert-DrUpdateLock $GameRoot $UpdateLock
        Assert-DrGameStopped $GameRoot
        Repair-DrInterruptedUpdate $GameRoot -UpdateLock $UpdateLock
        $packageInfo=Read-DrPackage $Package $GameRoot
        $receiptPath='DualRoster\compatibility.json'
        if($RequireMetadataIdentity -and (!$packageInfo.Manifest.PSObject.Properties['GameMetadataHash'] -or
            $receiptPath -notin $packageInfo.Entries.Path)) {
            throw 'The package must include a compatibility receipt with a verified game metadata fingerprint.'
        }
        $installed=Read-DrCompatibility $GameRoot
        if((Test-DrGameFingerprint $GameRoot $installed $packageInfo.Manifest.GameHash) -and
            (!$RequireMetadataIdentity -or $installed.PSObject.Properties['GameMetadataHash']) -and
            [version]$installed.Version -gt [version]$packageInfo.Manifest.Version -and
            (!$installed.PSObject.Properties['LocalGameplaySha256'] -or
                (Get-DrLocalVersion $GameRoot $packageInfo.Manifest.GameHash))) {
            return [pscustomobject]@{Changed=0;Backup=$null;Version=$installed.Version;SkippedOlderPackage=$true}
        }
        return Install-DrPackage $Package $GameRoot $SaveRoot $packageInfo $BeforeWrite $Progress
    } finally { if($ownsLock) { $UpdateLock.Dispose() } }
}
function Install-DrPackage([string]$Package,[string]$GameRoot,[string]$SaveRoot,[object]$PackageInfo,
    [scriptblock]$BeforeWrite,[scriptblock]$Progress) {
    $changed=@($packageInfo.Entries | Where-Object {
        $target=Get-DrInside $GameRoot $_.Path
        (Get-DrTargetHash $target) -ne $_.Hash
    })
    if(!$changed.Count) { return [pscustomobject]@{ Changed=0; Backup=$null; Version=$packageInfo.Manifest.Version } }
    $backup=Get-DrInside $GameRoot ('DualRosterBackups\update-'+[DateTime]::UtcNow.ToString('yyyyMMdd-HHmmss-fff')+'-'+[guid]::NewGuid().ToString('N'))
    New-Item -ItemType Directory -Path $backup -Force | Out-Null
    $changes=@()
    foreach($entry in $changed) {
        if($Progress) { & $Progress 0 $changed.Count }
        $target=Get-DrInside $GameRoot $entry.Path
        $oldHash=Get-DrTargetHash $target
        if($oldHash) {
            $original=Get-DrInside $backup ('original\'+$entry.Path)
            Copy-DrVerifiedFile $target $original $oldHash '' 'Original backup checksum mismatch'
        }
        $staged=Get-DrInside $backup ('staged\'+$entry.Path)
        Copy-DrVerifiedFile (Get-DrInside $Package ('payload\'+$entry.Path)) $staged $entry.Hash '' 'Staged component checksum mismatch'
        $changes+=@([pscustomobject]@{Path=$entry.Path;Hash=$entry.Hash;Existed=[bool]$oldHash;OldHash=$oldHash})
    }
    if($SaveRoot) {
        $snapshotProgress=$null
        if($Progress) {
            $total=$changes.Count
            $snapshotProgress={ & $Progress 0 $total }.GetNewClosure()
        }
        $null=Copy-DrCareerSnapshot $SaveRoot (Get-DrInside $backup 'Save') -Progress $snapshotProgress
    }
    Assert-DrGameStopped $GameRoot
    $assembly=Get-DrInside $GameRoot 'GameAssembly.dll'
    if(!(Test-DrGameFingerprint $GameRoot $PackageInfo.Manifest (Get-DrHash $assembly))) { throw 'The game build changed while staging the update.' }
    $record=[pscustomobject]@{Product='DualRoster';GameRoot=$GameRoot;Version=$packageInfo.Manifest.Version;State='Applying';Changes=$changes}
    $recordPath=Get-DrInside $backup 'update.json'
    Write-DrUpdateRecord $recordPath $record
    try {
        $i=0
        foreach($entry in $changes) {
            if($BeforeWrite) { & $BeforeWrite $i $entry }
            $target=Get-DrInside $GameRoot $entry.Path
            $staged=Get-DrInside $backup ('staged\'+$entry.Path)
            Copy-DrVerifiedFile $staged $target $entry.Hash $entry.OldHash 'Staged component checksum mismatch'
            $i++
            if($Progress) { & $Progress $i $changes.Count }
        }
        $record.State='Complete'
        Write-DrUpdateRecord $recordPath $record
    } catch { Restore-DrUpdate $GameRoot $backup; throw }
    return [pscustomobject]@{ Changed=$changed.Count; Backup=$backup; Version=$packageInfo.Manifest.Version }
}
