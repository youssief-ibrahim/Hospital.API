param([switch]$IncludePhase2)
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$work = Join-Path $root 'Hospital.API/obj/Phase1Checks'
New-Item -ItemType Directory -Force -Path $work | Out-Null
# Keep the test runner in build output, outside the three production projects.
@'
<Project Sdk="Microsoft.NET.Sdk.Web">
  <PropertyGroup>
    <TargetFramework>net8.0</TargetFramework>
    <ImplicitUsings>enable</ImplicitUsings>
    <Nullable>enable</Nullable>
    <NuGetAudit>false</NuGetAudit>
  </PropertyGroup>
  <ItemGroup>
    <ProjectReference Include="../../Hospital.API.csproj" />
    <Compile Include="../../../tests/Phase1.cs" />
    <Compile Include="../../../tests/Phase2.cs" />
    <PackageReference Include="Microsoft.EntityFrameworkCore.Sqlite" Version="8.0.11" />
  </ItemGroup>
</Project>
'@ | Set-Content (Join-Path $work 'Checks.csproj') -Encoding UTF8
Push-Location $work
try {
    dotnet restore Checks.csproj --no-dependencies --source "$HOME/.nuget/packages" -m:1
    if ($LASTEXITCODE) { throw 'Restore the SQLite test dependency and build the solution first.' }
    dotnet build Checks.csproj --no-restore -m:1 -p:UseSharedCompilation=false -clp:ErrorsOnly
    if ($LASTEXITCODE) { throw 'Test build failed' }
    if ($IncludePhase2) { dotnet bin/Debug/net8.0/Checks.dll --phase2 }
    else { dotnet bin/Debug/net8.0/Checks.dll }
    if ($LASTEXITCODE) { throw 'Phase 1 tests failed' }
} finally {
    Pop-Location
}
