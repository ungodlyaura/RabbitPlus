import json
from pathlib import Path
from zipfile import ZIP_DEFLATED, ZipFile

root = Path(__file__).resolve().parent
output = root / "src" / "bin" / "Release" / "net8.0-windows"
config = output / "ModConfig.json"
if not config.is_file() or not (output / "RabbitPlus.dll").is_file():
    raise SystemExit("Build the Release configuration before packaging")

destination = root / "releases" / f'RabbitPlus-v{json.loads(config.read_text())["ModVersion"]}.zip'
destination.parent.mkdir(parents=True, exist_ok=True)
with ZipFile(destination, "w", ZIP_DEFLATED) as archive:
    for name in (
        "ModConfig.json",
        "RabbitPlus.dll",
        "RabbitPlus.deps.json",
        "Reloaded.Hooks.Definitions.dll",
        "RNSReloaded.Interfaces.dll",
    ):
        archive.write(output / name, f"rabbitsteel.plus/{name}")
    archive.write(root / "README.md", "rabbitsteel.plus/README.md")
    archive.write(root / "DPS_AUDIT.md", "rabbitsteel.plus/DPS_AUDIT.md")
    for name in ("discord_bridge.py", "install-discord.sh"):
        archive.write(root / "linux" / name, f"rabbitsteel.plus/{name}")
print(destination)
