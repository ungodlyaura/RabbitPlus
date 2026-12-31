#!/usr/bin/env bash
set -euo pipefail
project_dir="$(cd "$(dirname "$0")" && pwd)"
if [ ! -f "$project_dir/vendor/RNSReloaded-src/RNSReloaded.Interfaces/RNSReloaded.Interfaces.csproj" ]; then
  mkdir -p "$project_dir/vendor"
  git clone https://github.com/NotNite/RNSReloaded.git "$project_dir/vendor/RNSReloaded-src"
  git -C "$project_dir/vendor/RNSReloaded-src" checkout 4de9599d2e134a0d66ef9c3497b93cfe076256ed
fi
dotnet build "$project_dir/src/RabbitSteel.ShopReroll.csproj" -c Release --nologo
python3 "$project_dir/package.py"
