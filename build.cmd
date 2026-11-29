@echo off
REM Lance build.ps1 sans dependre de la strategie d execution de la machine.
REM Bypass ne vaut que pour ce processus : aucun reglage du systeme n est modifie.
powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0build.ps1" %*
