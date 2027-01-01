"""Build a Reloaded-II feed package from the release ZIP on Linux."""
import ctypes
from ctypes.util import find_library
import json
from pathlib import Path
import subprocess
import tempfile
from xml.etree import ElementTree as ET
from zipfile import ZipFile

root = Path(__file__).resolve().parent
config = json.loads((root / "src/ModConfig.json").read_text())
mod_id, version = config["ModId"], config["ModVersion"]
archive = root / "releases" / f"RabbitPlus-v{version}.zip"
out = root / "dist" / "nuget"
out.mkdir(parents=True, exist_ok=True)
xxh = ctypes.CDLL(find_library("xxhash") or "libxxhash.so.0").XXH64
xxh.argtypes = [ctypes.c_char_p, ctypes.c_size_t, ctypes.c_uint64]
xxh.restype = ctypes.c_uint64

with tempfile.TemporaryDirectory() as temp, ZipFile(archive) as source:
    folder = Path(temp)
    payload = folder / "mod"
    payload.mkdir()
    hashes = []
    for entry in source.namelist():
        if Path(entry).parent != Path(mod_id):
            raise ValueError(f"Unexpected path {entry}")
        data = source.read(entry)
        name = Path(entry).name
        (payload / name).write_bytes(data)
        hashes.append({"RelativePath": name, "Hash": xxh(data, len(data), 0)})
    if json.loads((payload / "ModConfig.json").read_text()) != config:
        raise ValueError("Build the release ZIP first")
    update = dict(ExtraData=None, Type=0, Version=version, Hashes=dict(Files=hashes),
                  IgnoreRegexes=[r".*\.json", r".*\.nuspec", r"Sewer56\.Update\.ReleaseMetadata\.json"],
                  IncludeRegexes=[r"ModConfig\.json", r"\.deps\.json", r"\.runtimeconfig\.json"],
                  DeltaData=None)
    (payload / "Sewer56.Update.Metadata.json").write_text(json.dumps(update))
    package = ET.Element("package", xmlns="http://schemas.microsoft.com/packaging/2013/05/nuspec.xsd")
    meta = ET.SubElement(package, "metadata")
    for key, value in dict(id=mod_id, version=version, title=config["ModName"],
                           authors=config["ModAuthor"], requireLicenseAcceptance="false",
                           readme="README.md", projectUrl=config["ProjectUrl"],
                           description=config["ModDescription"], tags=" ".join(config["SupportedAppId"])).items():
        ET.SubElement(meta, key).text = value
    deps = ET.SubElement(meta, "dependencies")
    for dependency in config["ModDependencies"]:
        ET.SubElement(deps, "dependency", id=dependency)
    files = ET.SubElement(package, "files")
    ET.SubElement(files, "file", src="mod/*", target="contentFiles/any/Sewer56.Update")
    readme = (payload / "README.md").read_text(encoding="utf-8")
    listing = readme[readme.index("\n# Features\n") + 1:]
    (folder / "README.md").write_text(listing, encoding="utf-8")
    ET.SubElement(files, "file", src="README.md", target="README.md")
    spec = folder / f"{mod_id}.nuspec"
    ET.ElementTree(package).write(spec, encoding="utf-8", xml_declaration=True)
    subprocess.run(["dotnet", "pack", str(root / "src/RabbitSteel.ShopReroll.csproj"),
                    "-c", "Release", "--no-build", "-o", str(out), f"-p:NuspecFile={spec}",
                    f"-p:NuspecBasePath={folder}", "-p:NoPackageAnalysis=true"], check=True)
    with ZipFile(out / f"{mod_id}.{version}.nupkg") as package_zip:
        for item in payload.iterdir():
            if package_zip.read("contentFiles/any/Sewer56.Update/" + item.name) != item.read_bytes():
                raise ValueError(item.name)
