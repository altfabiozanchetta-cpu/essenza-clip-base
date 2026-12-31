# Licenze

Essenza Clip è software libero: **GNU GPL versione 3** (vedi `LICENSE`).

| Componente | A cosa serve | Licenza |
|---|---|---|
| `ffmpeg.exe` 8.0.1, build «full» di gyan.dev | esportare i video (contiene x264) | GPL v3 |
| DLL di FFmpeg 8.1, build LGPL di BtbN | leggere i video | LGPL v3 |
| FFmpeg.AutoGen | collegamento alle DLL | vedi pacchetto: MIT |
| .NET 10 e ASP.NET Core | base del programma | MIT |
| Avalonia, MicroCom, Tmds.DBus | finestra | MIT |
| ANGLE | disegno della finestra | BSD a 3 clausole |
| SkiaSharp (Skia), HarfBuzzSharp (HarfBuzz) | disegno e scritte | MIT (Skia: BSD a 3 clausole) |
| NAudio | suono | MIT |
| ModelContextProtocol | server per le AI | Apache 2.0 |
| Microsoft.Extensions.AI, System.Numerics.Tensors | usati dal server | MIT |

## Codice sorgente

- **FFmpeg e x264**: i sorgenti delle versioni usate sono allegati alla pagina della versione, accanto all'installatore. I siti d'origine sono https://ffmpeg.org e https://code.videolan.org/videolan/x264.
- **Le altre librerie dentro `ffmpeg.exe`**: nomi, versioni e opzioni sono in `ffmpeg\LEGGIMI-ffmpeg.txt`, scritto da chi ha preparato la build (https://www.gyan.dev/ffmpeg/builds/).
- **Le DLL**: vengono da https://github.com/BtbN/FFmpeg-Builds, che contiene anche le istruzioni per rifarle.
