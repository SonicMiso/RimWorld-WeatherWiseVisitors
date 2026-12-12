# WeatherWise Visitors

WeatherWise Visitors equips newly arriving humanlike visitors with one additional apparel item when the map's outdoor temperature is outside the pawn's current comfortable range. It leaves visitors' existing clothing untouched when the temperature is already comfortable.

The apparel is selected from the game's loaded apparel definitions by its cold or heat insulation stat. The game's apparel tracker is used to reject items that conflict with worn layers or cannot be worn by that pawn; existing apparel is never dropped to make room.

## Compatibility and build

Targets RimWorld 1.7 (`net10.0`) and its actual or reference assemblies. By default the project checks `D:\RimWorld` for `Assembly-CSharp.dll`, `Waylith.dll`, and `UnityStubs.dll`. Set `RIMWORLD_INSTALL_PATH` to another installation root or leave the game absent to use `Krafs.Rimworld.Ref` 1.7.5028. The project references Harmony 3.0.0-rc.7 for compilation, matching the Harmony mod's current 1.7 runtime, but does not package a Harmony assembly; install the Harmony mod (`brrainz.harmony`) in RimWorld.

Build with the .NET 10 SDK or newer:

```powershell
dotnet build Source\WeatherWiseVisitors.csproj --configuration Release
```

The resulting `Assemblies\WeatherWiseVisitors.dll` can be loaded from this mod folder. Reference assemblies are downloaded by NuGet, so no local RimWorld installation is needed to compile.

## Release package

The `dist\WeatherWiseVisitors-v1.0.0.zip` package contains a `WeatherWiseVisitors` top-level folder. Copy or extract that folder into RimWorld's `Mods` directory.

Release tags are created only after this repository's release workflow exists on the default branch. Merging the workflow PR and then pushing `v1.0.0` will run `.github/workflows/release.yml`, validate `modVersion`, build the mod, create the GitHub Release, and attach the ZIP. The tag must remain `v1.0.0` unless `About.xml`'s `modVersion` is updated in the same change.