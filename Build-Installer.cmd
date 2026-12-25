@echo off
setlocal EnableExtensions DisableDelayedExpansion
pushd "%~dp0" || exit /b 1
if not exist "VHSStudio.csproj" goto :project
if not exist "VCS.iss" goto :project
if not exist "THIRD-PARTY-NOTICES.md" goto :project
if not exist "Prepare-Bundles.py" goto :project
if not exist "Assets\VCS.ico" goto :project
where dotnet.exe >nul 2>&1 || goto :sdk
if defined ISCC if exist "%ISCC%" goto :publish
set "ISCC="
for %%I in (ISCC.exe) do set "ISCC=%%~$PATH:I"
if defined ISCC goto :publish
for %%D in ("%ProgramFiles(x86)%" "%ProgramFiles%" "%LOCALAPPDATA%\Programs") do for %%V in (7) do if not defined ISCC if exist "%%~D\Inno Setup %%V\ISCC.exe" set "ISCC=%%~D\Inno Setup %%V\ISCC.exe"
if not defined ISCC goto :compiler

:publish
set "STAGE=obj\VCS-Installer-%RANDOM%-%RANDOM%"
mkdir "%STAGE%" || goto :fail
dotnet publish "VHSStudio.csproj" -c Release -r win-x64 --self-contained true -o "%STAGE%" -p:PublishSingleFile=false -p:PublishTrimmed=false -p:DebugType=None -p:DebugSymbols=false
if errorlevel 1 goto :fail
for %%F in ("VHS Capture Studio.exe" "VHS Capture Studio.dll" "VHS Capture Studio.deps.json" "VHS Capture Studio.runtimeconfig.json" "coreclr.dll" "PresentationFramework.dll") do if not exist "%STAGE%\%%~F" goto :missing
python -I "Prepare-Bundles.py" "%STAGE%"
if errorlevel 1 goto :fail
for %%F in ("Tools\manifest.json" "THIRD-PARTY-NOTICES.md" "Tools\Python\python.exe") do if not exist "%STAGE%\%%~F" goto :missing
"%ISCC%" "/DPublishDir=%STAGE%" "VCS.iss"
if errorlevel 1 goto :fail
rem Hash only the exact setup produced by this successful self-contained build.
powershell.exe -NoLogo -NoProfile -NonInteractive -Command "$ErrorActionPreference = 'Stop'; $v = ([xml](Get-Content -LiteralPath 'VHSStudio.csproj' -Raw)).Project.PropertyGroup.Version; $name = 'VCS-' + $v + '-win-x64-Online-Setup.exe'; $exe = Get-Item -LiteralPath (Join-Path 'bin\Installer' $name); $hash = (Get-FileHash -LiteralPath $exe.FullName -Algorithm SHA256).Hash; if ($hash.Length -ne 64) { throw 'Missing SHA-256 digest' }; [IO.File]::WriteAllText(($exe.FullName + '.sha256.txt'), ($hash + '  ' + $exe.Name + [Environment]::NewLine), [Text.Encoding]::ASCII)"
if errorlevel 1 goto :checksum
rmdir /s /q "%STAGE%"
echo Installer and SHA-256 checksum ready in "%CD%\bin\Installer"
popd
pause
exit /b 0

:checksum
echo Could not create the checksum. Do not publish the installer until its digest is verified.
goto :fail
:project
echo Extract the entire patch next to VHSStudio.csproj and the Assets folder.
goto :fail
:sdk
echo Install the .NET 11 SDK on the build PC.
goto :fail
:compiler
echo Install Inno Setup 7.1.1 or newer, or set ISCC to the full path of ISCC.exe.
goto :fail
:missing
echo Missing published file. Check the publish output above.
:fail
echo Build failed. Do not use an older installer from a previous build.
popd
pause
exit /b 1
