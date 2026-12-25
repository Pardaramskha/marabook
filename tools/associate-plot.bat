@echo off
rem Associates the .plot extension with Marabook for the current user
rem (no admin rights required). Reversible with dissociate-plot.bat.
setlocal
for %%I in ("%~dp0..") do set ROOT=%%~fI

reg add "HKCU\Software\Classes\.plot" /ve /d "Marabook.Project" /f >nul
reg add "HKCU\Software\Classes\Marabook.Project" /ve /d "Projet Marabook" /f >nul
reg add "HKCU\Software\Classes\Marabook.Project\DefaultIcon" /ve /d "%ROOT%\assets\plot.ico,0" /f >nul
reg add "HKCU\Software\Classes\Marabook.Project\shell\open\command" /ve /d "\"%ROOT%\Marabook.exe\" \"%%1\"" /f >nul

rem Review files (.beta) open the review mode; they carry their own icon (25/12).
reg add "HKCU\Software\Classes\.beta" /ve /d "Marabook.Review" /f >nul
reg add "HKCU\Software\Classes\Marabook.Review" /ve /d "Relecture Marabook" /f >nul
reg add "HKCU\Software\Classes\Marabook.Review\DefaultIcon" /ve /d "%ROOT%\assets\beta.ico,0" /f >nul
reg add "HKCU\Software\Classes\Marabook.Review\shell\open\command" /ve /d "\"%ROOT%\Marabook.exe\" \"%%1\"" /f >nul
rem The other Marabook file types get a name and an icon only (25/12): they are
rem imported from inside the application. Marabook sets the same keys at launch.
call :icon .loupe Marabook.Loupe "Fiche de relecture Marabook" loupe
call :icon .marag Marabook.Gabarit "Gabarit de page Marabook" marag
call :icon .mdlc Marabook.Module "Module Marabook" mdlc
call :icon .tea Marabook.MindMap "Carte Mental-o" tea

rem Refreshes the Explorer icon cache (the .plot icon is assets\plot.ico,
rem built from assets\plot-file.png by tools\make-icon.ps1).
ie4uinit.exe -show 2>nul

echo Association .plot enregistree : double-clic ouvrira Marabook.
goto :eof

:icon
reg add "HKCU\Software\Classes\%1" /ve /d "%2" /f >nul
reg add "HKCU\Software\Classes\%2" /ve /d %3 /f >nul
reg add "HKCU\Software\Classes\%2\DefaultIcon" /ve /d "%ROOT%\assets\%4.ico,0" /f >nul
goto :eof
