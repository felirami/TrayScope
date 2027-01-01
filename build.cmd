@echo off
setlocal
rem Windows PowerShell must use its own inbox modules when called from PowerShell 7.
set "PSModulePath=%SystemRoot%\System32\WindowsPowerShell\v1.0\Modules"
"%SystemRoot%\System32\WindowsPowerShell\v1.0\powershell.exe" -NoProfile -File "%~dp0build.ps1" %*
exit /b %errorlevel%
