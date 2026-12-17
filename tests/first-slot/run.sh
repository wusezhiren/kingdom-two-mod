#!/usr/bin/env bash
set -euo pipefail
cd "$(dirname "$0")/../.."
if [[ -n ${DOTNET:-} ]]; then
  sdk=$DOTNET
elif [[ -x ~/.dotnet-sdk-8/dotnet.exe ]]; then
  sdk=~/.dotnet-sdk-8/dotnet.exe
else
  sdk=dotnet
fi
if ! version=$("$sdk" --version); then
  echo "Cannot query SDK version from '$sdk'. Set DOTNET to a .NET SDK 8+ executable." >&2
  exit 1
fi
version=${version%$'\r'}
if [[ ! $version =~ ^([0-9]+)\. ]] || (( BASH_REMATCH[1] < 8 )); then
  echo "net8.0 tests require .NET SDK 8+. '$sdk' reported '$version'. Set DOTNET to a compatible executable." >&2
  exit 1
fi
echo "Using .NET SDK $version ($sdk)"
work=$(mktemp -d)
trap 'rm -rf "$work"' EXIT
for suite in ktc-first-slot-policy firstslot-txn firstslot-native firstslot-global-doc firstslot-coverage; do
  echo "Testing $suite"
  dir="$work/$suite"
  mkdir "$dir"
  cp src/Models/FirstSlot*.cs "$dir/"
  cp "tests/first-slot/$suite.cs.txt" "$dir/Program.cs"
  printf '%s\n' '<Project Sdk="Microsoft.NET.Sdk"><PropertyGroup>
    <TargetFramework>net8.0</TargetFramework>
    <OutputType>Exe</OutputType>
    <ImplicitUsings>enable</ImplicitUsings>
    <DefineConstants>FIRST_SLOT_OFFLINE_TEST</DefineConstants>
    <Nullable>enable</Nullable>
  </PropertyGroup></Project>' > "$dir/Tests.csproj"
  (cd "$dir" && "$sdk" run -c Release -p:NuGetAudit=false)
done
