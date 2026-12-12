[CmdletBinding()]
param([string]$Version = '2.2.1')

$ErrorActionPreference = 'Stop'
Set-Location -LiteralPath $PSScriptRoot
$toolDir = New-Item -ItemType Directory -Force tools
$cache = New-Item -ItemType Directory -Force tools/cache

function Receive-Release($url, $name) {
    $file = Join-Path $cache.FullName $name
    curl.exe --fail --silent --show-error --location --output $file $url
    if ($LASTEXITCODE -ne 0) { throw "No se pudo descargar $url" }
    return $file
}

Add-Type -AssemblyName System.IO.Compression.FileSystem
function Copy-ZipEntry($file, $entryName, $target) {
    $archive = [IO.Compression.ZipFile]::OpenRead($file)
    try {
        $entry = $archive.GetEntry($entryName)
        if ($null -eq $entry) { throw "No se encontró $entryName en $file" }
        [IO.Compression.ZipFileExtensions]::ExtractToFile($entry, $target, $true)
    } finally { $archive.Dispose() }
}

$expected = [ordered]@{
    'deno.exe'    = '924397800533D3EB0ED0C889B20AD70E18B970D93ACD8135BC043F425E528266'
    'ffmpeg.exe'  = '57C56E369D5B4873B4D93FC1A1D833CB7CD8BC9325C14B05C34CE60B22842D8A'
    'ffprobe.exe' = 'AFE05347CAAABE479B3C4EAE71992B6EC1E11C57266A1D665DEB0F9FE9847208'
    'yt-dlp.exe'  = '622ED48023CAC1DAA52A3BF3A6AC38F03514DE214B5F0FA069389FD0F6D17E5C'
}

if (!(Test-Path tools/yt-dlp.exe)) {
    $yt = Receive-Release 'https://github.com/yt-dlp/yt-dlp/releases/download/2026.11.23/yt-dlp.exe' 'yt-dlp.exe'
    Copy-Item -LiteralPath $yt -Destination tools/yt-dlp.exe
}
if (!(Test-Path tools/deno.exe)) {
    $deno = Receive-Release 'https://github.com/denoland/deno/releases/download/v2.9.8/deno-x86_64-pc-windows-msvc.zip' 'deno.zip'
    Copy-ZipEntry $deno 'deno.exe' (Join-Path $toolDir.FullName 'deno.exe')
}
if (!(Test-Path tools/ffmpeg.exe) -or !(Test-Path tools/ffprobe.exe)) {
    $ff = Receive-Release 'https://github.com/GyanD/codexffmpeg/releases/download/9.0.1/ffmpeg-9.0.1-full_build.zip' 'ffmpeg.zip'
    foreach ($name in @('ffmpeg.exe', 'ffprobe.exe')) {
        Copy-ZipEntry $ff "ffmpeg-9.0.1-full_build/bin/$name" (Join-Path $toolDir.FullName $name)
    }
}
foreach ($name in $expected.Keys) {
    $file = Join-Path $toolDir.FullName $name
    if ((Get-FileHash -LiteralPath $file).Hash -ne $expected[$name]) {
        throw "SHA-256 inesperado para $name"
    }
    $gzip = "$file.gz"
    if (!(Test-Path -LiteralPath $gzip) -or (Get-Item -LiteralPath $file).LastWriteTimeUtc -gt (Get-Item -LiteralPath $gzip).LastWriteTimeUtc) {
        $source = [IO.File]::OpenRead($file)
        try {
            $destination = [IO.File]::Create("$gzip.tmp")
            try {
                $encoder = [IO.Compression.GZipStream]::new($destination, [IO.Compression.CompressionLevel]::Optimal)
                try { $source.CopyTo($encoder) } finally { $encoder.Dispose() }
            } finally { $destination.Dispose() }
        } finally { $source.Dispose() }
        Move-Item -LiteralPath "$gzip.tmp" -Destination $gzip -Force
    }
}
$expected.Values -join '' | Set-Content -Encoding ascii tools/bundle.txt

dotnet publish Yotube.csproj -c Release -o release "-p:Version=$Version"
if ($LASTEXITCODE -ne 0) { throw 'Falló la publicación de .NET.' }
