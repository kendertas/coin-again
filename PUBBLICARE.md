# Pubblicare Coin Again su GitHub

## Primo caricamento dei sorgenti

1. Crea su GitHub un repository vuoto chiamato `CoinAgain`. Scegli tu se renderlo pubblico o privato. Lascia deselezionate le opzioni che creano README, licenza e .gitignore.
2. Apri PowerShell nella cartella del progetto che contiene `Directory.Build.props`, `Windows`, `Ubuntu`, `Shared` e `.github`. I pacchetti di distribuzione vanno negli allegati della release. La cartella del progetto contiene i sorgenti pronti per il primo commit.
3. Esegui i comandi seguenti, sostituendo `TUO-UTENTE` con il tuo account od organizzazione.

```powershell
git init -b main
git add .
git status --short
git commit -m "Coin Again 1.0.0"
git remote add origin https://github.com/TUO-UTENTE/CoinAgain.git
git push -u origin main
```

Al primo utilizzo Git può chiederti di impostare nome ed email per il commit e di accedere a GitHub per il push. Se la cartella è già un clone, usa il suo remote esistente. [Guida GitHub al primo caricamento](https://docs.github.com/en/migrations/importing-source-code/using-the-command-line-to-import-source-code/adding-locally-hosted-code-to-github)

## Creare la release con GitHub Actions

Dopo il primo push, apri il repository su GitHub e verifica che nella scheda **Actions** sia disponibile **Coin Again release**. Poi, dalla stessa cartella, esegui

```powershell
git tag -a v1.0.0 -m "Coin Again 1.0.0"
git push origin v1.0.0
```

GitHub compila e testa le due edizioni su runner Windows e Ubuntu. Quando entrambi i job hanno completato i test, il workflow crea una **bozza** nella pagina **Releases** con i due pacchetti allegati. Apri la bozza, scrivi le note della versione e premi **Publish release**. GitHub aggiunge automaticamente gli archivi dei sorgenti corrispondenti al tag.

Per una versione successiva modifica `<Version>` in `Directory.Build.props`, salva il commit e invia un nuovo tag corrispondente, ad esempio `v1.0.1`. Il workflow controlla che versione e tag coincidano.

## Caricare manualmente i due file compilati

Se gestisci le release manualmente, disattiva il workflow **Coin Again release** dalla scheda **Actions** prima di creare il tag. Vai in **Releases → Draft a new release**, scegli o crea il tag `v1.0.0` sul commit desiderato e inserisci **Coin Again 1.0.0** come titolo. Trascina entrambi i file nell’area degli allegati della stessa release.

- `CoinAgain-1.0.0-windows-x64.zip`
- `CoinAgain-1.0.0-ubuntu-24.04.tar.gz`

Premi **Publish release** quando i due allegati risultano caricati. Per aggiornare una bozza già creata da Actions, puoi aprirla e modificarne direttamente gli allegati. [Guida GitHub alle release](https://docs.github.com/en/repositories/releasing-projects-on-github/managing-releases-in-a-repository)

## Rigenerare gli allegati su ciascun sistema

Dalla radice del repository servono Python 3 e .NET SDK 10. Su Windows x64 esegui

```powershell
dotnet run --project Tests/Tests.csproj -c Release
dotnet publish Windows/Portfolio.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:EnableCompressionInSingleFile=true -p:DebugType=None -p:DebugSymbols=false -o publish
python packaging/package.py windows-x64 publish dist
```

Su Ubuntu Desktop 24.04 LTS, con le dipendenze desktop installate, esegui

```bash
dotnet publish Ubuntu/CoinAgain.Ubuntu.csproj -c Release --no-self-contained -o publish
python3 Ubuntu/tests/test_engine.py publish/CoinAgain.Ubuntu.dll
/usr/bin/python3 Ubuntu/tests/test_desktop.py publish/CoinAgain.Ubuntu.dll
python3 packaging/package.py ubuntu-24.04 publish dist
```

I pacchetti da allegare si trovano in `dist/`. Entrambi contengono l’app di base. Le guide incluse spiegano come aggiungere i moduli IA facoltativi.
