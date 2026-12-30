# SkiaUi.Maui.DevFlow

Lets [.NET MAUI DevFlow](https://github.com/dotnet/maui-labs), and AI agents through it, drive the drawn controls of [SkiaUi.Maui](https://www.nuget.org/packages/SkiaUi.Maui).

SkiaUi draws a page, or part of it, on one surface. Its controls have no platform views, so DevFlow's own tree has no usable bounds for them and its taps don't reach them. This package adds the agent extension `dev.skiaui`: a tree of the drawn elements with window bounds, taps that report what took them, drags and hit-testing.

## Setup

For Debug builds only: DevFlow opens a port into the app. Use the version of this package that matches your `Microsoft.Maui.DevFlow.Agent`:

```xml
<ItemGroup Condition="'$(Configuration)' == 'Debug'">
  <PackageReference Include="Microsoft.Maui.DevFlow.Agent" Version="0.1.0-preview.17.26612.1" />
  <PackageReference Include="SkiaUi.Maui.DevFlow" Version="0.1.0-preview.17.26612.1" />
</ItemGroup>
```

```csharp
#if DEBUG
using MauiSkiaUi.DevFlow;
using Microsoft.Maui.DevFlow.Agent;
#endif

#if DEBUG
builder.AddMauiDevFlowAgent(options => options.AddSkiaUi());
#endif
```

Then, with the app running:

```bash
maui devflow extensions call dev.skiaui tree
maui devflow extensions call dev.skiaui tap '{"automationId":"SaveButton"}'
```

## Versions

The version is the version of the DevFlow agent the package is built against. A fourth number after it (`….26612.1.1`) is a later release of this package for the same agent. There isn't a package for every agent: with a newer agent, use the newest package that is not above it. DevFlow is a preview whose API can change, so an agent much newer than the package may not work with it.

Needs SkiaUi.Maui 1.11 or later. Tools, parameters and how to read a tap's result: [docs/DevFlow.md](https://github.com/rafalka/MauiSkiaUi/blob/devel/docs/DevFlow.md).
