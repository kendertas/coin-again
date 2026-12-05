# Coin Again per Ubuntu Desktop

Questa edizione usa GTK 3 per l’interfaccia, WebKitGTK per Crypto.com Web e il motore .NET 10 di Coin Again per import, storico, cambi, quotazioni e previsioni. Il sistema di riferimento è **Ubuntu Desktop 24.04 LTS** con una sessione grafica e il portachiavi GNOME sbloccato.

Quando scegli tutte le crypto, Coin Again analizza fino a tre valute contemporaneamente. Appena una termina, parte la successiva. Le previsioni giornaliere seguono lo stesso limite. Quando sono richiesti entrambi gli orizzonti, ogni crypto completa prima l’analisi a 1 giorno e poi quella a 7 giorni.

## Widget desktop

Apri **Portafoglio → Apri widget**. Il widget mostra i quattro badge del Portafoglio e le posizioni aperte della fonte selezionata. Per ogni mercato trovi le ultime previsioni a 1 e 7 giorni, la quantità e l’utile potenziale. Il simbolo Δ indica la variazione percentuale tra due quotazioni successive dello stesso mercato. Al primo prezzo, oppure se manca una quotazione confrontabile, compare un trattino.

Il widget aggiorna i prezzi con lo stesso intervallo impostato nell’app, anche quando resta aperto da solo. In basso mostra l’intervallo e l’ora dell’ultima lettura dei prezzi riuscita. Il badge del wallet riporta il saldo dell’ultima lettura del portale.

Con **⚙** puoi scegliere opacità, badge, campi e singole crypto. Il prezzo unitario nella valuta del mercato appare accanto alla variazione e si può nascondere separatamente. **Altezza lista (numero di crypto)** imposta da 1 a 20 righe, con 5 iniziali. Trascina l’angolo in basso a destra per regolare larghezza e altezza. I testi mantengono la dimensione e vanno a capo. Cambiare il numero di righe nelle impostazioni ripristina l’altezza automatica. Scorre soltanto l’elenco delle crypto. I badge e i pulsanti restano visibili. I totali comprendono anche le posizioni nascoste. **Aggiorna wallet** apre il portale nell’app principale per rileggere il saldo e **Importa CSV** apre il selettore dei file. Il pulsante **↗** apre il Portafoglio.

Attiva **Apri il widget all’accesso** per avviare il solo widget quando accedi a Ubuntu. L’opzione è inizialmente disattivata.

## Avvio dal pacchetto della release

Estrai il file Ubuntu con estensione `.tar.gz` e apri un terminale nella cartella estratta che contiene `install.sh`. L’app compilata richiede il Runtime .NET 10 e le dipendenze desktop indicate sotto. Esegui `bash install.sh` come utente normale e avvia Coin Again dal menu Applicazioni o con `~/.local/bin/coin-again`. Gli script facoltativi per i moduli IA sono nella cartella Ubuntu del repository dei sorgenti.

## Compilazione e avvio su Ubuntu

1. Estrai l’intero ZIP in una cartella scrivibile. Mantieni insieme le cartelle `Ubuntu`, `Shared`, `ChatGPT` e il file `Directory.Build.props`.
2. Controlla che `dotnet --list-sdks` mostri una versione 10.x. Per aggiungere l’SDK segui la sezione relativa alla tua versione di Ubuntu nella [guida Microsoft](https://learn.microsoft.com/dotnet/core/install/linux-ubuntu).
3. Per le dipendenze desktop mancanti puoi usare `sudo apt install python3-gi gir1.2-gtk-3.0 gir1.2-webkit2-4.1 libsecret-tools gnome-keyring` **sulla macchina Ubuntu**.
4. Dalla cartella estratta esegui

```bash
bash Ubuntu/build.sh
~/.local/bin/coin-again
```

Lo script compila, esegue i test offline con dati sintetici e aggiunge **Coin Again** al menu Applicazioni del tuo utente. Per provare anche i componenti grafici, dalla stessa cartella e da una sessione desktop aperta esegui

```bash
/usr/bin/python3 Ubuntu/tests/test_desktop.py "$HOME/.local/share/coin-again/app/CoinAgain.Ubuntu.dll"
```

## Primo utilizzo

Il Portafoglio si apre all’avvio. Con **Importa CSV Token Wallet** seleziona il CSV originale dell’App Crypto.com. Puoi importare nuovamente lo stesso file quando scarichi uno storico più recente. Il selettore in alto permette di alternare il registro CSV e quello Web.

Con **Aggiorna saldo e storico** si apre una finestra WebKit privata. Verifica che il dominio mostrato sia di Crypto.com e accedi. Apri **Accounts → Transaction History** se necessario. Coin Again legge il saldo quando il portale lo mostra e salva progressivamente le pagine dello storico. La finestra temporanea termina con la lettura. Il totale wallet riporta la data di acquisizione. Il valore quotato usa i prezzi pubblici disponibili per le posizioni ricostruite. Il risultato di vendita appare quando sono disponibili i dati per calcolarlo.

In **Impostazioni** puoi cambiare lingua, intervallo delle quotazioni, valuta dei nuovi import, valuta visualizzata, commissione e guadagno minimo. Le conversioni usano i tassi BCE e conservano gli importi originali. Nel registro Operazioni trovi anche gli importi originari, importati e visualizzati. Il pulsante di azzeramento richiede conferma e agisce sulla fonte selezionata.

## Archivio personale

I file `account.bin` e `account.bin.bak` sono in `${XDG_DATA_HOME:-$HOME/.local/share}/coin-again/wallet/`. Sono cifrati con AES-256-GCM. La chiave viene generata al primo avvio e conservata nel portachiavi tramite Secret Service. Per un backup recuperabile conserva **sia i file sia il portachiavi di quell’utente**.

Il file Windows è protetto da DPAPI. Per ricostruire il portafoglio su Ubuntu usa il CSV o una nuova lettura Web. Impostazioni, correzioni manuali e previsioni già salvate su Windows restano legate all’archivio Windows.

## Previsioni facoltative

Per volumi, prezzi, contabilità e storico basta la compilazione di base. Per generare previsioni scegli un modulo.

- **Modello locale.** Esegui `bash Ubuntu/prepare-marketai.sh` su Ubuntu. Scarica da llama.cpp il runtime CPU per x86-64 o ARM64 e da Qwen i pesi Q4 del modello. Verifica entrambi gli SHA-256 prima di copiarli in `~/.local/share/coin-again/app/MarketAI`. Poi seleziona **Qwen** nelle impostazioni.
- **ChatGPT.** Su Ubuntu servono Node.js 24 o successivo, npm, curl e tar. Esegui `bash Ubuntu/prepare-chatgpt.sh`. Lo script prepara il modulo dal commit fissato del devkit Sign in with ChatGPT e dal suo package-lock. Seleziona **ChatGPT**, salva le preferenze e scegli **Continua con ChatGPT** nella scheda Previsioni. Il consenso e la disponibilità del piano dipendono dall’account. Gli indicatori pubblici e il prompt scelto sono inviati a OpenAI. Il modulo usa il portachiavi per proteggere le credenziali.

Da **Previsioni** scegli una crypto o **Tutti** e genera le analisi a 1 e 7 giorni. La verifica confronta la direzione con il prezzo reale alla scadenza. I casi incerti sono conteggiati separatamente.

Per automatizzare la generazione scegli modello, prompt e ora locale, attiva la casella giornaliera e salva. A finestra aperta il programma verifica la scadenza. A finestra chiusa il timer systemd dell’utente controlla ogni 15 minuti durante la sessione, con accesso al portachiavi. Puoi ispezionarlo con `systemctl --user status coin-again.timer`.

## Verifiche della distribuzione

Nel preparare i sorgenti sono stati compilati e provati il motore .NET portabile, l’import e la deduplicazione, la persistenza cifrata e di recupero, la selezione delle fonti e la lettura simulata di saldo e storico. La visualizzazione GTK, il portachiavi della sessione, la pianificazione systemd e i collegamenti reali a Crypto.com e ai provider IA richiedono una verifica sulla macchina Ubuntu.
