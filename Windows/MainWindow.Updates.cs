using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using System.IO;
using System.IO.Compression;
using System.Windows;

namespace Portfolio;

public partial class MainWindow
{
    bool updateRunning, manualUpdate;

    internal async Task CheckForUpdates(bool manual = false)
    {
        manualUpdate |= manual;
        if (manual) Say(T("updateChecking"));
        if (updateRunning) return;
        updateRunning = true;
        var lifetime = spotLifetime.Token;
        DirectoryInfo? download = null;
        bool installAttempted = false;
        try
        {
            download = Directory.CreateTempSubdirectory("CoinAgain-update-");
            var version = await Task.Run(() => AppUpdates.Download(download.FullName, lifetime), lifetime);
            lifetime.ThrowIfCancellationRequested();
            if (version == null)
            {
                if (manualUpdate) Say(T("updateCurrent", AppVersion.Number));
                return;
            }

            // Wait for other dialogs and portfolio work before offering a restart.
            while (!IsEnabled || activeDaily != null || Application.Current.Windows.Cast<Window>()
                       .Any(w => w != this && w != widget && w.IsVisible))
                await Task.Delay(500, lifetime);
            var owner = IsVisible ? this : widget;
            if (owner == null) return;
            if (manualUpdate) Say("");
            if (MessageBox.Show(owner, T("updateInstall", version), "Coin Again", MessageBoxButton.YesNo,
                    MessageBoxImage.Question, MessageBoxResult.No) != MessageBoxResult.Yes) return;

            var package = Path.Combine(download.FullName, $"CoinAgain-{version}-windows-x64.zip");
            installAttempted = true;
            StartWindowsUpdate(package, !IsVisible);
            Application.Current.Shutdown();
        }
        catch (OperationCanceledException) when (lifetime.IsCancellationRequested) { }
        catch (Exception e)
        {
            if (!lifetime.IsCancellationRequested)
                Say(T("updateFailed", e.GetBaseException().Message));
            if (installAttempted && !lifetime.IsCancellationRequested)
                MessageBox.Show(IsVisible ? this : widget!, message, "Coin Again", MessageBoxButton.OK, MessageBoxImage.Error);
        }
        finally
        {
            updateRunning = manualUpdate = false;
            try { download?.Delete(true); } catch (IOException) { }
        }
    }

    [UnconditionalSuppressMessage("SingleFile", "IL3000", Justification = "An empty assembly location identifies the single-file distribution.")]
    void StartWindowsUpdate(string package, bool widgetOnly)
    {
        string target = Environment.ProcessPath!;
        if (!string.IsNullOrEmpty(typeof(Program).Assembly.Location))
            throw new InvalidOperationException(T("updatePortable"));
        // Place the replacement beside the executable so File.Replace stays on the same volume.
        var stage = Directory.CreateDirectory(Path.Combine(Path.GetDirectoryName(target)!, ".CoinAgain-update-" + Guid.NewGuid().ToString("N")));
        try
        {
            using (var zip = ZipFile.OpenRead(package))
            {
                var exe = zip.GetEntry("CoinAgain.exe") ?? throw new InvalidDataException("CoinAgain.exe");
                exe.ExtractToFile(Path.Combine(stage.FullName, "new.exe"));
            }

            var start = new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, @"WindowsPowerShell\v1.0\powershell.exe"))
                { UseShellExecute = false, CreateNoWindow = true };
            start.Environment["COIN_UPDATE_TARGET"] = target;
            start.Environment["COIN_UPDATE_STAGE"] = stage.FullName;
            start.Environment["COIN_UPDATE_PID"] = Environment.ProcessId.ToString();
            start.Environment["COIN_UPDATE_WIDGET"] = widgetOnly ? "1" : "0";
            start.Environment["COIN_UPDATE_ERROR"] = T("updateFailed", "");
            start.ArgumentList.Add("-NoProfile");
            start.ArgumentList.Add("-NonInteractive");
            start.ArgumentList.Add("-Command");
            start.ArgumentList.Add("""
                $ErrorActionPreference = 'Stop'
                $stage = $env:COIN_UPDATE_STAGE
                $target = $env:COIN_UPDATE_TARGET
                $backup = Join-Path $stage 'previous.exe'
                try {
                    $app = Get-Process -Id $env:COIN_UPDATE_PID -ErrorAction SilentlyContinue
                    if ($app) { $app.WaitForExit() }
                    [IO.File]::Replace((Join-Path $stage 'new.exe'), $target, $backup)
                    if ($env:COIN_UPDATE_WIDGET -eq '1') { Start-Process -FilePath $target -ArgumentList '--widget' }
                    else { Start-Process -FilePath $target }
                    Remove-Item -LiteralPath $backup -ErrorAction SilentlyContinue
                } catch {
                    $reason = $_.Exception.Message
                    if ([IO.File]::Exists($backup)) {
                        [IO.File]::Replace($backup, $target, (Join-Path $stage 'failed.exe'))
                    }
                    Add-Type -AssemblyName PresentationFramework
                    [void][Windows.MessageBox]::Show(($env:COIN_UPDATE_ERROR + $reason), 'Coin Again')
                } finally {
                    if (-not [IO.File]::Exists($backup)) { Remove-Item -LiteralPath $stage -Recurse -Force }
                }
                """);
            using var helper = Process.Start(start) ?? throw new IOException("PowerShell");
        }
        catch
        {
            stage.Delete(true);
            throw;
        }
    }
}
