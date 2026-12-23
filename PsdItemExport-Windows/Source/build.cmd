@echo off
powershell.exe -NoProfile -File "%~dp0..\..\build.ps1" -Tool PsdItemExport
