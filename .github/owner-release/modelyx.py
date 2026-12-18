"""Build the desktop updater asset names, per-user MSI, DEB and WASM site."""
import hashlib
import json
import os
from pathlib import Path
import plistlib
import shutil
import subprocess
import uuid
import xml.etree.ElementTree as ET
import zipfile

rid, version = os.environ["RID"], os.environ["VERSION"]
base = Path("delivery")
out = Path("dist-release")
browser = rid == "wasm"
product = "Modelyx-Browser" if browser else "Modelyx-Desktop"
name = f"{product}-{version}-{rid}"


def run(*args):
    subprocess.run(args, check=True)


def notices(root):
    shutil.copyfile("LICENSE", root / "LICENSE.txt")
    directory = root / "licenses"
    directory.mkdir(exist_ok=True)
    manifest = Path("src/Modeling.Browser/obj/project.assets.json") if browser else root / "Modelyx.deps.json"
    data = json.loads(manifest.read_text(encoding="utf-8-sig"))
    lines = ["Modelyx " + version, "https://github.com/AtomUICommunity/Modelyx"]
    for key, item in data["libraries"].items():
        if item["type"] == "project":
            continue
        key = key.removeprefix("runtimepack.")
        lines.append("https://www.nuget.org/packages/" + key)
        package = Path.home() / ".nuget/packages" / key.lower()
        if package.is_dir():
            for file in package.iterdir():
                if file.is_file() and file.name.lower().startswith(("license", "third-party-notices", "notice", "copying")):
                    shutil.copyfile(file, directory / (key.replace("/", "-") + "-" + file.name))
    (root / "ThirdPartyNotices.txt").write_text("\n".join(lines), encoding="utf-8")


def msi(root):
    # Keep the product family, language and per-user installation path used by earlier releases.
    add = ET.SubElement
    wix = ET.Element("Wix", xmlns="http://wixtoolset.org/schemas/v4/wxs")
    pkg = add(wix, "Package", Name="Modelyx", Manufacturer="Modelyx Contributors", Language="2052",
              UpgradeCode="5E0A9B14-910E-45B9-B1B3-B4F6A1D10E5B", Scope="perUser", Version=version)
    add(pkg, "MajorUpgrade", DowngradeErrorMessage="A newer version is already installed.")
    add(pkg, "MediaTemplate", EmbedCab="yes")
    add(pkg, "Icon", Id="ModelyxIcon", SourceFile="src/Modeling.Desktop/Assets/modelyx.ico")
    add(pkg, "Property", Id="ARPPRODUCTICON", Value="ModelyxIcon")
    local = add(pkg, "StandardDirectory", Id="LocalAppDataFolder")
    programs = add(local, "Directory", Id="Programs", Name="Programs")
    add(pkg, "StandardDirectory", Id="ProgramMenuFolder")
    folders = {Path("."): add(programs, "Directory", Id="INSTALLFOLDER", Name="Modelyx")}
    feature = add(pkg, "Feature", Id="Main", Title="Modelyx", Level="1")
    for file in sorted(root.rglob("*")):
        rel = file.relative_to(root)
        index = hashlib.sha256(rel.as_posix().encode()).hexdigest()[:28]
        parent = folders[rel.parent]
        if file.is_dir():
            folders[rel] = add(parent, "Directory", Id="D" + index, Name=file.name)
            continue
        guid = str(uuid.uuid5(uuid.NAMESPACE_URL, "https://github.com/AtomUICommunity/Modelyx/files/" + rel.as_posix()))
        component = add(parent, "Component", Id="C" + index, Guid=guid)
        add(component, "File", Id="F" + index, Source=str(file))
        add(component, "RegistryValue", Root="HKCU", Key=r"Software\Modelyx\Installed",
            Name=index, Type="integer", Value="1", KeyPath="yes")
        if rel.name == "Modelyx.exe":
            add(component, "Shortcut", Id="LaunchModelyx", Name="Modelyx", Directory="ProgramMenuFolder",
                Target="[INSTALLFOLDER]Modelyx.exe", WorkingDirectory="INSTALLFOLDER", Icon="ModelyxIcon")
        add(feature, "ComponentRef", Id="C" + index)
    ET.ElementTree(wix).write("package.wxs", encoding="utf-8", xml_declaration=True)
    run("dotnet", "tool", "install", "--tool-path", "tools-wix", "wix", "--version", "4.0.6")
    run("tools-wix/wix.exe", "build", "package.wxs", "-arch", "x64", "-pdbtype", "none",
        "-o", out / (name + ".msi"))


def deb(root):
    package = Path("debian")
    (package / "DEBIAN").mkdir(parents=True)
    arch = "arm64" if rid.endswith("arm64") else "amd64"
    (package / "DEBIAN/control").write_text(f"""Package: modelyx
Version: {version}
Architecture: {arch}
Maintainer: Modelyx Contributors <noreply@github.com>
Section: devel
Priority: optional
Depends: libc6, libgcc-s1, libstdc++6, libfontconfig1, libx11-6, libice6, libsm6, libxrandr2, libxext6, libxrender1, libxcursor1, libxi6, libxfixes3, libicu76 | libicu74 | libicu72 | libicu70 | libicu67 | libicu-dev
Description: Modelyx visual data modeling workbench
""")
    shutil.copytree(root, package / "opt/modelyx")
    launcher = package / "usr/bin/modelyx"
    launcher.parent.mkdir(parents=True)
    launcher.write_text('#!/bin/sh\nexec /opt/modelyx/Modelyx "$@"\n')
    launcher.chmod(0o755)
    desktop = package / "usr/share/applications/modelyx.desktop"
    desktop.parent.mkdir(parents=True)
    icon = package / "usr/share/pixmaps/modelyx.png"
    icon.parent.mkdir(parents=True)
    shutil.copyfile("src/Modeling.Workbench/Assets/modelyx.png", icon)
    desktop.write_text("[Desktop Entry]\nType=Application\nName=Modelyx\nExec=/opt/modelyx/Modelyx\nIcon=modelyx\nCategories=Development;\nTerminal=false\n")
    run("dpkg-deb", "--root-owner-group", "-Zgzip", "--build", package, out / (name + ".deb"))


if browser:
    root = next(p.parent for p in base.rglob("index.html") if (p.parent / "_framework/dotnet.js").exists())
    if not list(root.rglob("*.wasm")):
        raise ValueError("Missing WASM")
else:
    root = base
    exe = root / ("Modelyx.exe" if rid.startswith("win") else "Modelyx")
    if not exe.is_file():
        raise ValueError("Missing executable")
    if not rid.startswith("win"):
        exe.chmod(0o755)
notices(root)
if rid == "win-x64":
    msi(root)
if rid.startswith("linux"):
    deb(root)
mac = rid.startswith("osx")
with zipfile.ZipFile(out / (name + ".zip"), "w", zipfile.ZIP_DEFLATED) as z:
    if mac:
        z.writestr("Modelyx.app/Contents/Info.plist", plistlib.dumps(dict(
            CFBundleName="Modelyx", CFBundleExecutable="Modelyx", CFBundleIdentifier="com.atomui.community.modelyx",
            CFBundleVersion=version, CFBundleShortVersionString=version, CFBundlePackageType="APPL", NSHighResolutionCapable=True)))
    for file in sorted(root.rglob("*")):
        if file.is_file():
            z.write(file, ("Modelyx.app/Contents/MacOS/" if mac else "") + file.relative_to(root).as_posix())
with zipfile.ZipFile(out / (name + ".zip")) as z:
    if z.testzip() is not None:
        raise ValueError("Bad ZIP")
