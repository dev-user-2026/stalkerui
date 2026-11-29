@echo off
rem Startet StalkerUI.Desktop (Standardprojekt); weitere Argumente werden an die App weitergegeben.
dotnet run --project "%~dp0src\StalkerUI.Desktop" -- %*
