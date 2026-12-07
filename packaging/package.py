"""Package the publish output for one edition. Run from any working directory."""
import argparse
from pathlib import Path
import tarfile
import xml.etree.ElementTree as ET
import zipfile

ROOT = Path(__file__).resolve().parents[1]
VERSION = ET.parse(ROOT / "Directory.Build.props").findtext("./PropertyGroup/Version")


def package(platform, publish, destination):
    destination.mkdir(parents=True, exist_ok=True)
    name = f"CoinAgain-{VERSION}-{platform}"
    if platform == "windows-x64":
        archive = destination / (name + ".zip")
        with zipfile.ZipFile(archive, "w", zipfile.ZIP_DEFLATED) as out:
            out.write(publish / "CoinAgain.exe", "CoinAgain.exe")
            out.write(ROOT / "Windows/README.md", "README-Windows.md")
    else:
        archive = destination / (name + ".tar.gz")
        files = [publish / ("CoinAgain.Ubuntu." + suffix) for suffix in ("dll", "deps.json", "runtimeconfig.json")]
        for rel in ("main.py", "holdings.py", "portal.py", "session.py", "updates.py", "widget.py", "en.json", "it.json", "lang/en.json", "lang/it.json"):
            files.append(publish / "gui" / rel)
        def permissions(info):
            info.uid = info.gid = 0
            info.uname = info.gname = ""
            info.mode = 0o755 if info.name.endswith("install.sh") else 0o644
            return info
        with tarfile.open(archive, "w:gz") as out:
            for file in files:
                out.add(file, f"{name}/app/{file.relative_to(publish).as_posix()}", filter=permissions)
            for filename in ("install.sh", "README-Ubuntu.md"):
                out.add(ROOT / "Ubuntu" / filename, f"{name}/{filename}", filter=permissions)
    return archive


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("platform", choices=("windows-x64", "ubuntu-24.04"))
    parser.add_argument("publish", type=Path)
    parser.add_argument("destination", type=Path)
    args = parser.parse_args()
    print(package(args.platform, args.publish, args.destination))
