@echo off
set SDK=%~dp0..\..\third_party\xplane-sdk\SDK
cl /nologo /std:c++17 /EHsc /DIBM=1 /DLIN=0 /DAPL=0 /DXPLM=1 /DXPLM200 /DXPLM210 /DXPLM300 /DXPLM301 /DXPLM303 /DXPLM400 /I"%SDK%\CHeaders\XPLM" "%~dp0harness.cpp" /Fe:"%~dp0harness.exe" /Fo:"%~dp0harness.obj" /link winhttp.lib
