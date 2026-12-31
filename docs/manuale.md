# Essenza Clip: manuale

## 1. Cos'è, e cosa non è

Essenza Clip ti aiuta a creare video che raccontano qualcosa.
Al centro ci sono la storia e la tua creatività. La tecnica è ridotta al minimo.

**La filosofia**
- Se non serve, non c'è. Se un giorno serve, si aggiunge.
- Se è noioso e ripetitivo, può farlo un'intelligenza artificiale (AI). Se è creativo, lo fai tu.

**Per chi è**
- Vuoi centinaia di effetti e funzioni? Ci sono programmi più sofisticati.
- Vuoi raccontare una storia senza perderti nei comandi? Sei nel posto giusto.

**Si usa anche senza AI.** Tutto quello che trovi nei capitoli da 2 a 6 si fa con il mouse.

## 2. Installare

1. Fai doppio clic su `EssenzaClipBase-Setup-1.0.0.exe`.
2. Windows può dire «Windows ha protetto il PC». Succede perché il programma non ha una firma a pagamento. Clicca **Ulteriori informazioni**, poi **Esegui comunque**. Fallo solo se hai preso il file dalla pagina ufficiale.
3. Segui le pagine. Non serve la password di amministratore.
4. Se usi Claude Desktop, puoi mettere la spunta su «Collega a Claude Desktop». Si può fare anche dopo.

Serve Windows 10 o 11 a 64 bit. Non devi installare altro.

## 3. Il primo video

![La finestra di Essenza Clip](foto/finestra.jpg)

A sinistra ci sono i **materiali**, al centro l'**anteprima**, a destra le **regolazioni**, in basso la **linea del tempo**.

1. Premi **+ Importa** e scegli video, immagini e una canzone. Puoi anche trascinare una cartella intera nella finestra.
2. Premi **Metti tutto in fila**. Le clip vanno una dopo l'altra.
3. Se la canzone non è sulla riga Audio, premi il **+** accanto al suo nome.
4. Clicca in un punto vuoto della linea del tempo. A destra compare **Tutto il video**.
5. Premi **Adatta il video alla musica**. La canzone resta intera, le clip si accorciano.
6. Premi **▶**, o la barra spaziatrice, e guarda.
7. Premi **Esporta ▾**, poi **Qualità buona**.

Se le clip sono troppo corte per la canzone, il programma te lo dice e ti propone che cosa fare. Scegli tu.

**Non puoi rovinare niente**
- I tuoi file originali non vengono mai modificati.
- Ogni modifica si annulla con **Ctrl+Z**.
- Il progetto si salva da solo. Per dargli un nome: **Progetto ▾**, poi **Salva con nome…**.

## 4. Sistemare le clip

Clicca una clip nella linea del tempo. A destra trovi le sue regolazioni.

| Voglio… | Faccio così |
|---|---|
| Accorciare una clip | Tiro il suo bordo |
| Dividerla in due | Metto la riga d'ambra nel punto giusto e premo **Dividi** |
| Cambiare ordine | La trascino |
| Toglierla | Premo **Canc** |
| Spostare l'inquadratura | Trascino l'immagine nell'anteprima |
| Dare vita a una foto | **Movimento di camera**: Avvicina, Allontana o una freccia |
| Rallentarla o accelerarla | **Velocità** |
| Farla andare all'indietro | **Al contrario** |
| Fermare una parte e far muovere il resto | **Super still…** |
| Cambiare il passaggio fra due clip | Clicco la clip che entra e scelgo il passaggio |
| Mettere il mio logo | In **Tutto il video**: **Carica un logo…** |

**Un consiglio sui passaggi:** pochi e semplici. Una dissolvenza va quasi sempre bene.

## 5. Scrivere sul video

- **Una scritta:** fai doppio clic sull'immagine, nel punto che vuoi, e scrivi. Oppure premi **T**.
- **Una canzone intera:** in **Tutto il video** premi **Incolla tante righe…**. Ogni riga diventa una scritta. Accetta anche i file `.txt`, `.lrc` e `.srt`.
- **La traduzione:** apri di nuovo **Incolla tante righe…**, incolla la seconda lingua e metti la spunta su «È la traduzione delle righe che ci sono già».
- **A tempo con la voce:** scegli la prima scritta e premi **Metti a tempo con la musica**. La canzone parte. Premi **Invio** quando comincia ogni riga.
- **Tutte uguali:** sistema una scritta come piace a te, poi premi **Cambia tutto lo stile**. Le altre con lo stesso stile diventano come lei.

## 6. Partire dalla storia: il Copione

Il Copione serve per i video più lunghi. Prima scrivi la storia, poi cerchi le immagini.

![Il Copione](foto/copione.jpg)

1. Metti la canzone e le sue parole, a tempo.
2. In **Tutto il video** premi **Proponi le scene…**. Ti chiede il testo diviso in strofe, poi divide la canzone in scene.
3. In ogni scena scrivi **Cosa si vede**.
4. Trascina in ogni scena un'immagine o una clip.
5. Premi **Storyboard** e guarda il video con la musica. È una prova: non costa niente.
6. Quando ti piace, premi **Metti nel montaggio**.

**Due versioni della stessa scena?** Mettile come alternative. Accendi la casella, guarda, e scegli. Con **Scambia con la principale** non si perde niente.

**Chi canta, in trasparenza:** con **Aggiungi in trasparenza** una clip sfumata compare sopra le scene.

## 7. Tenere in ordine il materiale

Una cartella per ogni video. Per esempio:

```text
La mia canzone
├── La mia canzone.eclip     il progetto
├── musica                   la canzone e le parole
├── immagini                 numerate: 01, 02, 03…
├── clip                     numerate come le immagini
├── scartate                 quello che non hai usato
└── note.md                  idee, decisioni, prompt usati
```

- **Dai un nome chiaro ai file.** `05_lei_alla_finestra.mp4` si ritrova, `download (7).mp4` no.
- **Non spostare i file di un progetto già cominciato.** Se succede, clicca il materiale con il tasto destro e scegli **Indica dov'è il file…**.
- **Non buttare niente!** Riusare un'immagine o una scena non è un peccato. Una clip scartata oggi può servire domani.

**Cosa chiedere all'AI, se può lavorare nelle tue cartelle**
> Metti in ordine la cartella di questo video. Crea le sottocartelle, rinomina i file con un numero e una parola chiara, e scrivi in note.md che cosa hai spostato. Non cancellare niente. Prima fammi vedere l'elenco.

## 8. Lavorare con un'AI

### Collegarla
- **Claude Desktop:** menu Start, **Collega Essenza Clip a Claude Desktop**. Poi chiudi Claude del tutto e riaprilo.
- **Dentro la finestra:** il pulsante **Claude** in alto. Serve Claude Code installato.
- **Un'altra AI:** deve usare il protocollo MCP. Dalle il file `ai\LEGGIMI.md`, nella cartella del programma: c'è tutto quello che le serve.

### Che cosa chiedere
> Assembla le clip di questa cartella con questa canzone, con una dissolvenza di un secondo.

> Metti le parole della canzone, con la traduzione in inglese sotto.

> Guarda tutto il video e dimmi cosa non va. Non cambiare niente.

Nel pannello Claude, **Annulla tutto quello che ha fatto** riporta il montaggio a prima della tua ultima richiesta.

### Per non stressarsi
- **Chiedi una cosa alla volta.** Guarda il risultato, poi vai avanti.
- **Chiedi quanto costa, prima.** Se l'AI usa un servizio a crediti, deve dirti il prezzo e aspettare il tuo sì.
- **Il difetto lo vedi anche tu?** Un'AI a volte nota difetti che a occhio nudo non si vedono. Prima di rifare una clip, guardala tu.
- **Vale anche il contrario.** Certi errori li vede solo una persona. Una torta che si chiude invece di aprirsi, per l'AI, può essere una bella clip.
- **L'ultimo pulsante è tuo.** L'AI prepara, tu guardi e pubblichi.

### Cosa non deve mai fare da sola
Scrivere le tue password, comprare, iscriversi a un sito, accettare condizioni, pubblicare, cancellare i tuoi file originali.

## 9. Diritti: due righe importanti

- **Musica:** usa brani tuoi, oppure brani per cui hai il permesso.
- **Immagini e clip fatte con l'AI:** ogni sito ha le sue regole. Leggi se puoi usarle fuori dal sito e se puoi guadagnarci.
- **Volti e voci di altre persone:** chiedi sempre il permesso, anche se l'immagine è finta.
- Se pubblichi contenuti realistici fatti con l'AI, molti siti chiedono di dichiararlo.

## 10. Se qualcosa non va

| Problema | Cosa fare |
|---|---|
| L'anteprima va a scatti | Aspetta un poco: il programma prepara delle copie leggere dei video |
| Un materiale non si trova più | Tasto destro, **Indica dov'è il file…** |
| Ho chiuso senza dare un nome | **Progetto ▾**: in fondo ci sono quelli «Non ancora salvati con un nome» |
| L'AI non vede Essenza Clip | Apri il programma, poi chiudi e riapri l'AI |
| Il disco si riempie | Con il programma chiuso puoi svuotare `EssenzaClip\copie-leggere`, nella tua cartella utente: si rifanno da sole |

Se disinstalli il programma, la cartella `EssenzaClip` resta. Dentro ci sono i montaggi senza nome e i tuoi loghi.

## I tasti più utili

| Tasto | Cosa fa |
|---|---|
| Spazio | Avvia e ferma |
| ← → | Un passo indietro o avanti |
| S | Divide |
| T | Nuova scritta |
| Canc | Toglie |
| Ctrl+Z, Ctrl+Y | Annulla, ripete |
| Ctrl+S | Salva |
| Ctrl+I | Importa |
| Ctrl+E | Esporta |
| Ctrl+K | Pannello Claude |
| Ctrl+0 | Vede tutto il montaggio |
