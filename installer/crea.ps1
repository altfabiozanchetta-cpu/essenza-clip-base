# Crea l'installatore di Essenza Clip:  .\installer\crea.ps1
# Serve: .NET 10 SDK, Inno Setup 6, Python, le cartelle ffmpeg\ e ffmpeg\programma\ (vedi README).
$ErrorActionPreference = 'Stop'
$radice = Split-Path -Parent $PSScriptRoot
$stage  = Join-Path $PSScriptRoot 'stage'
$versione = ([xml](Get-Content (Join-Path $radice 'Directory.Build.props') -Raw)).Project.PropertyGroup.Version
Write-Host "Essenza Clip $versione"

foreach ($f in 'ffmpeg\avcodec-62.dll', 'ffmpeg\programma\ffmpeg.exe') {
    if (-not (Test-Path (Join-Path $radice $f))) { throw "Manca ${f}: vedi README, «FFmpeg»." }
}
$iscc = @("${env:ProgramFiles(x86)}\Inno Setup 6\ISCC.exe", "$env:ProgramFiles\Inno Setup 6\ISCC.exe",
          "$env:LOCALAPPDATA\Programs\Inno Setup 6\ISCC.exe") | Where-Object { Test-Path $_ } | Select-Object -First 1
if (-not $iscc) { throw 'Inno Setup 6 non trovato: winget install JRSoftware.InnoSetup' }

# .NET va dentro: chi installa non deve avere altro.
if (Test-Path $stage) { Remove-Item -Recurse -Force $stage }
dotnet publish (Join-Path $radice 'src\EssenzaClip.Interfaccia') -c Release -r win-x64 --self-contained true `
    -p:PublishReadyToRun=true -p:DebugType=none -p:SatelliteResourceLanguages=it -o $stage --nologo -v q
if ($LASTEXITCODE) { throw 'Compilazione non riuscita' }
Get-ChildItem $stage -Recurse -Filter *.pdb | Remove-Item -Force

Copy-Item (Join-Path $radice 'ffmpeg\programma\*') (Join-Path $stage 'ffmpeg') -Exclude LICENSE.txt
Copy-Item (Join-Path $radice 'ffmpeg\programma\LICENSE.txt') (Join-Path $stage 'ffmpeg\LICENSE-ffmpeg.exe.txt')
Copy-Item (Join-Path $radice 'LICENSE') (Join-Path $stage 'LICENSE.txt')
Copy-Item (Join-Path $radice 'LICENZE.md'), (Join-Path $radice 'risorse\icona.ico') $stage
Copy-Item -Recurse (Join-Path $radice 'ai') $stage

# Il manuale in PDF: serve Python, e Edge o Chrome.
python -I (Join-Path $PSScriptRoot 'manuali.py') (Join-Path $radice 'docs') (Join-Path $stage 'manuali')
if ($LASTEXITCODE) { throw 'PDF del manuale non riuscito' }

# Niente di personale nella copia che esce.
if (Test-Path (Join-Path $stage 'loghi')) { throw 'Nella copia ci sono dei loghi: non devono esserci.' }

& $iscc /Q "/DVersione=$versione" (Join-Path $PSScriptRoot 'essenza-clip.iss')
if ($LASTEXITCODE) { throw 'Inno Setup non è riuscito' }
$setup = Get-Item (Join-Path $PSScriptRoot "uscita\EssenzaClipBase-Setup-$versione.exe")
Write-Host "Pronto: $($setup.FullName) ($([math]::Round($setup.Length / 1MB)) MB)"
