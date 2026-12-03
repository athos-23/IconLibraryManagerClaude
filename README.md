# Icon Library Manager

Applicazione portable per Windows 11 x64 che crea librerie di icone `.icl` da file ICO, PNG e SVG.

**Stato: versione 0.9, da verificare su Windows 11.** Diventa 1.0 dopo la prova manuale qui sotto.

## Ottenere l'eseguibile

1. Crea un repository su GitHub.
2. Carica **il contenuto** di questa cartella, compresa la cartella nascosta `.github`.
   Con GitHub Desktop o `git` viene inclusa da sola. Se carichi dal browser e manca,
   usa *Add file → Create new file*, nome `.github/workflows/build.yml`, e incolla il contenuto.
3. Apri la scheda **Actions** e attendi il workflow *Build*.
4. In fondo alla pagina dell'esecuzione scarica l'artifact `IconLibraryManager-win-x64`.
5. Estrai `IconLibraryManager.exe` in una cartella in cui puoi scrivere (non in `Programmi`).

L'eseguibile non è firmato: SmartScreen può mostrare un avviso.
Se il workflow fallisce, copia il testo del passaggio in rosso per correggere l'errore.

## Prova manuale su Windows 11

- [ ] Il programma si avvia e funzionano tema chiaro e scuro.
- [ ] Importazione di ICO, PNG, SVG, di una cartella e con trascinamento.
- [ ] Esporta `.icl`; in un collegamento: Proprietà → Cambia icona → Sfoglia → scegli il file.
- [ ] Le icone si vedono correttamente, anche con visualizzazione "icone molto grandi".
- [ ] Assegna un'icona, eliminane un'altra che la precede, riesporta sullo stesso file: il collegamento mantiene la sua.
- [ ] Ripristino di un backup.

Windows conserva una cache delle icone: dopo una sostituzione l'aggiornamento può non essere immediato.

## Come funziona

- I dati sono nella cartella `Data` accanto all'eseguibile.
- Ogni icona ha un ID fisso; l'indice usato da Windows è `ID - 1`.
- Un'icona eliminata lascia un segnaposto trasparente (nella finestra *Cambia icona* appare come spazio vuoto).
- Gli originali non vengono cancellati. Prima di ogni modifica si crea un backup ZIP in `Data/Backups`
  (si conservano gli ultimi 30 automatici per libreria; manuali, di eliminazione e pre-ripristino restano).
- Le immagini raster non vengono ingrandite: un PNG da 64 px produce le misure fino a 64 px.

## Limiti

- Massimo 4095 icone per libreria.
- L'importazione di librerie supporta il formato PE, non le vecchie `.icl` a 16 bit.
- Importando una libreria, le icone sono numerate secondo la loro posizione.

## Differenze rispetto alle specifiche

- .NET 10 LTS al posto di .NET 8, il cui supporto è terminato il 10 novembre 2026.
- `Services` contiene anche `IcoFile`, `IclReader` e `SelfTest`; i test sono in `tests/CoreTests`.

## Sviluppo

    dotnet run --project tests/CoreTests
    dotnet publish IconLibraryManager.csproj -c Release -r win-x64 -o publish
