@echo off
setlocal

set "REPO_ROOT=%~dp0.."
set "PUBLISH_DIR=%REPO_ROOT%\artifacts\publish\win-x64"
set "OUTPUT_DIR=%REPO_ROOT%\artifacts\installer"
set "MSI_PATH=%OUTPUT_DIR%\LaboratoryManagement-Setup-x64.msi"
set "PROJECT_PATH=%REPO_ROOT%\src\LaboratoryManagement.Desktop\LaboratoryManagement.Desktop.csproj"

if not exist "%OUTPUT_DIR%" mkdir "%OUTPUT_DIR%"

dotnet publish "%PROJECT_PATH%" -c Release -r win-x64 --self-contained true -p:PublishSingleFile=false -o "%PUBLISH_DIR%"
if errorlevel 1 exit /b %ERRORLEVEL%

pushd "%~dp0"
dotnet tool restore
if errorlevel 1 (
    popd
    exit /b %ERRORLEVEL%
)

dotnet wix build Package.wxs -arch x64 -d "PublishDir=%PUBLISH_DIR%" -o "%MSI_PATH%"
if errorlevel 1 (
    popd
    exit /b %ERRORLEVEL%
)
popd

echo Installer created: %MSI_PATH%
