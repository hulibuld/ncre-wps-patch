@echo off
set CSC=C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe
if not exist "%CSC%" set CSC=C:\Windows\Microsoft.NET\Framework\v4.0.30319\csc.exe
if not exist "dnlib.dll" (
    echo [ERROR] Please place dnlib.dll ^(net45^) in the same folder as build.bat
    exit /b 1
)
"%CSC%" /nologo /optimize+ /codepage:65001 /utf8output /target:winexe /win32manifest:app.manifest ^
  /r:dnlib.dll ^
  /r:System.Windows.Forms.dll ^
  /r:System.Drawing.dll ^
  /r:System.Xml.Linq.dll ^
  /r:System.Xml.dll ^
  /resource:dnlib.dll,dnlib.dll ^
  /out:NcreToolbox.exe ^
  Program.cs PatchEngine.cs NrbfExtractor.cs BaseOpExecutor.cs AnswerFiller.cs MainForm.cs
if %ERRORLEVEL%==0 (
    echo [OK] Built NcreToolbox.exe v2.2 successfully.
) else (
    echo [FAIL] Build failed.
)
