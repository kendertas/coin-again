param(
    [string]$Destination = (Join-Path $PSScriptRoot 'publish/MarketAI'),
    [string]$Cache = (Join-Path ([IO.Path]::GetTempPath()) 'CoinAgain-model-cache')
)
$ErrorActionPreference = 'Stop'
$runtimeTag = 'b12986'
$revision = '9217f5db79a29953eb74d5343926648285ec7e67'
$modelRepo = "https://huggingface.co/Qwen/Qwen2.5-0.5B-Instruct-GGUF/resolve/$revision"
$llamaRepo = "https://raw.githubusercontent.com/ggml-org/llama.cpp/$runtimeTag"
$null = New-Item -ItemType Directory -Force -Path $Cache,$Destination
function Get-VerifiedFile($url,$file,$sha) {
    if ((Test-Path -LiteralPath $file) -and (Get-FileHash -LiteralPath $file).Hash -eq $sha) { return }
    $part = "$file.$([guid]::NewGuid()).part"
    try {
        curl.exe -fLsS --retry 2 -o $part $url
        if ($LASTEXITCODE -ne 0 -or (Get-FileHash -LiteralPath $part).Hash -ne $sha) { throw "Download verification failed: $url" }
        Move-Item -LiteralPath $part -Destination $file -Force
    } finally { if (Test-Path -LiteralPath $part) { Remove-Item -LiteralPath $part } }
}
$zip = Join-Path $Cache 'runtime.zip'
$weights = Join-Path $Cache 'model.gguf'
Get-VerifiedFile "https://github.com/ggml-org/llama.cpp/releases/download/$runtimeTag/llama-$runtimeTag-bin-win-cpu-x64.zip" $zip 'f31318a01f23932bfd2bb401e38ad47049c3956d22f43c6fdd5bb7fc7c6ff9d2'
Get-VerifiedFile "$modelRepo/qwen2.5-0.5b-instruct-q4_k_m.gguf" $weights '74a4da8c9fdbcd15bd1f6d01d621410d31c6fc00986f5eb687824e7b93d7a9db'
$expanded = Join-Path $Cache $runtimeTag
Expand-Archive -LiteralPath $zip -DestinationPath $expanded -Force
$names = @('llama-completion.exe','llama-completion-impl.dll','llama.dll','llama-common.dll','mtmd.dll','ggml.dll','ggml-base.dll','libomp.dll','LICENSE-LLVM-OpenMP')
foreach ($name in $names) { Copy-Item -LiteralPath (Join-Path $expanded $name) -Destination $Destination -Force }
Get-ChildItem -LiteralPath $expanded -Filter 'ggml-cpu-*.dll' | Copy-Item -Destination $Destination -Force
Copy-Item -LiteralPath $weights -Destination (Join-Path $Destination 'model.gguf') -Force
foreach ($item in @(@("$llamaRepo/LICENSE",'LICENSE-llama.cpp'),@("$modelRepo/LICENSE",'LICENSE-Qwen'),@("$llamaRepo/licenses/LICENSE-jsonhpp",'LICENSE-jsonhpp'))) {
    curl.exe -fLsS --retry 2 -o (Join-Path $Destination $item[1]) $item[0]
    if ($LASTEXITCODE -ne 0) { throw "Failed to fetch $($item[1])" }
}
