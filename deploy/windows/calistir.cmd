@echo off
rem Ayni adli .ps1 betigini yonetici olarak calistirir; cift tiklanabilir.
rem paketle.sh bu dosyayi kur.cmd, guncelle.cmd, kaldir.cmd ve bulut-kur.cmd adlariyla pakete koyar.
rem Secenekler aynen gecer, ornegin:  kur.cmd -Sadece servis
setlocal
if not exist "%~dpn0.ps1" (
  echo %~n0.ps1 bulunamadi. Zip dosyasini once "Tumunu ayikla" ile bir klasore cikarin.
  pause
  exit /b 1
)
fltmc >nul 2>&1
if errorlevel 1 (
  if "%~1"=="" (
    powershell -NoProfile -Command "Start-Process -FilePath '%~f0' -Verb RunAs"
  ) else (
    powershell -NoProfile -Command "Start-Process -FilePath '%~f0' -ArgumentList '%*' -Verb RunAs"
  )
  exit /b
)
powershell -NoProfile -ExecutionPolicy Bypass -File "%~dpn0.ps1" %*
set RC=%ERRORLEVEL%
echo.
pause
exit /b %RC%
