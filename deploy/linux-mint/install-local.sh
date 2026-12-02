#!/usr/bin/env bash
set -euo pipefail

SCRIPT_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
PROJECT_ROOT="$(cd "$SCRIPT_DIR/../.." && pwd)"
# Inside bin/ so the project's default globs never pick the published files up.
PUBLISH_DIR="$PROJECT_ROOT/bin/deploy-publish"

ENABLE_SERVICE="ask"
DO_PUBLISH="yes"
PUBLISH_CONFIGURATION="Release"
PUBLISH_RUNTIME="linux-x64"

print_help() {
  cat <<HELP
Usage: $0 [options]

Options:
  --enable-service           Enable and start user service after install
  --no-service               Do not enable service (default asks interactively)
  --publish                  Run dotnet publish before install (default)
  --no-publish               Skip publish and use existing publish folder ($PUBLISH_DIR)
  --configuration=<VALUE>    Publish configuration (default: Release)
  --runtime=<RID>            Publish runtime RID (default: linux-x64)
  -h, --help                 Show this help message

Examples:
  $0
  $0 --no-service
  $0 --configuration=Debug --runtime=linux-x64
  $0 --no-publish --enable-service
HELP
}

for arg in "$@"; do
  case "$arg" in
    -h|--help)
      print_help
      exit 0
      ;;
    --enable-service)
      ENABLE_SERVICE="yes"
      ;;
    --no-service)
      ENABLE_SERVICE="no"
      ;;
    --no-publish)
      DO_PUBLISH="no"
      ;;
    --publish)
      DO_PUBLISH="yes"
      ;;
    --configuration=*)
      PUBLISH_CONFIGURATION="${arg#*=}"
      ;;
    --runtime=*)
      PUBLISH_RUNTIME="${arg#*=}"
      ;;
    *)
      echo "Unknown option: $arg"
      echo
      print_help
      exit 1
      ;;
  esac
done

APP_DIR="$HOME/.local/opt/tinymetropolis/publish"
SYSTEMD_USER_DIR="$HOME/.config/systemd/user"
APPLICATIONS_DIR="$HOME/.local/share/applications"
UI_PROJECT="$PROJECT_ROOT/TinyMetropolis.csproj"
EXECUTABLE="TinyMetropolis"
ICON_SOURCE="$PROJECT_ROOT/Assets/avalonia-logo.ico"
ICON_TARGET="$APP_DIR/tinymetropolis.ico"

if [[ "$DO_PUBLISH" == "yes" ]]; then
  if ! command -v dotnet >/dev/null 2>&1; then
    echo "dotnet SDK is required to publish. Install it or run with --no-publish."
    exit 1
  fi

  echo "Publishing TinyMetropolis ($PUBLISH_CONFIGURATION, $PUBLISH_RUNTIME)..."
  rm -rf "$PUBLISH_DIR"
  dotnet publish "$UI_PROJECT" -c "$PUBLISH_CONFIGURATION" -r "$PUBLISH_RUNTIME" --self-contained true -o "$PUBLISH_DIR"
fi

if [[ ! -f "$PUBLISH_DIR/$EXECUTABLE" ]]; then
  echo "Missing publish output at: $PUBLISH_DIR"
  echo "Run this installer without --no-publish, or publish manually first."
  exit 1
fi

# Stop a running service first so its files can be replaced.
systemctl --user stop tinymetropolis.service >/dev/null 2>&1 || true

mkdir -p "$APP_DIR" "$SYSTEMD_USER_DIR" "$APPLICATIONS_DIR"

# Replace the previous install completely (saves live in ~/TinyMetropolis/Saves, not here).
rm -rf "${APP_DIR:?}/"*
cp -a "$PUBLISH_DIR/." "$APP_DIR/"
chmod +x "$APP_DIR/$EXECUTABLE"
find "$APP_DIR" -maxdepth 1 -type f -name '*.so' -exec chmod +x {} \;

if [[ -f "$ICON_SOURCE" ]]; then
  cp -f "$ICON_SOURCE" "$ICON_TARGET"
fi

install -m 0644 "$SCRIPT_DIR/tinymetropolis-user.service" "$SYSTEMD_USER_DIR/tinymetropolis.service"

cat > "$APPLICATIONS_DIR/tinymetropolis.desktop" <<DESKTOP
[Desktop Entry]
Type=Application
Version=1.0
Name=TinyMetropolis
Comment=Build and grow your own tiny city
Exec=env LD_LIBRARY_PATH=$APP_DIR $APP_DIR/$EXECUTABLE
Path=$APP_DIR
Icon=$ICON_TARGET
Terminal=false
Categories=Game;Simulation;
StartupNotify=true
DESKTOP
chmod 0644 "$APPLICATIONS_DIR/tinymetropolis.desktop"

if [[ "$ENABLE_SERVICE" == "ask" ]]; then
  read -r -p "Enable auto-start service (systemd --user)? [y/N]: " REPLY
  if [[ "$REPLY" =~ ^[Yy]$ ]]; then
    ENABLE_SERVICE="yes"
  else
    ENABLE_SERVICE="no"
  fi
fi

systemctl --user daemon-reload
if [[ "$ENABLE_SERVICE" == "yes" ]]; then
  systemctl --user enable --now tinymetropolis.service
  echo "Systemd user service: tinymetropolis.service (enabled and started)"
else
  echo "Systemd user service: tinymetropolis.service (installed, not enabled)"
fi

echo "TinyMetropolis installed to: $APP_DIR"
echo "Desktop launcher: $APPLICATIONS_DIR/tinymetropolis.desktop"

if [[ "$DO_PUBLISH" == "yes" ]]; then
  rm -rf "$PUBLISH_DIR"
  echo "Cleaned up publish folder: $PUBLISH_DIR"
fi
