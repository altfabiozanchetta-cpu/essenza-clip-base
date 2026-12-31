# Essenza Clip Base

Un programma per Windows che ti aiuta a raccontare storie con i video.
Metti le clip o le immagini su una canzone, scrivi sul video, prepari il copione, esporti.

**Si usa anche da solo, con il mouse.** Se vuoi, puoi farti aiutare da un'intelligenza artificiale.

La filosofia: se non serve, non c'è.

**Per cominciare:** il [manuale](docs/manuale.md). Per le AI: [ai/LEGGIMI.md](ai/LEGGIMI.md).

## Cosa serve

Windows 10 o 11 a 64 bit. Nient'altro: ffmpeg e .NET sono già dentro.

## Con un'AI

Il programma parla il protocollo MCP. Ci sono due modi:

- **indirizzo:** `http://127.0.0.1:7781/mcp`, con il programma aperto;
- **programma da lanciare:** `EssenzaClip.exe --mcp`. Se Essenza Clip è chiuso, si apre da solo.

Per Claude Desktop c'è la voce «Collega Essenza Clip a Claude Desktop» nel menu Start.
Il pannello «Claude» dentro la finestra usa Claude Code, se è installato.

## Dove tiene le sue cose

In `EssenzaClip`, nella tua cartella utente: impostazioni, loghi, montaggi da recuperare e copie leggere per l'anteprima.
I tuoi video originali non vengono mai modificati.

## Compilare dal sorgente

Servono .NET 10 SDK e, per l'installatore, Inno Setup 6 e Python.

**FFmpeg** (non è nel repository):
1. In `ffmpeg\`: le `.dll` e `LICENSE.txt` della build **LGPL condivisa** 8.1 di https://github.com/BtbN/FFmpeg-Builds/releases (`ffmpeg-n8.1-latest-win64-lgpl-shared-8.1.zip`).
2. In `ffmpeg\programma\`: `ffmpeg.exe`, `LICENSE.txt` e il `README.txt`, rinominato `LEGGIMI-ffmpeg.txt`, di una build GPL con x264, per esempio quella «full» di https://www.gyan.dev/ffmpeg/builds/

```powershell
dotnet build EssenzaClip.slnx -c Release
```

```powershell
tests\EssenzaClip.Test\bin\Release\net10.0\EssenzaClip.Test.exe
```

```powershell
powershell -ExecutionPolicy Bypass -File installer\crea.ps1
```

## Licenza

GNU GPL v3. Le licenze di quello che c'è dentro sono in [LICENZE.md](LICENZE.md).
