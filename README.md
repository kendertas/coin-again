# Coin Again

Coin Again uses your Crypto.com transaction history to calculate your crypto holdings. It shows your wallet value, net spend, and estimated profit or loss if you sold your holdings at current market prices. The interface is available in English and Italian.

## Download and run the app

Download the package for your operating system from [GitHub Releases](https://github.com/kendertas/coin-again/releases).

| Operating system | Package | How to run |
| --- | --- | --- |
| Windows x64 | ZIP ending in `windows-x64.zip` | Extract the archive and open `CoinAgain.exe`. The .NET runtime is included. Reading wallet data from Crypto.com Web requires the Microsoft Edge WebView2 Runtime. |
| Ubuntu Desktop 24.04 LTS | Archive ending in `ubuntu-24.04.tar.gz` | Extract the archive, open a terminal in the extracted folder, and run `bash install.sh`. You will need the .NET 10 runtime and the desktop dependencies listed in the Ubuntu guide. |

The platform guides cover transaction imports, encrypted history, optional AI models, and daily forecasts. [Windows guide (Italian)](Windows/README.md) · [Ubuntu guide (Italian)](Ubuntu/README-Ubuntu.md)

Both editions include a desktop widget. Open it from **Portfolio → Open widget**. Use the gear icon to choose which assets to display and whether the widget opens automatically when you sign in.

Coin Again checks for updates when you open the app or launch its widget. You can also choose **Settings → Check for updates**. When a newer stable release is available, the app downloads and verifies the package for your platform. Choose **Yes** to install it and restart, or **No** to keep using your current version.

## Source code and tests

- `Windows/` contains the WPF interface and Windows integrations.
- `Ubuntu/` contains the GTK interface, keyring integration, and Ubuntu tests.
- `Shared/` contains the portfolio calculations, transaction import logic, price quotes, data storage, and translations used by both editions.
- `ChatGPT/` contains the optional ChatGPT integration. Both platform guides explain how to run the setup scripts.
- `Tests/` contains the Windows test suite.
- `packaging/` and `.github/workflows/` contain the scripts and workflows that build the release packages.

Both editions display the version number from `Directory.Build.props` in the window title.
