@echo off
rem Construit, teste et publie RaxoShare. Mode d emploi : RaxoShare.Setup\Outils\Publier.ps1
powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0RaxoShare.Setup\Outils\Publier.ps1" %*
exit /b %errorlevel%
