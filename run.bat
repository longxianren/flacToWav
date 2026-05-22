@echo off
cd /d "%~dp0"
where py >nul 2>nul
if %errorlevel%==0 (
  py -3 flac_to_wav_app.py
) else (
  python flac_to_wav_app.py
)
