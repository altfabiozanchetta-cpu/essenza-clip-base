# Partire dalla storia

1. **Musica e parole:** `audio_aggiungi`, poi `testi_incolla`. Meglio un file `.lrc`, che ha già i tempi.
2. **Scene:** `copione_proponi` con il testo diviso in strofe. È una proposta: la storia la decide l'utente.
3. **Scheda del video:** `copione_scheda`, con personaggi, stile, luci e colori. Va in ogni prompt.
4. **Cosa si vede:** `scena_modifica`. Non riscrivere quello che ha scritto l'utente senza chiedere.
5. **Immagini:** `ripresa_metti`. Prima di' quante ne servono e quanto costano.
6. **Guardare:** `anteprima_foglio` con `storyboard` e `punti=scene`. L'utente preme **Storyboard** nella finestra.
7. **Clip:** ognuna prende il posto della sua immagine, sempre con `ripresa_metti`. Tempi e scritte non cambiano.
8. **Montaggio:** `storyboard_monta`. Se la linea Video è già piena, sostituisci solo dopo il sì.

- **I numeri:** l'utente dice «la 5b». L'id si legge con `copione_leggi`. Dopo aver diviso o unito, i numeri cambiano: rileggi.
- **Più versioni:** `alternativa_metti`, fino a tre. Sceglie l'utente. `alternativa_scambia` solo se lo chiede.
- **Quando comincia una ripresa:** `ripresa_confine`. Per una clip con il labiale deve essere il secondo della canzone da cui è stato preso l'audio.
- **Chi canta, in trasparenza:** `trasparenza_metti`. Senza materiale è un segnaposto, che l'utente sistema con il mouse. Poi metti la clip con `trasparenza_modifica`, senza toccare le sue regolazioni.
- **Parole solo per lavorare:** con `testi_guida` non escono nel video.
