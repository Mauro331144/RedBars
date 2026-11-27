@echo off
rem Builds win.xpl with the MSVC command line. Run from a "x64 Native Tools Command Prompt for VS".
set SDK=%~dp0..\third_party\xplane-sdk\SDK
if not exist "%~dp0out\Stopbars\64" mkdir "%~dp0out\Stopbars\64"
cl /nologo /std:c++17 /O2 /EHsc /LD /DAPL=0 /DIBM=1 /DLIN=0 /DXPLM200 /DXPLM210 /DXPLM300 /DXPLM301 /DXPLM303 /DXPLM400 ^
  /I"%SDK%\CHeaders\XPLM" "%~dp0stopbars_plugin.cpp" /Fe"%~dp0out\Stopbars\64\win.xpl" ^
  /link "%SDK%\Libraries\Win\XPLM_64.lib"
if errorlevel 1 exit /b 1
copy /y "%~dp0resources\stopbar_light.obj" "%~dp0out\Stopbars\" >nul
copy /y "%~dp0resources\stopbar_base.obj" "%~dp0out\Stopbars\" >nul
if not exist "%~dp0out\Stopbars\airports" mkdir "%~dp0out\Stopbars\airports"
copy /y "%~dp0..\data\airports\*.json" "%~dp0out\Stopbars\airports\" >nul
(echo server=ws://127.0.0.1:5080/ws& echo visible_radius_m=400& echo lamp_heading_offset=0& echo show_window=0& echo sync=1)> "%~dp0out\Stopbars\stopbars.cfg"
echo Done. Copy out\Stopbars to X-Plane 12\Resources\plugins\
