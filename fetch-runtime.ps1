param([string]$Wheel, [string]$OnnxPackage)

$ErrorActionPreference = 'Stop'
$runtime = Join-Path $PSScriptRoot 'runtime'
[System.IO.Directory]::CreateDirectory($runtime) | Out-Null
Add-Type -AssemblyName System.IO.Compression.FileSystem

function Expand-PinnedArchive($Path, $Url, $ExpectedHash, $Entries) {
    if (-not (Test-Path -LiteralPath $Path)) {
        Invoke-WebRequest -Uri $Url -OutFile $Path
    }
    if ((Get-FileHash -LiteralPath $Path -Algorithm SHA256).Hash -ne $ExpectedHash) {
        throw "Unexpected SHA-256 for $Path"
    }
    $archive = [System.IO.Compression.ZipFile]::OpenRead($Path)
    try {
        foreach ($entryName in $Entries.Keys) {
            $entry = $archive.GetEntry($entryName)
            if ($null -eq $entry) { throw "Missing archive entry $entryName" }
            [System.IO.Compression.ZipFileExtensions]::ExtractToFile($entry, (Join-Path $runtime $Entries[$entryName]), $true)
        }
    } finally {
        $archive.Dispose()
    }
}

if (-not $Wheel) { $Wheel = Join-Path $runtime 'moonshine_voice-0.1.6-win_amd64.whl' }
Expand-PinnedArchive $Wheel `
    'https://files.pythonhosted.org/packages/7f/07/aafde753e2819bc5dca333b45a90f3dad475a41da2c97ddd60ccc6e37479/moonshine_voice-0.1.6-py3-none-win_amd64.whl' `
    '29a54f9249d41735db62b1f97272905cf114554f293c166f0f4f81655a4a2cfc' @{
        'moonshine_voice/moonshine.dll' = 'moonshine.dll'
        'moonshine_voice/onnxruntime.dll' = 'onnxruntime.dll'
        'moonshine_voice-0.1.6.dist-info/licenses/LICENSE' = 'Moonshine-LICENSE.txt'
    }

if (-not $OnnxPackage) { $OnnxPackage = Join-Path $runtime 'onnxruntime.managed.1.23.2.nupkg' }
Expand-PinnedArchive $OnnxPackage `
    'https://api.nuget.org/v3-flatcontainer/microsoft.ml.onnxruntime.managed/1.23.2/microsoft.ml.onnxruntime.managed.1.23.2.nupkg' `
    '6e29d09318b9ec1a3207fd97fe0dfebfcccec15b936c85bdff2f6c8080e91836' @{
        'LICENSE.txt' = 'ONNXRuntime-LICENSE.txt'
        'ThirdPartyNotices.txt' = 'ONNXRuntime-ThirdPartyNotices.txt'
    }
