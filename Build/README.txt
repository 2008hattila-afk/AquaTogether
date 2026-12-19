Portable, framework-dependent builds (Release, AquaTogether 0.2.0, Protocol v2).
Requires .NET 8 Runtime (for Server/TestClient/Tests) and .NET 8 Desktop Runtime (for Launcher).

  Launcher:   Launcher\AquaTogether.exe
  Server:     dotnet Server\AquaTogether.Server.dll --help
  TestClient: dotnet TestClient\AquaTogether.TestClient.dll <host> <port> <name> [password]
  Tests:      dotnet Tests\AquaTogether.Tests.dll

Optional Subnautica (2018) BepInEx 5 plugin prototype:
  Build it against YOUR OWN legal Subnautica + BepInEx 5 install using:
    ..\build-plugin.bat "C:\Path\To\Your\Subnautica"
  No Subnautica or BepInEx files are included in this package.
