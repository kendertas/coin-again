import os
from pathlib import Path
import shutil
import sys
import tarfile
import tempfile

from gi.repository import Gio, GLib, Gtk

from session import APP


def install_package(package, version, app):
    """Replace package files on the installation filesystem while retaining optional modules."""
    prefix = Path("CoinAgain-" + version + "-ubuntu-24.04", "app")
    with tempfile.TemporaryDirectory(prefix=".coin-again-update-", dir=app.parent) as stage:
        fresh, backups = Path(stage, "new"), Path(stage, "previous")
        files = []
        with tarfile.open(package, "r:gz") as archive:
            for member in archive:
                path = Path(member.name)
                if member.isdir() or not path.is_relative_to(prefix):
                    continue
                rel = path.relative_to(prefix)
                if not member.isfile() or not rel.parts or ".." in rel.parts:
                    raise ValueError("Invalid package entry: " + member.name)
                dest = fresh / rel
                dest.parent.mkdir(parents=True, exist_ok=True)
                with archive.extractfile(member) as source, dest.open("xb") as out:
                    shutil.copyfileobj(source, out)
                files.append(rel)
        for required in ("CoinAgain.Ubuntu.dll", "CoinAgain.Ubuntu.deps.json",
                         "CoinAgain.Ubuntu.runtimeconfig.json", "gui/main.py"):
            if Path(required) not in files:
                raise ValueError("Missing package file: " + required)

        replaced = []
        try:
            for rel in files:
                target = app / rel
                if not target.parent.resolve().is_relative_to(app.resolve()):
                    raise ValueError("Invalid installation path: " + str(rel))
                target.parent.mkdir(parents=True, exist_ok=True)
                if target.exists() or target.is_symlink():
                    backup = backups / rel
                    backup.parent.mkdir(parents=True, exist_ok=True)
                    os.link(target, backup, follow_symlinks=False)
                os.replace(fresh / rel, target)
                replaced.append(rel)
        except Exception:
            for rel in reversed(replaced):
                backup = backups / rel
                if backup.exists() or backup.is_symlink():
                    os.replace(backup, app / rel)
                else:
                    (app / rel).unlink()
            raise


class Updater:
    def __init__(self, window, dialog):
        self.window = window
        self.dialog = dialog
        self.folder = self.process = None
        self.manual = False

    def close(self):
        if self.process is not None:
            self.process.force_exit()
            self.process = None
        if self.folder is not None:
            self.folder.cleanup()
            self.folder = None

    def check(self, manual=False):
        w = self.window
        self.manual |= manual
        if self.folder is not None:
            return
        try:
            self.folder = tempfile.TemporaryDirectory(prefix="coin-again-update-")
            w.update_button.set_label(w.t("updateChecking"))
            self.process = Gio.Subprocess.new(["dotnet", str(APP / "CoinAgain.Ubuntu.dll"),
                                               "--download-update", self.folder.name],
                                              Gio.SubprocessFlags.STDOUT_PIPE | Gio.SubprocessFlags.STDERR_PIPE)
            self.process.communicate_utf8_async(None, None, self.downloaded)
        except Exception as exc:
            self.finish("", str(exc))

    def downloaded(self, process, result):
        if self.process != process:
            return
        self.process = None
        try:
            _, version, error = process.communicate_utf8_finish(result)
            if not process.get_successful():
                raise RuntimeError(error.strip() or "Download failed.")
        except Exception as exc:
            self.finish("", str(exc))
            return
        self.finish(version.strip(), "")

    def finish(self, version, error):
        w = self.window
        if w.disposed:
            self.close()
            return False
        # A modal prompt must not interrupt a wallet operation or another dialog.
        if (version or self.manual) and (w.busy or any(win.get_modal() and win.get_visible() for win in Gtk.Window.list_toplevels())):
            GLib.timeout_add(500, self.finish, version, error)
            return False
        parent = w if w.get_visible() else w.portfolio_widget
        try:
            if error or not version:
                if self.manual:
                    message = w.t("updateFailed").format(error) if error else w.t("updateCurrent").format(w.state["version"])
                    self.dialog(parent, message)
                return False
            w.busy = True
            if self.dialog(parent, w.t("updateInstall").format(version), True):
                package = Path(self.folder.name, "CoinAgain-" + version + "-ubuntu-24.04.tar.gz")
                install_package(package, version, APP)
                widget_only = not w.get_visible()
                self.close()
                w.session.close()
                args = [sys.executable, str(APP / "gui/main.py")] + (["--widget"] if widget_only else [])
                try:
                    os.execv(sys.executable, args)
                except OSError:
                    self.dialog(parent, w.t("updateRestart"))
                    w.get_application().quit()
        except Exception as exc:
            self.dialog(parent, w.t("updateFailed").format(exc))
        finally:
            if version:
                w.busy = False
                w.schedule_quotes()
            self.manual = False
            self.close()
            w.update_button.set_label(w.t("updateCheck"))
        return False
