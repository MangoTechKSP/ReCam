"""Create a CKAN sidecar for a tested ReCam release ZIP. Requires PyYAML."""
from pathlib import Path
import hashlib
import json
import re
import sys
from zipfile import ZipFile
import yaml


def build(archive):
    metadata = yaml.safe_load(Path(__file__).with_name("ReCam.netkan").read_text(encoding="utf-8-sig"))
    repo = re.fullmatch(r"#/ckan/github/([\w-]+)/([\w.-]+)", metadata.pop("$kref"))
    metadata.pop("x_netkan_version_edit", None)
    version = re.fullmatch(r"ReCam-(\d+\.\d+\.\d+)\.zip", archive.name)
    if not version or not repo:
        raise ValueError("Unexpected release archive name")
    version = version[1]
    if metadata["depends"] != [{"name": "ReAtmo"}] or metadata["install"] != [
            {"file": "GameData/ReCam", "install_to": "GameData"}]:
        raise ValueError("Verify the install rule and dependency before publishing")
    with ZipFile(archive) as package:
        names = package.namelist()
        if (len(set(names)) != len(names) or package.testzip() is not None or
                any("\\" in path or ".." in path.split("/") or path.startswith("/") for path in names)):
            raise ValueError("Invalid ZIP entries")
        if any(not name.startswith("GameData/ReCam/") and name != "GameData/" for name in names):
            raise ValueError("Only GameData/ReCam may appear in the release ZIP")
        files = package.infolist()
        expected = {"GameData/ReCam/" + name for name in (
            "Plugins/ReCam.dll", "Profiles/ReCam.cfg", "Shaders/recam-windows.bundle",
            "Shaders/recam-linux.bundle", "Shaders/recam-macos.bundle")}
        if {entry.filename for entry in files if not entry.is_dir()} != expected:
            raise ValueError("Unexpected GameData contents")
        size = sum(entry.file_size for entry in files)
    author, repository = repo.groups()
    base = f"https://github.com/{author}/{repository}"
    metadata.update(author=author, license="AGPL-3.0",
                    resources={"homepage": base, "repository": base, "bugtracker": f"{base}/issues"},
                    spec_version="v1.34", version=version, download_size=archive.stat().st_size,
                    download=f"{base}/releases/download/v{version}/{archive.name}",
                    download_hash={"sha256": hashlib.sha256(archive.read_bytes()).hexdigest().upper()},
                    download_content_type="application/zip", install_size=size)
    out = archive.with_suffix(".ckan")
    out.write_text(json.dumps(metadata, ensure_ascii=False, indent=2) + "\n", encoding="utf-8")
    print(out, metadata["download_hash"]["sha256"])


if __name__ == "__main__":
    build(Path(sys.argv[1]))
