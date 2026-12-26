@echo off
rem Removes the .plot association created by associate-plot.bat.
setlocal

reg delete "HKCU\Software\Classes\.plot" /f >nul 2>nul
reg delete "HKCU\Software\Classes\Marabook.Project" /f >nul 2>nul
for %%T in (.beta .loupe .marag .mdlc .tea) do reg delete "HKCU\Software\Classes\%%T" /f >nul 2>nul
for %%P in (Marabook.Review Marabook.Loupe Marabook.Gabarit Marabook.Module Marabook.MindMap) do reg delete "HKCU\Software\Classes\%%P" /f >nul 2>nul

echo Association .plot supprimee.
