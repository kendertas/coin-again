#requires -Version 7.0
param([Parameter(Mandatory=$true)][string]$Destination)
$ErrorActionPreference='Stop'
$ProgressPreference='SilentlyContinue'
$dest=[IO.Path]::GetFullPath($Destination)
$scratch=Join-Path ([IO.Path]::GetTempPath()) ('CoinAgain-ChatBuild-'+[guid]::NewGuid())
New-Item -ItemType Directory -Force $scratch,$dest | Out-Null
$commit='0a36fefeb913055c8c7a1a29b63d82b96b2e841a'
$nodeName='node-v24.23.0-win-x64'
try {
    $kitZip=Join-Path $scratch 'kit.zip'
    Invoke-WebRequest "https://codeload.github.com/openai/sign-in-with-chatgpt-devkit/zip/$commit" -OutFile $kitZip
    Expand-Archive -LiteralPath $kitZip -DestinationPath $scratch
    Rename-Item -LiteralPath (Join-Path $scratch "sign-in-with-chatgpt-devkit-$commit") -NewName sdk
    $sdk=Join-Path $scratch 'sdk'
    $lock=Get-Content -Raw (Join-Path $sdk 'package-lock.json') | ConvertFrom-Json -AsHashtable
    foreach($name in 'openai','jose','proper-lockfile','graceful-fs','retry','signal-exit','@esbuild/win32-x64'){
        $package=$lock.packages.("node_modules/"+$name)
        $tgz=Join-Path $scratch 'package.tgz'
        Invoke-WebRequest $package.resolved -OutFile $tgz
        $sha=[Security.Cryptography.SHA512]::Create()
        try{$hash=[Convert]::ToBase64String($sha.ComputeHash([IO.File]::ReadAllBytes($tgz)))}finally{$sha.Dispose()}
        if("sha512-$hash" -cne $package.integrity){throw "Invalid npm archive for $name"}
        $lib=Join-Path $scratch "node_modules/$name"
        New-Item -ItemType Directory -Force $lib | Out-Null
        & tar.exe -xf $tgz -C $lib --strip-components=1
        if($LASTEXITCODE){throw "Extraction failed for $name"}
    }
    Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'ChatGPT/bridge.ts') -Destination $scratch
    & (Join-Path $scratch 'node_modules/@esbuild/win32-x64/esbuild.exe') (Join-Path $scratch 'bridge.ts') --bundle --platform=node --format=cjs --target=node24 "--outfile=$(Join-Path $dest 'bridge.cjs')"
    if($LASTEXITCODE){throw 'Bridge build failed'}
    Copy-Item -LiteralPath (Join-Path $sdk 'LICENSE'),(Join-Path $sdk 'THIRD_PARTY_NOTICES.md') -Destination $dest
    $nodeZip=Join-Path $scratch "$nodeName.zip"
    Invoke-WebRequest "https://nodejs.org/dist/v24.23.0/$nodeName.zip" -OutFile $nodeZip
    if((Get-FileHash $nodeZip).Hash -ne '7F8CB5585B380E593928948C25F94DEDEA987F5F5A8D51FBBF3B2A1511CC8772'){throw 'Invalid Node archive'}
    & tar.exe -xf $nodeZip -C $scratch "$nodeName/node.exe" "$nodeName/LICENSE"
    if($LASTEXITCODE){throw 'Node extraction failed'}
    Copy-Item -LiteralPath (Join-Path $scratch "$nodeName/node.exe") -Destination $dest
    Copy-Item -LiteralPath (Join-Path $scratch "$nodeName/LICENSE") -Destination (Join-Path $dest 'Node-LICENSE.txt')
} finally {
    $resolved=[IO.Path]::GetFullPath($scratch)
    if([IO.Path]::GetDirectoryName($resolved) -eq [IO.Path]::GetTempPath().TrimEnd('\') -and [IO.Path]::GetFileName($resolved) -like 'CoinAgain-ChatBuild-*'){
        Remove-Item -LiteralPath $resolved -Force -Recurse
    }
}

