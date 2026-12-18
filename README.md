# WeatherWise Visitors

WeatherWise Visitors selects a complete, compatible outfit for newly arriving humanlike visitors so their comfortable temperature range covers the map's current outdoor temperature and configured margin. The outfit is selected from apparel definitions loaded by the game, including modded apparel.

The default comfort margin is 10°C, configurable from 0 to 50°C under **Options → Mod settings → WeatherWise Visitors**. Each pawn gets an independent random margin from 105% to 110% of that setting (zero remains zero). In cold weather, the target comfortable lower limit is outdoor temperature minus the randomized margin; in hot weather, the target upper limit is outdoor temperature plus it. For example, at -50°C with a configured 10°C margin, the target lower limit is approximately -60.5°C to -61°C. Candidate outfits are evaluated using the resulting pawn comfort stats, and clothing combinations respect RimWorld's body-part and apparel-layer compatibility.

The outfit search measures each wearable definition's individual temperature-stat effect, excluding garments with no effect on either comfort limit, then uses a bounded beam search (width 32, at most six garments) to propose combinations. It exactly evaluates those non-empty finalists on the pawn, preferring combinations that meet both target limits with the smallest excess comfort range; if none can meet both, it minimizes the remaining shortfall. Equally scored outfits are selected randomly. Stuff-made apparel uses its default stuff variant. An empty outfit is never considered a successful selection: if no wearable non-empty set can be constructed, or equipping it fails, the original clothing is restored.

The same settings page includes **Destroy replaced apparel**, enabled by default. When enabled, the pawn's original worn clothing is detached from its trackers and destroyed after the selected outfit is successfully equipped; it is not dropped or transferred to a guest inventory. Disable it to drop the original clothing using RimWorld's normal apparel tracking path (which Hospitality may redirect into a guest's inventory). If fitting or equipping fails, the original outfit is restored.

Enable **Log visitor outfit generation** on that page to write one summary message per outfit attempt to the RimWorld log. It is off by default. Each summary reports the result (including rollback), pawn, outdoor temperature, effective comfort margin and target range, and selected apparel; candidate outfit searches do not emit per-item logs.

Hospitality integration is optional. When Hospitality is loaded, the mod dynamically patches its `SpawnGroupUtility.SpawnVisitor` method and equips the returned/listed pawns that actually spawned on that map. There is no compile-time reference or required `modDependencies` entry for Hospitality; its `loadAfter` entry is only a load-order hint.

## Compatibility and build

Targets RimWorld 1.7 (`net10.0`) and its actual or reference assemblies. By default the project checks `D:\RimWorld` for `Assembly-CSharp.dll`, `Waylith.dll`, and `UnityStubs.dll`. Set `RIMWORLD_INSTALL_PATH` to another installation root or leave the game absent to use `Krafs.Rimworld.Ref` 1.7.5028. The project references Harmony 3.0.0-rc.7 for compilation, matching the Harmony mod's current 1.7 runtime, but does not package a Harmony assembly; install the Harmony mod (`brrainz.harmony`) in RimWorld.

Build with the .NET 10 SDK or newer:

```powershell
dotnet build Source\WeatherWiseVisitors.csproj --configuration Release
```

The resulting `Assemblies\WeatherWiseVisitors.dll` can be loaded from this mod folder. Reference assemblies are downloaded by NuGet, so no local RimWorld installation is needed to compile.

## Release package

The `dist\WeatherWiseVisitors-v1.1.1.zip` package contains a `WeatherWiseVisitors` top-level folder. Copy or extract that folder into RimWorld's `Mods` directory.

Release tags are created only after this repository's release workflow exists on the default branch. Merging the workflow PR and then pushing `v1.1.1` will run `.github/workflows/release.yml`, validate the tag against `About.xml`'s `modVersion`, build the mod, create the GitHub Release, and attach the ZIP.