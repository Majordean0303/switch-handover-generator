#!/bin/bash
set -euo pipefail

APP_NAME="Switch Handover Generator"
APP_ID="switchhandover"

main() {
    local install_dir="$HOME/.local/share/switch-handover-generator"
    local bin_link="$HOME/.local/bin/$APP_ID"
    local desktop_file="$HOME/.local/share/applications/$APP_ID.desktop"
    local icon_theme_dir="$HOME/.local/share/icons/hicolor"

    rm -f "$bin_link"
    rm -f "$desktop_file"
    # 256x256 held the icon up to 2.2.1
    rm -f "$icon_theme_dir/512x512/apps/$APP_ID.png" "$icon_theme_dir/256x256/apps/$APP_ID.png"
    if [ -d "$icon_theme_dir" ]; then
        touch "$icon_theme_dir"
        if [ -f "$icon_theme_dir/icon-theme.cache" ] && command -v gtk-update-icon-cache >/dev/null 2>&1; then
            gtk-update-icon-cache -q -f -t "$icon_theme_dir" >/dev/null 2>&1 || true
        fi
    fi
    rm -rf "$install_dir"

    local desktop_dir
    desktop_dir="$(dirname "$desktop_file")"
    if [ -d "$desktop_dir" ] && command -v update-desktop-database >/dev/null 2>&1; then
        update-desktop-database "$desktop_dir" >/dev/null 2>&1 || true
    fi

    local config_dir="${XDG_CONFIG_HOME:-$HOME/.config}/SwitchHandover"
    local data_dir="${XDG_DATA_HOME:-$HOME/.local/share}/SwitchHandover"

    echo "$APP_NAME has been uninstalled."
    echo "Your saved data and settings were left untouched in:"
    echo "  $config_dir"
    echo "  $data_dir"
}

main "$@"
