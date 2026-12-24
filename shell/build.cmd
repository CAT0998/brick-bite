@echo off
setlocal
set "CSC=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
if not exist "%CSC%" (echo csc.exe not found & exit /b 1)
pushd "%~dp0"
if not exist dist mkdir dist
"%CSC%" /nologo /target:winexe /platform:x64 /optimize+ /codepage:65001 ^
  /r:System.Windows.Forms.dll /r:System.Drawing.dll /r:System.IO.Compression.dll /r:System.IO.Compression.FileSystem.dll ^
  /out:dist\BrickBite.Shell.exe BrickBite.Shell.cs ShellRouter.cs ShellConfig.cs DualSync.cs FlowControl.cs Branding.cs FeatureRegistry.cs
if errorlevel 1 (echo Build FAILED & popd & exit /b 1)
echo Built dist\BrickBite.Shell.exe
popd
endlocal
