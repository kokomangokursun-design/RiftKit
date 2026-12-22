#requires -Version 5.1
$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSEdition -ne 'Desktop') {
    throw 'Utiliser Windows PowerShell 5.1 (powershell.exe) et non PowerShell Core.'
}
$src = Join-Path $PSScriptRoot 'src'
$dist = Join-Path $PSScriptRoot 'dist'
New-Item -ItemType Directory -Force -Path $dist | Out-Null
$exe = Join-Path $dist 'RiftKit-V4.exe'
$zip = Join-Path $dist 'RiftKit-v4.1.0-windows-x64.zip'
$guide = Join-Path $PSScriptRoot 'docs\Guide.txt'
$sdk = dotnet --list-sdks | Where-Object { $_ -match '^(8|9|1[0-9])\.' } | Select-Object -Last 1
if ($sdk -notmatch '^(\S+) \[(.+)\]') { throw 'SDK .NET 8 ou ultérieur requis.' }
$compiler = Join-Path $Matches[2] "$($Matches[1])\Roslyn\bincore\csc.dll"
$fx = [Runtime.InteropServices.RuntimeEnvironment]::GetRuntimeDirectory()
$libs = 'mscorlib','System','System.Core','System.Xml','System.Drawing','System.Windows.Forms'
$refs = $libs | ForEach-Object { '/reference:' + (Join-Path $fx ($_.ToString()+'.dll')) }
Push-Location $src
try {
    $inputs = Get-ChildItem -File -Filter '*.cs' | Sort-Object Name | Select-Object -ExpandProperty Name
    $flags = @(
        '/nologo', '/noconfig', '/nostdlib+', '/target:winexe', '/platform:x64',
        '/langversion:10', '/optimize+', '/deterministic+', '/win32icon:Rift.ico',
        '/resource:Jeu.jpg,Jeu', '/resource:Logo.png,Logo',
        '/resource:fonts\Inter-Regular.ttf,InterRegular', '/resource:fonts\Inter-Medium.ttf,InterMedium',
        '/resource:fonts\Inter-SemiBold.ttf,InterSemiBold', '/resource:fonts\Inter-Bold.ttf,InterBold',
        '/resource:fonts\Inter-ExtraBold.ttf,InterExtraBold', "/out:$exe"
    )
    dotnet $compiler $flags $refs $inputs
    if ($LASTEXITCODE -ne 0) { throw 'Échec de la compilation.' }
} finally {
    Pop-Location
}
$verification = Start-Process -FilePath $exe -WorkingDirectory $dist -ArgumentList '--verify' -PassThru -Wait
if ($verification.ExitCode -ne 0) { throw 'Vérification intégrée en échec. Archive non générée.' }
$licence = Join-Path $src 'fonts\Inter-LICENSE.txt'
Compress-Archive -LiteralPath @($exe,$guide,$licence) -DestinationPath $zip -Force -CompressionLevel Optimal
$digests = foreach ($path in @($exe,$zip)) {
    $hash = (Get-FileHash -Algorithm SHA256 -LiteralPath $path).Hash.ToLowerInvariant()
    $hash + '  ' + [IO.Path]::GetFileName($path)
}
$digests | Set-Content -LiteralPath (Join-Path $dist 'SHA256SUMS.txt') -Encoding ASCII
Write-Host 'RiftKit 4.1.0 : compilation et vérification réussies.'
