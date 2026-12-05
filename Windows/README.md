# Coin Again

App desktop Windows x64 per il Token Wallet e Crypto.com Web.

Quando scegli tutte le crypto, Coin Again analizza fino a tre valute contemporaneamente. Appena una termina, parte la successiva. Le previsioni giornaliere seguono lo stesso limite. Quando sono richiesti entrambi gli orizzonti, ogni crypto completa prima l’analisi a 1 giorno e poi quella a 7 giorni.

## Widget desktop

Apri **Portafoglio → Apri widget**. Il widget mostra i quattro badge del Portafoglio e le posizioni aperte della fonte selezionata. Per ogni mercato trovi le ultime previsioni a 1 e 7 giorni, la quantità e l’utile potenziale. Il simbolo Δ indica la variazione percentuale tra due quotazioni successive dello stesso mercato. Al primo prezzo, oppure se manca una quotazione confrontabile, compare un trattino.

Il widget aggiorna i prezzi con lo stesso intervallo impostato nell’app, anche quando resta aperto da solo. In basso mostra l’intervallo e l’ora dell’ultima lettura dei prezzi riuscita. Il badge del wallet riporta il saldo dell’ultima lettura del portale.

Con **⚙** puoi scegliere opacità, badge, campi e singole crypto. Il prezzo unitario nella valuta del mercato appare accanto alla variazione e si può nascondere separatamente. **Altezza lista (numero di crypto)** imposta da 1 a 20 righe, con 5 iniziali. Trascina l’angolo in basso a destra per regolare larghezza e altezza. I testi mantengono la dimensione e vanno a capo. Cambiare il numero di righe nelle impostazioni ripristina l’altezza automatica. Scorre soltanto l’elenco delle crypto. I badge e i pulsanti restano visibili. I totali comprendono anche le posizioni nascoste. **Aggiorna wallet** apre il portale nell’app principale per rileggere il saldo e **Importa CSV** apre il selettore dei file. Il pulsante **↗** apre il Portafoglio.

Attiva **Apri il widget all’accesso** per avviare il solo widget quando accedi a Windows. L’opzione è inizialmente disattivata.

## Crypto.com Web

Nel wizard scegli **Usa Crypto.com Web** oppure **Importa CSV Token Wallet**. Seleziona **Apri Crypto.com Web** e accedi sul sito nella finestra dedicata. Il browser usa WebView2 Runtime di Microsoft Edge e un profilo locale in `%LOCALAPPDATA%\CoinAgain\WebBrowser`. Puoi uscire dalla sessione dal menu del sito.

Dopo l’accesso Coin Again cerca **Accounts → Transaction History** e avvia la sincronizzazione. Se il portale resta sulla Home, apri lo storico una volta. L’app salva le righe nell’archivio cifrato, segue i comandi di pagina riconosciuti e scorre le liste. Puoi vedere quante letture sono state salvate e quante operazioni sono nuove. I filtri e l’intervallo di date attivi sul sito determinano quali movimenti sono accessibili. Se il portale non mostra come proseguire, la finestra segnala che ha salvato le righe visibili.

Con **Pausa** puoi interrompere la sincronizzazione, cambiare l’intervallo o usare **Leggi questa pagina** per acquisire una selezione manuale fino a 350 righe. **Sincronizza storico** avvia una nuova lettura. Usa il medesimo account Web per questo archivio. Nella tabella delle operazioni trovi il tipo di movimento e le valute in entrata e in uscita che il sito consente di identificare. Le conversioni fra due crypto mantengono entrambe le valute. Quando mancano il costo o i dati necessari per i calcoli, l’operazione rimane da verificare.

Coin Again riconosce le operazioni tramite l’ID visibile o, in sua assenza, tramite data e ora, direzione, crypto, quantità e importo nella valuta di pagamento. Le righe ancora da interpretare vengono conservate con il testo originale. Se due operazioni identiche senza ID compaiono insieme, l’archivio conserva entrambe. Se compaiono su pagine diverse con dati indistinguibili, puoi indicare il numero di copie in **Verifica operazione**. Da qui puoi anche completare gli importi, risolvere dati discordanti o escludere una riga dai calcoli. Per la verifica indica la quantità netta di crypto e il totale fiat effettivamente pagato o incassato. Le operazioni della precedente versione vengono recuperate dall’ultima pagina che quella versione aveva conservato.

I risultati Web usano il costo medio ponderato e sono raggruppati per valuta. La spesa netta è la differenza tra acquisti e incassi. L’utile realizzato considera il costo delle unità vendute. Puoi impostare l’obiettivo sulla posizione aperta oppure sull’intero ciclo, includendo i ricavi reinvestiti. Il costo di vendita stimato parte da 0% ed è modificabile. Per simulare l’utile sulle unità rimaste inserisci un **Prezzo di confronto** per il mercato. Questi risultati riguardano lo storico acquisito. Se alcune righe sono ancora da verificare, il programma mostra la spesa delle righe interpretate e sospende utile e obiettivo. Verifica gli orari se acquisti e vendite dello stesso giorno hanno un ordine incerto.

## Account e dati

Nella scheda **Crypto.com Web**, le righe come **Bought ETC** usano la data del gruppo, la quantità indicata in ETC e il controvalore fiat del movimento. Il segno visualizzato viene interpretato insieme al tipo di transazione. Una carta con quantità `+2.345 ETC` e importo `+€45.67 EUR` rappresenta 2,345 ETC per 45,67 EUR.

La tabella delle posizioni consulta i prezzi denaro pubblici di Crypto.com Exchange quando è aperta. La fonte indica mercato, ora della quotazione e, quando applicabile, data del cambio BCE. Una quotazione a più passaggi usa i prezzi denaro effettivi di ciascuna coppia.

Per ciascuna crypto trovi quantità, prezzo unitario, controvalore, costo medio, prezzo obiettivo ed esito del confronto. L’utile potenziale considera il costo residuo e la commissione di uscita stimata. Le vendite parziali riducono la posizione. Le impostazioni consentono di scegliere l’obiettivo sulla posizione aperta o sull’intero ciclo di acquisti e vendite. Una crypto presente solo nel wallet può avere un prezzo e un controvalore anche mentre ricostruisci il costo. Una quotazione oltre tre minuti, una quantità discordante o uno storico da verificare sospendono il segnale di vendita. Il ricavo offerto nell’App Crypto.com può differire dalla stima dell’Exchange.

Nella scheda **Crypto.com Web** scegli la **Valuta per i nuovi import** e la **Valuta di visualizzazione**, poi premi **Applica / aggiorna cambi**. Le impostazioni iniziali conservano la valuta del portale e mostrano gli importi come importati. La scelta di importazione riguarda le nuove operazioni e le nuove letture del wallet. Rileggere la stessa operazione mantiene l’importo e il cambio assegnati alla prima importazione.

Coin Again legge il [listino giornaliero ufficiale della BCE](https://www.ecb.europa.eu/stats/policy_and_exchange_rates/euro_reference_exchange_rates/html/index.en.html) usando il feed pubblico, senza chiave. Il cambio è quello dell’ultima pubblicazione disponibile al momento della richiesta. La conversione per la visualizzazione parte dal valore importato. L’archivio conserva l’originale, l’importo di importazione e una copia per ogni valuta di visualizzazione richiesta, con tasso e data. Aggiornare una vista rinnova quella copia. Il dettaglio delle letture del portale conserva il testo originale. Se il cambio manca, la riga resta in archivio e puoi riprovare con **Applica / aggiorna cambi**.

Il file del profilo è `%LOCALAPPDATA%\CoinAgain\account.bin`. Contiene storico, impostazioni, saldi e conversioni. Windows DPAPI lo cifra per l’utente Windows corrente. Ogni salvataggio sostituisce il file principale e conserva la versione valida precedente in `account.bin.bak`, anch’essa cifrata. Se il file principale manca o risulta danneggiato, l’app recupera la copia disponibile e segnala il recupero. L’azzeramento confermato dello storico aggiorna anche la copia di recupero.

Nella scheda **Crypto.com Web**, **Azzera storico Web** chiede conferma e rimuove le operazioni Web locali e le relative correzioni. Riapri il portale per importarle di nuovo. La data di una riga può provenire dall’intestazione del gruppo, anche per ricompense e trasferimenti. Quando il portale espone l’orario, l’archivio mostra anche quello.

Coin Again cerca il saldo durante la sincronizzazione. Puoi usare **Aggiorna valore wallet** per rileggerlo da Accounts o Crypto Wallet. Il riepilogo indica il nome del saldo, la valuta e il momento della lettura. Il confronto con il capitale netto richiede versamenti meno prelievi per lo stesso wallet. Il confronto automatico con il costo delle posizioni aperte richiede che valuta, quantità e valore complessivo coincidano con i dati acquisiti. Per ogni crypto con quantità e controvalore disponibili, il prezzo unitario della lettura alimenta il confronto con l’obiettivo. Un prezzo inserito manualmente ha la precedenza.

## Interpretare i risultati

La scheda **Log** conserva le ultime 200 voci. Per le previsioni giornaliere riporta la crypto, l’orizzonte e il problema riscontrato.

Gli importi sono espressi nella valuta di quotazione del mercato. Per esempio, BTC_USD e BTC_USDT hanno valute di quotazione distinte. Acquisti e ricavi includono le commissioni storiche pagate nella valuta di quotazione. Una commissione nella valuta base modifica la quantità di crypto.

- **Spesa netta** è la somma degli acquisti meno i ricavi delle vendite registrate. Può essere negativa dopo aver recuperato più del capitale impiegato. Riguarda gli scambi registrati, mentre i trasferimenti bancari e i versamenti seguono un altro percorso.
- **Costo aperto** è il costo medio ponderato attribuito alle unità rimaste dopo ciascuna vendita.
- **Utile realizzato** è il ricavo delle vendite meno il costo medio delle unità cedute.
- **Obiettivo sulla posizione aperta** richiede che il ricavo netto della vendita copra il costo aperto più la percentuale scelta.
- **Obiettivo sull’intero ciclo** considera ogni acquisto e vendita registrati sullo stesso mercato. Il ricavo richiesto oggi è la spesa netta cumulata più la percentuale scelta applicata al massimo storico della spesa netta su quel mercato.

Esempio per l’intero ciclo, con commissioni pari a zero. Acquisti 10 unità per 100 USD, vendi tutto per 150 USD e riacquisti 10 unità per 150 USD. La spesa netta è 100 USD, il costo aperto 150 USD e l’utile realizzato 50 USD. Con obiettivo 10%, il prezzo per unità è 11 USD sull’intero ciclo oppure 16,50 USD sulla posizione aperta.

Il calcolo usa la commissione di vendita impostata nel portafoglio. Profondità del mercato, slippage e imposte possono cambiare il ricavo effettivo.

## Integrare lo storico

La scheda **Portafoglio → Quotazioni correnti** usa lo storico retail selezionato e il miglior prezzo denaro pubblico di Crypto.com Exchange. Mostra quante posizioni hanno un prezzo recente, la spesa netta registrata e il risultato stimato dopo la commissione di vendita. L’intervallo iniziale è 60 secondi e può essere modificato nella sezione Quotazioni correnti da 5 a 3600 secondi.

Coin Again identifica le distribuzioni Terra 2.0 confrontando la migrazione LUNA/LUNC di maggio 2022 con l’importo della prima tranche LUNA2 e le rate successive. Il costo monetario di acquisto delle unità ricevute è zero. Una conversione dust trasferisce al CRO il costo attribuito alle unità cedute. Le righe originali restano consultabili nello storico. [Piano di distribuzione Terra](https://docs.terra.money/learn/protocol/)

Per importare il Token Wallet dell’App Crypto.com, apri **Crypto.com Web → Importa CSV** e seleziona il file originale. Coin Again legge i timestamp in UTC, i decimali con virgola o punto e la colonna `Transaction Kind`. Puoi alternare **Mostra storico Web** e **Mostra storico CSV**. Ogni vista usa la propria fonte, così un acquisto presente in entrambe viene contato una volta. Puoi importare esportazioni con periodi sovrapposti.

I premi di staking, Earn, Mystery Box, Mission, Airdrop Arena e Supercharger accreditano la crypto ricevuta. Le quantità comprendono anche gli asset vincolati. Per le conversioni dust il costo medio della quantità ceduta passa alla crypto ricevuta. Il lettore raggruppa le righe della stessa famiglia entro tre secondi quando trova un accredito e uno o più addebiti. Una conversione incompleta o una rettifica di saldo con costo sconosciuto viene segnalata nella posizione. Il dettaglio conserva le colonne originali dell’esportazione.

## Scenario di mercato

All’avvio, il Portafoglio mostra in alto il valore quotato, la spesa netta e il guadagno o la perdita stimati vendendo tutto, dopo la commissione configurata. I guadagni sono verdi, le perdite rosse e il pareggio neutro. Il risultato resta in attesa se mancano quotazioni aggiornate o dati sui costi. Ogni valuta mantiene i propri totali.

Accanto a ogni crypto trovi la previsione più recente a 1 giorno e quella a 7 giorni, con la direzione e la data e ora locali di emissione. Il Portafoglio usa le previsioni manuali e giornaliere salvate. Passando sul badge puoi leggere la coppia e il modello usati.

Il badge **Valore wallet** riporta il totale mostrato da Crypto.com Web e la data e ora dell’ultima lettura. **Aggiorna saldo** apre il portale per acquisire un nuovo totale. Il badge resta disponibile anche quando consulti il CSV Token Wallet. Se il cambio nella valuta di visualizzazione è in attesa, il saldo appare nella valuta del portale.

In **Previsioni** scegli una crypto o **Tutte le crypto**, imposta **1 giorno** o **7 giorni** e premi **Genera previsione**. L’app usa il modello e il prompt indicati nella scheda e salva ogni previsione completata nello storico. Puoi interrompere l’elaborazione con **Annulla**.

Apri **Portafoglio → Scenario di mercato**, scegli la crypto e l’orizzonte di 1 o 7 giorni, quindi premi **Analizza ora**. L’app legge i bid spot correnti e fino a 130 candele giornaliere dalle API pubbliche di Crypto.com. Preferisce la valuta del portafoglio e mostra la coppia effettivamente utilizzata. L’analisi considera le sedute UTC concluse e, quando disponibile, il rendimento settimanale di Bitcoin nella stessa valuta.

Lo scenario basso, mediano e alto applica al prezzo denaro il 10°, 50° e 90° percentile dei rendimenti delle ultime 60 finestre dello stesso orizzonte. La verifica retrospettiva confronta ogni fascia con la chiusura successiva all’orizzonte previsto usando solo dati disponibili alla data della stima. Le finestre settimanali si sovrappongono. La verifica misura la fascia storica. L’accuratezza futura del giudizio qualitativo di Qwen rimane sconosciuta.

Il modulo locale facoltativo si installa nella cartella **MarketAI** accanto a **CoinAgain.exe**. Il modello Qwen2.5-0.5B-Instruct Q4_K_M usa la CPU tramite llama.cpp soltanto durante l’analisi. Riceve coppia, orizzonte, rendimenti sintetici e riferimento BTC. Chiavi, storico personale e quantità possedute rimangono esclusi dal prompt.

Dalla radice dei sorgenti, esegui `./Prepare-MarketAI.ps1 -Destination ./publish/MarketAI` in PowerShell su Windows x64 per ottenere modello e runtime dalle versioni ufficiali fissate e verificare gli hash SHA-256. Copia la cartella MarketAI accanto all’eseguibile della release. Per il test con dati correnti e inferenza reale aggiungi `--verify-local-model ./publish/MarketAI` agli argomenti del progetto Tests.

## Previsioni e account ChatGPT

In **Portafoglio → Scenario di mercato** puoi scegliere Qwen locale oppure **ChatGPT → Continua con ChatGPT**. Il browser chiede di autorizzare l’uso del piano. L’app usa il primo modello disponibile nel catalogo autorizzato dell’account e ne registra il nome. **Gestisci utilizzo** apre i limiti del piano. Per scollegare l’account scegli **Scollega ChatGPT**. Il modulo usa il DevKit ufficiale OpenAI per progetti personali, con credenziali protette da Windows DPAPI.

Puoi selezionare un prompt bilanciato, uno incentrato sul trend o un confronto con Bitcoin. Con **Personalizzato** puoi scrivere e salvare più prompt e richiamarli dal menu. Al servizio cloud vengono inviati i dati pubblici sintetici e il testo che inserisci nel prompt.

Ogni risposta valida viene registrata nell’archivio cifrato del profilo insieme a modello, prompt, orizzonte, segnali disponibili e prezzo denaro iniziale. La scheda **Previsioni** verifica ogni risultato con la chiusura del minuto che termina alla scadenza o immediatamente dopo, sulla stessa coppia Crypto.com. L’app recupera i prezzi all’avvio e mentre è aperta. Se la candela esatta è indisponibile, riprova. La percentuale include le sole indicazioni rialziste e ribassiste con prezzo verificato. Il prezzo invariato conta come errore. Due analisi richieste nello stesso momento sono due osservazioni, anche quando si sovrappongono.

Il pacchetto ChatGPT include il runtime necessario e si può usare senza scaricare MarketAI. Per ricostruire il modulo cloud da sorgente esegui `./Prepare-ChatGPT.ps1 -Destination ./publish/ChatGPT` con PowerShell 7 su Windows x64. Copia la cartella ChatGPT generata accanto all’eseguibile della release. La versione del DevKit è fissata nello script. Le licenze sono incluse nel pacchetto. [Guida ufficiale OpenAI](https://developers.openai.com/cookbook/articles/sign-in-with-chatgpt)

## Previsioni giornaliere

Apri **Previsioni**, scegli modello e prompt, salva le preferenze, seleziona l’ora locale e attiva **1 e 7 giorni**. Il programma usa la configurazione mostrata all’attivazione. Per cambiarla usa **Aggiorna programma**. La fonte dei saldi è quella selezionata per il portafoglio. Le crypto con più valute di quotazione vengono analizzate una volta per orizzonte.

Windows avvia Coin Again in background all’ora scelta anche quando la finestra è chiusa, con l’utente connesso. All’apertura dopo l’ora prevista vengono recuperate le analisi mancanti di oggi. Un’esecuzione interrotta riparte dalle previsioni mancanti. I giorni interamente trascorsi non vengono ricostruiti con prezzi successivi. Gli errori per crypto sono consultabili in **Log**. L’opzione è inizialmente disattivata, alle 09:00 locali.

## File di lingua

I testi sono in `Shared/Languages/it.json` e `Shared/Languages/en.json`. Per aggiungere una lingua all’eseguibile già compilato, crea accanto a CoinAgain.exe una cartella `Languages` e copia al suo interno una traduzione, ad esempio `fr.json`. Conserva le chiavi e i segnaposto come `{0}`. Imposta `lang` sul nome della lingua e riavvia l’app. Per le voci mancanti viene usato l’inglese.

## Sviluppo e test

Servono Windows e .NET SDK 10. Esegui questi comandi dalla radice del repository.

```powershell
dotnet run --project Tests/Tests.csproj -c Release
dotnet run --project Tests/Tests.csproj -c Release -- --public
dotnet publish Windows/Portfolio.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:EnableCompressionInSingleFile=true -p:DebugType=None -p:DebugSymbols=false -o publish
```

I test sono separati dall’app in `Tests/Tests.cs` e `Tests/WebTests.cs`. I casi Web usano WebView2 Runtime con pagine di esempio locali. L’opzione `--public` esegue anche una richiesta pubblica reale per strumenti e prezzi. Con `--portal-check` si può provare l’apertura del portale pubblico in un profilo temporaneo. Le verifiche private usano dati simulati.

## Fonti

- [REST API di Crypto.com Exchange](https://exchange-developer.crypto.com/exchange-non-us/v1/docs/api/rest-introduction)

