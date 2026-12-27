#!/usr/bin/env python3
"""Build and validate the library and fresh local package consumers."""

import argparse
import os
from pathlib import Path
from xml.etree import ElementTree as ET
import subprocess
import sys
import tempfile

root = Path(__file__).resolve().parent.parent
parser = argparse.ArgumentParser(description=__doc__)
parser.add_argument("mode", choices=("smoke", "audit"), nargs="?", default="smoke")
parser.add_argument("--aot-rid")
parser.add_argument("--runtime-feed", help="Optional offline directory with the matching Native AOT packs")
args = parser.parse_args()
out = Path(tempfile.mkdtemp(prefix="drnumber-check-"))
print(f"Validation artifacts: {out}", flush=True)
if args.runtime_feed and not args.aot_rid:
    parser.error("--runtime-feed requires --aot-rid")

unit = "tests/DRNumber.Tests/DRNumber.Tests.csproj"
compat = "tests/DRNumber.CompatibilityTests/DRNumber.CompatibilityTests.csproj"
package = "tests/DRNumber.PackageTests/DRNumber.PackageTests.csproj"
library = "src/DRNumber/DRNumber.csproj"

def run(*command, env=None):
    subprocess.run(command, cwd=root, env=env, check=True)

def dotnet(*command, env=None):
    run("dotnet", *command, env=env)

def executable(project):
    return root / "tests" / project / "bin/Release/net10.0" / f"{project}.dll"

def consumer(project, name, feed, cache, *options):
    artifacts = out / name
    env = dict(os.environ, NUGET_PACKAGES=str(cache))
    dotnet("restore", project, "--source", feed, "--artifacts-path", artifacts, *options, env=env)
    dotnet("build", project, "-c", "Release", "--no-restore", "--artifacts-path", artifacts, *options, env=env)
    dotnet(artifacts / "bin" / name / "release" / f"{name}.dll", env=env)

dotnet("build", unit, "-c", "Release")
dotnet("build", compat, "-c", "Release")
contract = executable("DRNumber.CompatibilityTests")
dotnet(contract)
dotnet(contract, "--baseline")
feed = out / "feed"
dotnet("pack", library, "-c", "Release", "--no-build", "-o", feed)
version = subprocess.check_output(["dotnet", "msbuild", library, "-getProperty:PackageVersion"], cwd=root, text=True).strip()
package_version = f"-p:DRNumberPackageVersion={version}"
consumer(package, "DRNumber.PackageTests", feed, out / "packages", package_version)
consumer("samples/Quickstart/Quickstart.csproj", "Quickstart", feed, out / "packages", package_version)
applications = "samples/Applications/Applications.csproj"
application_artifacts = out / "Applications"
application_env = dict(os.environ, NUGET_PACKAGES=str(out / "application-packages"))
application_config = out / "Applications.NuGet.config"
config = ET.Element("configuration")
sources = ET.SubElement(config, "packageSources")
ET.SubElement(sources, "clear")
ET.SubElement(sources, "add", key="candidate", value=str(feed))
ET.SubElement(sources, "add", key="comparators", value="https://api.nuget.org/v3/index.json")
mapping = ET.SubElement(config, "packageSourceMapping")
ET.SubElement(ET.SubElement(mapping, "packageSource", key="candidate"), "package", pattern="DRNumber.NET")
comparators = ET.SubElement(mapping, "packageSource", key="comparators")
for pattern in ("Rationals", "PeterO.Numbers"):
    ET.SubElement(comparators, "package", pattern=pattern)
ET.ElementTree(config).write(application_config, encoding="utf-8", xml_declaration=True)
dotnet("restore", applications, "--configfile", application_config, "--artifacts-path", application_artifacts,
       package_version, env=application_env)
dotnet("build", applications, "-c", "Release", "--no-restore", "--artifacts-path", application_artifacts,
       package_version, env=application_env)
dotnet(application_artifacts / "bin" / "Applications" / "release" / "Applications.dll", env=application_env)

validation = executable("DRNumber.Tests")
if args.mode == "audit":
    for mode in ((), ("--baseline",)):
        dotnet(validation, *mode)
        for option in ("--rounding-audit-only", "--division-only", "--rational-only",
                       "--wide-rounding-only", "--conversion-text-only", "--window-only"):
            dotnet(validation, option, *mode)
    run(sys.executable, root / "scripts/reliability.py", validation, "--full")
else:
    dotnet(validation, "--smoke")
    run(sys.executable, root / "scripts/reliability.py", validation)

if args.aot_rid:
    # Runtime and linker packs come from the standard NuGet feed. Only this
    # local feed is mapped to the DRNumber.NET identity.
    config = ET.Element("configuration")
    sources = ET.SubElement(config, "packageSources")
    ET.SubElement(sources, "clear")
    ET.SubElement(sources, "add", key="candidate", value=str(feed))
    ET.SubElement(sources, "add", key="runtime", value=args.runtime_feed or "https://api.nuget.org/v3/index.json")
    mapping = ET.SubElement(config, "packageSourceMapping")
    ET.SubElement(ET.SubElement(mapping, "packageSource", key="candidate"), "package", pattern="DRNumber.NET")
    runtime_mapping = ET.SubElement(mapping, "packageSource", key="runtime")
    for pattern in ("Microsoft.*", "runtime.*"):
        ET.SubElement(runtime_mapping, "package", pattern=pattern)
    config_file = out / "NuGet.config"
    ET.ElementTree(config).write(config_file, encoding="utf-8", xml_declaration=True)

    aot_project = "samples/NativeAot/NativeAot.csproj"
    aot_options = ("-r", args.aot_rid, f"-p:DRNumberPackageVersion={version}")
    aot_env = dict(os.environ, NUGET_PACKAGES=str(out / "aot-cache"))
    aot_env.pop("RestoreSources", None)  # Use the package source mapping in this config.
    dotnet("restore", aot_project, "--configfile", config_file, "--artifacts-path", out / "aot-build",
           *aot_options, env=aot_env)
    dotnet("publish", aot_project, "-c", "Release", "--no-restore", "--artifacts-path", out / "aot-build",
           "-o", out / "aot", *aot_options, env=aot_env)
    run(out / "aot" / ("NativeAot.exe" if os.name == "nt" else "NativeAot"))

if "GITHUB_OUTPUT" in os.environ:
    with open(os.environ["GITHUB_OUTPUT"], "a", encoding="utf-8") as outputs:
        outputs.write(f"feed={feed}\n")
