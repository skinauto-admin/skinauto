#!/usr/bin/env bash
# Build a Velopack release of the SkinAuto client (installer + update package) for a platform.
#
# Publishes the Shell self-contained (embedded SPA) for the platform's runtime, then runs `vpk pack` to produce
# the installer/portable + *-full.nupkg + releases.<platform>.json. Local build helper; CI's release workflow runs
# the same steps and uploads the result to GitHub Releases.
#
# NOTE: Velopack packs for the OS it runs on — build win on Windows, linux on Linux, osx on macOS (you can't
# cross-pack a Linux/macOS bundle from Windows). All projects target plain net10.0 (Windows-only bits are
# runtime-guarded), so the RID (-r) is what selects the target OS, not the TFM.
#
# Usage: ./publish.sh --version 1.0.6 [--platform win|linux|osx] [--runtime RID] [--pack-id SkinAuto]
#                     [--icon FILE.ico] [--splash-image FILE.png|gif]
set -euo pipefail

VERSION=""
PLATFORM="win"
RUNTIME=""
# The update identity: changing it orphans every installed copy.
PACK_ID="SkinAuto"
ICON=""
SPLASH=""

while [[ $# -gt 0 ]]; do
  case "$1" in
    --version) VERSION="$2"; shift 2 ;;
    --platform) PLATFORM="$2"; shift 2 ;;
    --runtime) RUNTIME="$2"; shift 2 ;;
    --pack-id) PACK_ID="$2"; shift 2 ;;
    --icon) ICON="$2"; shift 2 ;;
    --splash-image) SPLASH="$2"; shift 2 ;;
    *) echo "Unknown argument: $1" >&2; exit 2 ;;
  esac
done

[[ -n "$VERSION" ]] || { echo "--version is required" >&2; exit 2; }

# Derive per-platform defaults: RID, the packed executable name, and the vpk channel (→ releases.<channel>.json).
case "$PLATFORM" in
  win)   [[ -n "$RUNTIME" ]] || RUNTIME="win-x64";   MAIN_EXE="SkinAuto.Client.Shell.exe" ;;
  linux) [[ -n "$RUNTIME" ]] || RUNTIME="linux-x64"; MAIN_EXE="SkinAuto.Client.Shell" ;;
  osx)   [[ -n "$RUNTIME" ]] || RUNTIME="osx-arm64"; MAIN_EXE="SkinAuto.Client.Shell" ;;
  *) echo "Unknown platform: $PLATFORM (expected win|linux|osx)" >&2; exit 2 ;;
esac

CLIENT_ROOT="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
SHELL_DIR="$CLIENT_ROOT/src/SkinAuto.Client.Shell"
SHELL_PROJ="$SHELL_DIR/SkinAuto.Client.Shell.csproj"
PUBLISH_DIR="$CLIENT_ROOT/artifacts/publish"
RELEASE_DIR="$CLIENT_ROOT/artifacts/releases"

case "$PLATFORM" in
  win)
    [[ -n "$ICON" ]]   || ICON="$SHELL_DIR/icon.ico"
    [[ -n "$SPLASH" ]] || SPLASH="$SHELL_DIR/splash.png"
    ;;
  linux)
    [[ -n "$ICON" ]] || ICON="$SHELL_DIR/icon.png"
    ;;
  osx)
    [[ -n "$ICON" ]] || ICON="$SHELL_DIR/icon.icns"
    ;;
esac

echo "Publishing $VERSION ($PLATFORM / $RUNTIME, self-contained, embedded SPA, ReadyToRun)..."
rm -rf "$PUBLISH_DIR"
# ContinuousIntegrationBuild + PathMap keep the build machine's paths out of the binaries and symbols.
dotnet publish "$SHELL_PROJ" -c Release -r "$RUNTIME" --self-contained \
  -p:EmbedFrontend=true -p:Version="$VERSION" -p:ContinuousIntegrationBuild=true \
  -p:PathMap="$CLIENT_ROOT=/_/" -o "$PUBLISH_DIR"

if ! command -v vpk >/dev/null 2>&1; then
  echo "Installing vpk global tool..."
  dotnet tool install -g vpk
  export PATH="$PATH:$HOME/.dotnet/tools"
fi

echo "Packing Velopack release $VERSION (channel $PLATFORM)..."
PACK_ARGS=(pack --packId "$PACK_ID" --packTitle "SkinAuto" --packAuthors "SkinAuto contributors" --packVersion "$VERSION"
  --packDir "$PUBLISH_DIR" --mainExe "$MAIN_EXE" --channel "$PLATFORM" -o "$RELEASE_DIR")
if [[ -n "$ICON" ]]; then
  if [[ -f "$ICON" ]]; then PACK_ARGS+=(--icon "$ICON"); else echo "Icon not found, skipping: $ICON" >&2; fi
fi
if [[ -n "$SPLASH" ]]; then
  # The brand green (--color-primary), not Velopack's bright default.
  if [[ -f "$SPLASH" ]]; then PACK_ARGS+=(--splashImage "$SPLASH" --splashProgressColor "#1e7a50"); else echo "Splash not found, skipping: $SPLASH" >&2; fi
fi
vpk "${PACK_ARGS[@]}"

echo "Done. Release assets in $RELEASE_DIR (installer, *-full/delta.nupkg, releases.$PLATFORM.json; release.yml drops the portable zip and RELEASES)."
