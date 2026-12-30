#!/usr/bin/env bash
#
# Packs SkiaUi.Maui.DevFlow, which is released apart from the other packages with the DevFlow agent's version
# (docs/Releasing.md), and checks the package. The pack builds against the oldest SkiaUi.Maui it supports, from nuget.org.
# The check restores the package into a console app of each .NET line together with an agent (by default the newest on
# nuget.org), compiles every method against it and adds the tools to it: a member the agent changed or removed fails there.
# Needs no workload and no device.
#
#   scripts/devflow_pack.sh                                      # pack, check with the newest agent
#   scripts/devflow_pack.sh --agent 0.1.0-preview.17.26612.1     # check with this agent
#
set -euo pipefail

REPO_ROOT="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
PROJECT="$REPO_ROOT/MauiSkiaUi.DevFlow/MauiSkiaUi.DevFlow.csproj"
OUT="$REPO_ROOT/artifacts/devflow"
AGENT=newest

usage() {
    sed -n '3,11p' "${BASH_SOURCE[0]}" | sed 's/^# \{0,1\}//'
    cat <<'EOF'
Options:
  -o, --out DIR         where the package goes (default: artifacts/devflow)
      --agent VERSION   agent version to check with (default: newest)
  -h, --help
EOF
}

while [[ $# -gt 0 ]]; do
    case "$1" in
        -o|--out) OUT="$2"; shift 2 ;;
        --agent) AGENT="$2"; shift 2 ;;
        -h|--help) usage; exit 0 ;;
        *) echo "Unknown option: $1" >&2; usage >&2; exit 2 ;;
    esac
done

mkdir -p "$OUT"
OUT="$(cd "$OUT" && pwd)"
if [[ "$AGENT" == newest ]]; then
    # The feed lists versions in ascending order.
    AGENT="$(curl -fsS https://api.nuget.org/v3-flatcontainer/microsoft.maui.devflow.agent.core/index.json \
        | python3 -c 'import json,sys; print(json.load(sys.stdin)["versions"][-1])')"
fi

VERSION="$(dotnet msbuild "$PROJECT" -getProperty:Version)"
work="$(mktemp -d)"
trap 'rm -rf "$work"' EXIT

rm -f "$OUT"/SkiaUi.Maui.DevFlow.*nupkg
# Folders of its own for obj and bin: a normal build's restore (this checkout's SkiaUi) stays as it is.
# PathMap keeps their random path out of the assemblies: packing a commit again gives the same ones, so the symbols match too.
dotnet pack "$PROJECT" -c Release -o "$OUT" -v q -nologo -p:SkUiDevFlowPack=true -p:ContinuousIntegrationBuild=true \
    -p:BaseIntermediateOutputPath="$work/obj/" -p:BaseOutputPath="$work/bin/" \
    "-p:PathMap=$work/=/_devflow/"
echo "Packed SkiaUi.Maui.DevFlow $VERSION"

# Checks run outside the repository (no Directory.Build.props), take only this package from the folder it was packed to, and
# restore into a package cache of their own: in the shared one a published package of this version would hide the new one, or
# this local build would hide the published one from other apps.
for net in 10 11; do
    app="$work/net$net"
    mkdir -p "$app"
    cat >"$app/nuget.config" <<EOF
<?xml version="1.0" encoding="utf-8"?>
<configuration>
  <packageSources>
    <clear />
    <add key="local" value="$OUT" />
    <add key="nuget.org" value="https://api.nuget.org/v3/index.json" />
  </packageSources>
  <packageSourceMapping>
    <packageSource key="local"><package pattern="SkiaUi.Maui.DevFlow" /></packageSource>
    <packageSource key="nuget.org"><package pattern="*" /></packageSource>
  </packageSourceMapping>
</configuration>
EOF
    cat >"$app/Check.csproj" <<EOF
<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup>
    <OutputType>Exe</OutputType>
    <TargetFramework>net$net.0</TargetFramework>
    <ImplicitUsings>enable</ImplicitUsings>
    <RollForward>Major</RollForward>
  </PropertyGroup>
  <ItemGroup>
    <PackageReference Include="SkiaUi.Maui.DevFlow" Version="$VERSION" />
    <PackageReference Include="Microsoft.Maui.DevFlow.Agent.Core" Version="$AGENT" />
  </ItemGroup>
</Project>
EOF
    cat >"$app/Program.cs" <<'EOF'
using System.Reflection;
using System.Runtime.CompilerServices;
using MauiSkiaUi.DevFlow;
using Microsoft.Maui.DevFlow.Agent.Core;

const BindingFlags All = BindingFlags.Static | BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;
var failures = 0;
var methods = 0;
foreach (var type in typeof(SkUiDevFlowExtension).Assembly.GetTypes())
    foreach (var method in type.GetMethods(All).Cast<MethodBase>().Concat(type.GetConstructors(All)))
    {
        if (method.IsAbstract || method.ContainsGenericParameters)
            continue;
        methods++;
        try
        {
            // Compiles the body: every type and member it uses must exist in this agent and this SkiaUi.
            RuntimeHelpers.PrepareMethod(method.MethodHandle);
        }
        catch (Exception exception)
        {
            failures++;
            Console.Error.WriteLine($"  {type.Name}.{method.Name}: {exception.Message}");
        }
    }
new AgentOptions().AddSkiaUi();
Console.WriteLine($"  net{Environment.Version.Major}: {methods} methods, {failures} broken; tools added");
return failures == 0 ? 0 : 1;
EOF
done
check() {
    cd "$work/net$1"
    dotnet build -v q -nologo >"$work/net$1.log" 2>&1 || { cat "$work/net$1.log"; return 1; }
    dotnet bin/Debug/net"$1".0/Check.dll
}
echo "Checking with agent $AGENT"
export NUGET_PACKAGES="$work/packages"
check 10 & first=$!
check 11 & second=$!
status=0
wait "$first" || status=1
wait "$second" || status=1
[[ $status == 0 ]] || { echo "SkiaUi.Maui.DevFlow $VERSION does not work with agent $AGENT" >&2; exit 1; }
echo "SkiaUi.Maui.DevFlow $VERSION works with agent $AGENT"
