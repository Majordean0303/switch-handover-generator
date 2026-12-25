#!/bin/bash
set -euo pipefail

APP_NAME="Switch Handover Generator"
APP_ID="switchhandover"
BINARY_NAME="SwitchHandover.Desktop"
INSTALL_DIR="$HOME/.local/share/switch-handover-generator"
BIN_DIR="$HOME/.local/bin"
DESKTOP_DIR="$HOME/.local/share/applications"
ICON_THEME_DIR="$HOME/.local/share/icons/hicolor"
ICON_DIR="$ICON_THEME_DIR/512x512/apps"

BIN_LINK="$BIN_DIR/$APP_ID"
DESKTOP_FILE="$DESKTOP_DIR/$APP_ID.desktop"
ICON_FILE="$ICON_DIR/$APP_ID.png"
# Versions up to 2.2.1 put the 512 px icon here
OLD_ICON_FILE="$ICON_THEME_DIR/256x256/apps/$APP_ID.png"

SCRIPT_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"

if [ ! -f "$SCRIPT_DIR/$BINARY_NAME" ]; then
    echo "Error: '$BINARY_NAME' was not found in '$SCRIPT_DIR'." >&2
    exit 1
fi

echo "=========================================================="
echo " Installing $APP_NAME..."
echo "=========================================================="

mkdir -p "$INSTALL_DIR" "$BIN_DIR" "$DESKTOP_DIR" "$ICON_DIR"

# -ef also recognises the installed copy when it is reached through a link
if ! [ "$SCRIPT_DIR" -ef "$INSTALL_DIR" ]; then
    # The old copy goes only when the new one is complete, so a full disk cannot leave the user without the app
    NEW_DIR="$INSTALL_DIR.new"
    trap 'rm -rf "$NEW_DIR"' EXIT
    rm -rf "$NEW_DIR"
    mkdir -p "$NEW_DIR"
    cp -a "$SCRIPT_DIR/." "$NEW_DIR/"
    OLD_DIR="$(mktemp -d "$INSTALL_DIR.old.XXXXXX")"
    mv "$INSTALL_DIR" "$OLD_DIR/app"
    if ! mv "$NEW_DIR" "$INSTALL_DIR"; then
        mv "$OLD_DIR/app" "$INSTALL_DIR"
        exit 1
    fi
    rm -rf "$OLD_DIR" || true
fi

chmod 0755 "$INSTALL_DIR/$BINARY_NAME"
for script in install.sh uninstall.sh; do
    if [ -f "$INSTALL_DIR/$script" ]; then
        chmod 0755 "$INSTALL_DIR/$script"
    fi
done

ln -sf "$INSTALL_DIR/$BINARY_NAME" "$BIN_LINK"

if [ -f "$INSTALL_DIR/app.png" ]; then
    cp -f "$INSTALL_DIR/app.png" "$ICON_FILE"
    chmod 0644 "$ICON_FILE"
    rm -f "$OLD_ICON_FILE"
    # A running desktop looks for new icons only when the theme folder itself has changed,
    # and an icon cache left by another program would still hide ours
    touch "$ICON_THEME_DIR"
    if [ -f "$ICON_THEME_DIR/icon-theme.cache" ] && command -v gtk-update-icon-cache >/dev/null 2>&1; then
        gtk-update-icon-cache -q -f -t "$ICON_THEME_DIR" >/dev/null 2>&1 || true
    fi
fi

ESCAPED_EXEC="$(printf '%s' "$BIN_LINK" | sed 's/[\\"$`]/\\&/g')"

cat <<EOF > "$DESKTOP_FILE"
[Desktop Entry]
Name=$APP_NAME
Comment=Cisco Switch Handover Workbook & Network Topology Generator
Exec="$ESCAPED_EXEC"
Icon=$APP_ID
Terminal=false
Type=Application
Categories=Network;System;Utility;
StartupNotify=true
StartupWMClass=$BINARY_NAME
EOF

chmod 0644 "$DESKTOP_FILE"

if command -v update-desktop-database >/dev/null 2>&1; then
    update-desktop-database "$DESKTOP_DIR" >/dev/null 2>&1 || true
fi

echo ""
echo "Installation complete!"
echo "Installed to: $INSTALL_DIR"

case ":$PATH:" in
    *":$BIN_DIR:"*|*":$BIN_DIR/:"*)
        echo "Start $APP_NAME by running '$APP_ID' or from your applications menu."
        ;;
    *)
        echo "Launch $APP_NAME from your applications menu or run:"
        echo "  \"$BIN_LINK\""
        echo ""
        echo "Note: $BIN_DIR is not in your PATH."
        echo "Add it to your shell profile (for example ~/.bashrc or ~/.zshrc):"
        echo "  export PATH=\"\$HOME/.local/bin:\$PATH\""
        ;;
esac
