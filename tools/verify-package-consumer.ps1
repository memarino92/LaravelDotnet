#requires -Version 7.3
param([Parameter(Mandatory)][string] $PackageDirectory, [Parameter(Mandatory)][string] $Version)
$ErrorActionPreference = 'Stop'
$PSNativeCommandUseErrorActionPreference = $true
$projectDirectory = Join-Path $PackageDirectory 'consumer'
[IO.Directory]::CreateDirectory($projectDirectory) | Out-Null
$project = Join-Path $projectDirectory 'Consumer.csproj'
@'
<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup>
    <TargetFramework>net10.0</TargetFramework>
    <OutputType>Exe</OutputType>
    <ImplicitUsings>enable</ImplicitUsings>
    <Nullable>enable</Nullable>
    <TreatWarningsAsErrors>true</TreatWarningsAsErrors>
  </PropertyGroup>
  <ItemGroup>
    <FrameworkReference Include="Microsoft.AspNetCore.App" />
    <PackageReference Include="LaravelDotnet" Version="@VERSION@" />
  </ItemGroup>
</Project>
'@.Replace('@VERSION@', [Security.SecurityElement]::Escape($Version)) | Set-Content -LiteralPath $project
@'
<configuration>
  <packageSources>
    <clear />
    <add key="local-port" value="../" />
    <add key="nuget.org" value="https://api.nuget.org/v3/index.json" />
  </packageSources>
</configuration>
'@ | Set-Content -LiteralPath (Join-Path $projectDirectory 'NuGet.config')
@'
using LaravelDotnet.Validation;
using Microsoft.AspNetCore.Http;
using var stream = new MemoryStream("Hello World!"u8.ToArray());
var file = new FormFile(stream, 0, stream.Length, "x", "misleading.png") { Headers = new HeaderDictionary(), ContentType = "image/png" };
if (!new FileValidationRule().Types("txt", "text/plain").Passes(file)) throw new Exception("Packaged content detection failed.");
if (new FileValidationRule().Types("png").Passes(file)) throw new Exception("Packaged content detection trusted the filename or header.");
using var reader = new StreamReader(file.OpenReadStream());
if (reader.ReadToEnd() != "Hello World!") throw new Exception("Packaged validation consumed the file.");
Console.WriteLine("Verified content detection, native/database assets and stream ownership through the NuGet package.");
'@ | Set-Content -LiteralPath (Join-Path $projectDirectory 'Program.cs')
dotnet restore $project --configfile (Join-Path $projectDirectory 'NuGet.config') --packages (Join-Path $PackageDirectory 'packages')
dotnet run --project $project --configuration Release --no-restore
