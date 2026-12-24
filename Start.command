#!/bin/bash
# Finder opens a new Terminal that may not have Homebrew on its PATH yet.
export PATH="/opt/homebrew/bin:/usr/local/bin:$PATH"
cd "$(dirname "$0")" || exit 1
if ! command -v pwsh >/dev/null 2>&1; then
    echo "Lifestone needs PowerShell 7. With Homebrew (https://brew.sh), run"
    echo "  brew install powershell"
    echo "Then reopen Start.command."
    result=1
else
    pwsh -NoLogo -NoProfile -File ./tools/start.ps1 "$@"
    result=$?
fi
if [[ $# == 0 && -t 0 ]]; then
    read -r -p "Press Return to close."
fi
exit "$result"
