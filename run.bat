@echo off
rem Builds (if needed) and starts the CloudFileManage window. Works from any folder.
dotnet run --project "%~dp0CloudFileManage.Wpf\CloudFileManage.Wpf.csproj"
