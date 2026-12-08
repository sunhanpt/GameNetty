@echo off
setlocal
pushd "%~dp0"
set "WORKSPACE=..\.."

dotnet "%WORKSPACE%\Tools\Luban\LubanRelease\Luban.dll" ^
    -t All ^
    --validationFailAsError ^
    -c cs-bin ^
    -d bin ^
    --conf "%WORKSPACE%\Config\Excel\AdventureConfig\__luban__.conf" ^
    -x "outputCodeDir=%WORKSPACE%\Unity\Assets\GameScripts\GameProto\Generate\AdventureConfig" ^
    -x "bin.outputDataDir=LubanRelease\AdventureBin" ^
    -x lineEnding=CRLF

if errorlevel 1 (
    popd
    exit /b 1
)

dotnet run --project "AdventureIndex\AdventureIndex.csproj" -p:NuGetAudit=false -- "LubanRelease\AdventureBin" "%WORKSPACE%\Unity\Assets\HotUpdate\Config\Adventure"

set "RESULT=%ERRORLEVEL%"
popd
exit /b %RESULT%
