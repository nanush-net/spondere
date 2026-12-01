#!/usr/bin/env sh
# Spondere install script for Linux and macOS.
# Downloads the matching archive from a GitHub release and extracts it to ~/.spondere/bin.
# Adds the client and server binaries to PATH.
#
# Usage:
#   curl -fsSL https://raw.githubusercontent.com/<org>/<repo>/main/Tooling/deployment/install.sh | sh
#
# Environment variables:
#   SPONDERE_REPO    - GitHub repo path (default: nanush-net/spondere-private)
#   SPONDERE_VERSION - Release tag to download (default: latest)
#   SPONDERE_LOCAL   - Path to a local dist/ directory to install from instead of GitHub

set -eu

REPO="${SPONDERE_REPO:-nanush-net/spondere}"
CLIENT_INSTALL_DIR="$HOME/.spondere/bin"
SERVER_INSTALL_DIR="$HOME/.spondere-server/bin"
SHELL_NAME="$(basename "$SHELL")"
LOCAL_DIST="${SPONDERE_LOCAL:-}"

# --- Detect platform ---
OS="$(uname -s)"
ARCH="$(uname -m)"

case "$OS" in
  Linux)
    case "$ARCH" in
      x86_64) RID="linux-x64" ;;
      aarch64|arm64) RID="linux-arm64" ;;
      *) echo "Unsupported architecture: $ARCH"; exit 1 ;;
    esac
    ;;
  Darwin)
    case "$ARCH" in
      arm64) RID="osx-arm64" ;;
      x86_64) RID="osx-x64" ;;
      *) echo "Unsupported architecture: $ARCH"; exit 1 ;;
    esac
    ;;
  *) echo "Unsupported OS: $OS"; exit 1 ;;
esac

if [ "$RID" = "linux-arm64" ]; then
  echo "Linux ARM64 builds are not available for this release."
  exit 1
fi

echo "=== Spondere installer ==="
echo "Platform: $RID"
echo "Client install: $CLIENT_INSTALL_DIR"
echo "Server install: $SERVER_INSTALL_DIR"
echo ""

ARCHIVE_NAME="spondere-$RID.tar.gz"
TMP_DIR=$(mktemp -d)
trap 'rm -rf "$TMP_DIR"' EXIT

if [ -n "$LOCAL_DIST" ]; then
  # --- Local mode: copy from a local dist/ directory ---
  ARCHIVE_PATH="$LOCAL_DIST/$ARCHIVE_NAME"
  if [ ! -f "$ARCHIVE_PATH" ]; then
    echo "Archive not found: $ARCHIVE_PATH"
    exit 1
  fi
  echo "Source: $ARCHIVE_PATH (local)"
  cp "$ARCHIVE_PATH" "$TMP_DIR/$ARCHIVE_NAME"
else
  # --- Remote mode: download from GitHub releases ---
  if [ -n "${SPONDERE_VERSION:-}" ]; then
    VERSION="$SPONDERE_VERSION"
  else
    # Query the GitHub API for the latest release tag.
    VERSION=$(curl -fsSL "https://api.github.com/repos/$REPO/releases/latest" \
      | grep '"tag_name"' \
      | head -1 \
      | sed -e 's/.*"tag_name": *"\([^"]*\)".*/\1/')
    if [ -z "$VERSION" ]; then
      echo "Could not determine the latest release version."
      echo "Set SPONDERE_VERSION manually: SPONDERE_VERSION=0.1.0 sh install.sh"
      exit 1
    fi
  fi

  DOWNLOAD_URL="https://github.com/$REPO/releases/download/$VERSION/$ARCHIVE_NAME"
  echo "Version: $VERSION"
  echo "Download: $DOWNLOAD_URL"
  echo ""
  echo "Downloading..."
  curl -fsSL -o "$TMP_DIR/$ARCHIVE_NAME" "$DOWNLOAD_URL"
fi

# --- Extract ---
mkdir -p "$CLIENT_INSTALL_DIR" "$SERVER_INSTALL_DIR"
echo "Extracting..."
tar -xzf "$TMP_DIR/$ARCHIVE_NAME" -C "$TMP_DIR"

# The archive contains a top-level folder {RID}/ with client/ and server/ subfolders.
ARCHIVE_ROOT="$TMP_DIR/$RID"

if [ ! -d "$ARCHIVE_ROOT" ]; then
  echo "Archive structure is unexpected. Expected top-level folder: $RID"
  exit 1
fi

# Copy subfolders into their respective install dirs.
cp -r "$ARCHIVE_ROOT/client" "$CLIENT_INSTALL_DIR/"
cp -r "$ARCHIVE_ROOT/server" "$SERVER_INSTALL_DIR/"

# --- Add to PATH ---
CLIENT_PATH="$CLIENT_INSTALL_DIR/client"
SERVER_PATH="$SERVER_INSTALL_DIR/server"

add_to_path() {
  rc_file="$1"
  marker="# Spondere bin paths"

  if [ -f "$rc_file" ] && grep -q "$marker" "$rc_file" 2>/dev/null; then
    return
  fi

  printf '\n%s\nexport PATH="%s:$PATH"\nexport PATH="%s:$PATH"\n' \
    "$marker" "$CLIENT_PATH" "$SERVER_PATH" >> "$rc_file"
  echo "Added PATH entries to $rc_file"
}

case "$SHELL_NAME" in
  bash)
    add_to_path "$HOME/.bashrc"
    ;;
  zsh)
    add_to_path "$HOME/.zshrc"
    ;;
  fish)
    fish_add_path "$CLIENT_PATH" "$SERVER_PATH" 2>/dev/null || true
    echo "Added PATH entries for fish"
    ;;
  *)
    echo "Could not detect shell config for: $SHELL_NAME"
    echo "Add these to your PATH manually:"
    echo "  $CLIENT_PATH"
    echo "  $SERVER_PATH"
    ;;
esac

echo ""
echo "=== Installation complete ==="
echo ""
echo "Next steps:"
echo "  1. Open 2 new terminals (server & client) (this is to reload PATH)."
echo "  2. Start the server:  spondere-server"
echo "  3. Start the client:  spondere-client"
echo "  4. Your browser opens to http://localhost:9191"
