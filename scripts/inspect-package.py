#!/usr/bin/env python3
"""Verify the beta package manifest, product-only contents, XML and portable PDB."""

import argparse
from pathlib import Path
import subprocess
import tempfile
from xml.etree import ElementTree as ET
from zipfile import ZipFile

parser = argparse.ArgumentParser(description=__doc__)
parser.add_argument("feed", type=Path)
parser.add_argument("version", nargs="?")
args = parser.parse_args()
root = Path(__file__).resolve().parent.parent
version = args.version or subprocess.check_output(
    ["dotnet", "msbuild", "src/DRNumber/DRNumber.csproj", "-getProperty:PackageVersion"], cwd=root, text=True).strip()
manifest = "DRNumber.NET.nuspec"
common = {manifest, "_rels/.rels", "[Content_Types].xml",
          "package/services/metadata/core-properties/nuget.psmdcp"}
metadata_ns = {"n": "http://schemas.microsoft.com/packaging/2012/06/nuspec.xsd"}
prefix = "lib/net10.0/DRNumber."

def require(condition, failure):
    if not condition:
        raise SystemExit(f"FAILED {failure}")

with tempfile.TemporaryDirectory() as temporary:
    for extension, extra in (
        ("nupkg", {"LICENSE", "README.md", "CHANGELOG.md", prefix + "dll", prefix + "xml"}),
        ("snupkg", {prefix + "pdb"}),
    ):
        path = args.feed / f"DRNumber.NET.{version}.{extension}"
        with ZipFile(path) as archive:
            require(sorted(archive.namelist()) == sorted(common | extra), f"unexpected files in {extension}")
            require(archive.testzip() is None, f"invalid {extension} CRC")
            metadata = ET.fromstring(archive.read(manifest)).find("n:metadata", metadata_ns)
            require(metadata is not None, f"missing {extension} metadata")

            def text(name):
                return metadata.findtext(f"n:{name}", namespaces=metadata_ns)

            require(text("id") == "DRNumber.NET" and text("version") == version, "package identity")
            groups = metadata.findall("n:dependencies/n:group", metadata_ns)
            require(len(groups) == 1 and groups[0].get("targetFramework") == "net10.0" and not list(groups[0]),
                    "target framework and runtime dependencies")
            repo = metadata.find("n:repository", metadata_ns)
            require(repo is not None and repo.get("url") == "https://github.com/KamilCoolas/DRNumber.NET.git" and
                    repo.get("type") == "git" and not repo.get("commit"), "repository provenance")
            if extension == "nupkg":
                require(text("license") == "MIT" and text("readme") == "README.md" and
                        all(text(name) for name in ("description", "releaseNotes", "copyright", "authors")),
                        "missing license, README or release metadata")
                for name in ("LICENSE", "README.md", "CHANGELOG.md"):
                    require(archive.read(name) == (root / name).read_bytes(), f"unexpected {name}")
                docs = ET.fromstring(archive.read(prefix + "xml"))
                require(docs.findtext("assembly/name") == "DRNumber", "assembly documentation name")
                members = docs.findall("members/member")
                require(bool(members) and all(member.find("summary") is not None or
                                              member.find("inheritdoc") is not None for member in members),
                        "missing XML summary or inheritdoc")
                print(f"PASS {path.name} bytes={path.stat().st_size}, XML member records={len(members)}", flush=True)
            else:
                print(f"PASS {path.name} bytes={path.stat().st_size}", flush=True)
                pdb = Path(temporary) / "DRNumber.pdb"
                pdb.write_bytes(archive.read(prefix + "pdb"))
                project = Path(temporary) / "InspectSymbols.csproj"
                project.write_text(
                    '<Project Sdk="Microsoft.NET.Sdk"><PropertyGroup>'
                    '<OutputType>Exe</OutputType><TargetFramework>net10.0</TargetFramework>'
                    '<ImplicitUsings>enable</ImplicitUsings><Nullable>enable</Nullable>'
                    '<TreatWarningsAsErrors>true</TreatWarningsAsErrors></PropertyGroup>'
                    '</Project>', encoding="utf-8")
                (project.parent / "Program.cs").write_bytes((root / "scripts/inspect-symbols.cs").read_bytes())
                subprocess.run(["dotnet", "run", "--project", project, "-c", "Release", "--", pdb, root / "src/DRNumber"],
                               cwd=root, check=True)
