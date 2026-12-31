# Installare e preparare

Ogni passo che cambia il PC si fa solo con il sì dell'utente.

1. **Installare.** `EssenzaClipBase-Setup-<versione>.exe`. Non serve l'amministratore. ffmpeg e .NET sono già dentro. L'avviso di Windows sul programma non firmato lo decide l'utente.
2. **Collegarsi**, in uno di questi modi:
   - **Claude Desktop:** `ai\collega-claude.cmd` nella cartella del programma. Aggiunge una voce al file di configurazione e ne tiene una copia `.bak`. Poi Claude va chiuso del tutto e riaperto.
   - **Claude Code:** `claude mcp add --transport http --scope user essenza-clip http://127.0.0.1:7781/mcp`
   - **Altre AI, con un indirizzo:** `http://127.0.0.1:7781/mcp`, con il programma aperto.
   - **Altre AI, con un comando:** `EssenzaClip.exe --mcp`, con il percorso intero.
3. **Controllare.** Chiama `progetto_stato`. Se risponde, è tutto a posto.
4. **Preparare la cartella dei video.** Vedi `cartelle-e-note.md`.
5. **Il logo**, se l'utente ne ha uno: `logo_carica`. Meglio un PNG con lo sfondo trasparente.

Impostazioni: `EssenzaClip\impostazioni.json`, nella cartella utente. Si cambiano a programma chiuso.

| Voce | A cosa serve |
|---|---|
| `PortaMcp` | la porta del server, di solito 7781 |
| `CartellaCopie`, `LimiteCopieGB` | dove stanno le copie leggere, e quanto spazio possono usare |
| `ProgrammaFfmpeg` | un altro ffmpeg; vuoto = quello del programma |
| `ProgrammaClaude`, `ModelloClaude` | per il pannello Claude; vuoto = cerca da solo |
