# HardwareStatus

This project provides a small `IHardwareStatusService` and a default `HardwareStatusService` implementation
that gathers a few basic hardware indicators (serial ports and drive free space) and returns a `HardwareStatusReport`.

How to build:

```powershell
dotnet build HardwareStatus\HardwareStatus.csproj -c Release
```

DLL output will be in `HardwareStatus\bin\Release\net8.0` after a successful build.
