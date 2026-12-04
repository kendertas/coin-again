# Coin Again

Coin Again ricostruisce le posizioni in criptovalute dallo storico di Crypto.com. Mostra il valore del wallet, la spesa netta e il guadagno o la perdita stimati vendendo le posizioni ai prezzi disponibili. Interfaccia in italiano e inglese.

## Scaricare e avviare l’app

Apri **Releases** su GitHub e scegli il pacchetto del tuo sistema.

| Sistema | Pacchetto | Avvio |
| --- | --- | --- |
| Windows x64 | ZIP con suffisso `windows-x64` | Estrai la cartella e apri `CoinAgain.exe`. Il runtime .NET è incluso. La lettura del portale richiede Microsoft Edge WebView2 Runtime. |
| Ubuntu Desktop 24.04 LTS | tar.gz con suffisso `ubuntu-24.04` | Estrai la cartella, apri un terminale al suo interno ed esegui `bash install.sh`. Servono il runtime .NET 10 e le dipendenze desktop indicate nella guida Ubuntu. |

Apri la guida del tuo sistema per i dettagli su importazione, storico cifrato, modelli IA facoltativi e previsioni giornaliere. [Guida Windows](Windows/README.md) · [Guida Ubuntu](Ubuntu/README-Ubuntu.md)

## Sorgenti e test

- `Windows/` contiene l’interfaccia WPF e le integrazioni Windows.
- `Ubuntu/` contiene l’interfaccia GTK, l’integrazione con il portachiavi e i test dell’edizione Ubuntu.
- `Shared/` contiene i calcoli, l’import, le quotazioni, la persistenza e le traduzioni comuni.
- `ChatGPT/` contiene il collegamento al provider facoltativo. Gli script di preparazione sono descritti nelle guide dei due sistemi.
- `Tests/` contiene la suite Windows. `packaging/` e `.github/workflows/` preparano i pacchetti di release.

Il numero di versione è definito in `Directory.Build.props`. Entrambe le app lo mostrano nel titolo. Per creare il repository e pubblicare i due pacchetti, segui la [guida alla pubblicazione](PUBBLICARE.md).
