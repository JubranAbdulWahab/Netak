@echo off
title Netak Builder - Eng. Jubran AbdulWahab
echo ========================================================
echo   Netak Desktop - Automated Tests and EXE Builder
echo   Developer: Eng. Jubran AbdulWahab
echo ========================================================
echo.

echo [1/2] Running Automated Tests...
dotnet test Netak.Tests\Netak.Tests.csproj -c Release
if %ERRORLEVEL% NEQ 0 (
    echo [ERROR] Tests failed! Build stopped.
    pause
    exit /b 1
)

echo.
echo [2/2] Building standalone Netak.exe...
dotnet publish Netak.Desktop\Netak.Desktop.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:EnableCompressionInSingleFile=true -o Release_EXE

if %ERRORLEVEL% NEQ 0 (
    echo [ERROR] Build failed. Make sure .NET 8 SDK is installed.
    pause
    exit /b 1
)

echo.
echo ========================================================
echo   SUCCESS! Your app is ready at: Release_EXE\Netak.exe
echo ========================================================
pause
