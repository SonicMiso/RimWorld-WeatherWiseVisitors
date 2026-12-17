# WeatherWise Visitors

WeatherWise Visitors equips newly arriving humanlike visitors with compatible apparel so their comfortable temperature range extends beyond the map's current outdoor temperature. It preserves their existing clothing.

The default comfort margin is 10°C, configurable from 0 to 50°C under **Options → Mod settings → WeatherWise Visitors**. In cold weather, the target comfortable lower limit is outdoor temperature minus the margin; in hot weather, the target upper limit is outdoor temperature plus the margin. For example, at -50°C with a 10°C margin, the target lower limit is -60°C or colder. Candidates are evaluated by the resulting pawn comfort stat after wear, not by their standalone insulation stat. The mod adds the best available apparel until the target is met or no further improvement is possible, respecting body coverage and apparel-layer compatibility.

The same settings page includes **Destroy replaced apparel**, enabled by default. When enabled, only clothing that conflicts with a newly selected item is removed and destroyed directly; it is not dropped or transferred to a guest inventory. Disable it to use RimWorld's normal apparel replacement/drop behavior (which Hospitality may redirect into a guest's inventory). Non-conflicting existing clothing is preserved, and temporary outfit evaluation restores the original worn-apparel order.

Hospitality integration is optional. When Hospitality is loaded, the mod dynamically patches its `SpawnGroupUtility.SpawnVisitor` method and equips the returned/listed pawns that actually spawned on that map. There is no compile-time reference to Hospitality, so the mod still loads without it. Hospitality is listed as a soft metadata dependency and load-order hint.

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