#!/usr/bin/env bash
#
# Makes the key that signs the Android demo and samples apps of every release, and stores it in the repository's secrets for
# demo-publish.yml. Run once: Android installs an update only when it is signed with the same key as the installed app, so a
# new key means everyone has to uninstall first. See docs/CodeSigning.md.
#
#   scripts/android_signing_key.sh                 # key in ~/.skiaui-signing, secrets set with gh
#   scripts/android_signing_key.sh -o D:/keys      # another folder (outside the repository)
#   scripts/android_signing_key.sh --no-upload     # only make the key
#   scripts/android_signing_key.sh --upload-only   # set the secrets again from a key made before
#   scripts/android_signing_key.sh --replace       # a new key although the repository has one: installed apps can't update
#
# Needs keytool (any JDK), openssl and, for the secrets, gh signed in with access to the repository. Works in Git Bash.
#
set -euo pipefail

REPO_ROOT="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
REPO="rafalka/MauiSkiaUi"
OUT="$HOME/.skiaui-signing"
KEY_ALIAS="skiaui"
CREATE=true
UPLOAD=true
REPLACE=false

usage() { sed -n '3,14p' "${BASH_SOURCE[0]}" | sed -E 's/^# ?//'; }

fail() { echo "$*" >&2; exit 1; }

while [[ $# -gt 0 ]]; do
    case "$1" in
        -o) [[ $# -ge 2 ]] || fail "-o needs a folder."; OUT="$2"; shift 2 ;;
        -R) [[ $# -ge 2 ]] || fail "-R needs owner/repository."; REPO="$2"; shift 2 ;;
        --no-upload) UPLOAD=false; shift ;;
        --upload-only) CREATE=false; shift ;;
        --replace) REPLACE=true; shift ;;
        -h|--help) usage; exit 0 ;;
        *) usage >&2; fail "Unknown option: $1" ;;
    esac
done
[[ "$CREATE" == true || "$UPLOAD" == true ]] || fail "--no-upload and --upload-only leave nothing to do."

keystore="$OUT/skiaui-android.p12"
password_file="$OUT/skiaui-android.password.txt"

if [[ "$UPLOAD" == true ]]; then
    command -v gh >/dev/null || fail "gh not found: install GitHub CLI, or make only the key with --no-upload."
fi

if [[ "$CREATE" == true ]]; then
    command -v keytool >/dev/null || fail "keytool not found: install a JDK, or add its bin folder to PATH."
    command -v openssl >/dev/null || fail "openssl not found (Git Bash has it)."
    [[ ! -e "$keystore" && ! -e "$password_file" ]] || fail "$OUT already has a key. Keep it: apps signed with another one can't update. --upload-only sets the secrets from it."
    if [[ "$UPLOAD" == true && "$REPLACE" == false ]]; then
        secrets="$(gh secret list -R "$REPO")" || fail "Could not read the secrets of $REPO: is gh signed in (gh auth login)?"
        ! grep -q '^ANDROID_KEYSTORE_BASE64' <<< "$secrets" || fail "$REPO already has a key: apps signed with another one can't update. Use --upload-only with the saved key, or --replace if it is lost."
    fi
    umask 077
    existed=false; [[ ! -d "$OUT" ]] || existed=true
    mkdir -p "$OUT"
    case "$(cd "$OUT" && pwd)/" in
        "$REPO_ROOT"/*) [[ "$existed" == true ]] || rmdir "$OUT"; fail "$OUT is inside the repository: choose a folder outside it." ;;
    esac
    openssl rand -hex 24 | tr -d '\r\n' > "$password_file"
    # PKCS12 has one password for the store and the key. 30 years: an expired certificate can sign no more updates.
    if ! error="$(SKUI_KEY_PASSWORD="$(cat "$password_file")" keytool -genkeypair -storetype PKCS12 -keystore "$keystore" -alias "$KEY_ALIAS" \
        -storepass:env SKUI_KEY_PASSWORD -keyalg RSA -keysize 4096 -sigalg SHA256withRSA -validity 10950 \
        -dname "CN=SkiaUi, O=Rafal Kukla" 2>&1)"; then
        rm -f "$keystore" "$password_file"
        fail "keytool could not make the key: $error"
    fi
    echo "Key:      $keystore"
    echo "Password: $password_file"
fi

[[ -s "$keystore" && -s "$password_file" ]] || fail "No key in $OUT."

if [[ "$UPLOAD" == true ]]; then
    openssl base64 -A -in "$keystore" | gh secret set ANDROID_KEYSTORE_BASE64 -R "$REPO"
    gh secret set ANDROID_KEYSTORE_PASSWORD -R "$REPO" < "$password_file"
    gh secret set ANDROID_KEY_PASSWORD -R "$REPO" < "$password_file"
    printf '%s' "$KEY_ALIAS" | gh secret set ANDROID_KEY_ALIAS -R "$REPO"
fi

echo
echo "Back up both files (a password manager, for example): GitHub never shows a secret again, and a lost key can't be replaced."
