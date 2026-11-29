#!/bin/sh
# Startet StalkerUI.Desktop (Standardprojekt); weitere Argumente gehen an die App.
exec dotnet run --project "$(dirname "$0")/src/StalkerUI.Desktop" -- "$@"
