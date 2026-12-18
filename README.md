# WeatherWise Visitors

WeatherWise Visitors selects a compatible outfit for newly arriving humanlike visitors so their comfortable temperature range covers the map's current outdoor temperature and an adaptive margin. The outfit is selected from apparel definitions loaded by the game, including modded apparel.

Choose **Loose (50%)**, **Moderate (30%)**, or **Close-fitting (10%)** under **Options → Mod settings → WeatherWise Visitors**; Moderate is the default. The base margin is `Abs(current outdoor map temperature) × selected percentage`. Each pawn independently multiplies that margin by a random factor from 1.05 to 1.10; at 0°C the margin remains zero. For example, at -50°C, Moderate produces a base margin of 15°C and an effective margin of 15.75–16.5°C. The target comfort interval extends that far on both sides of the actual outdoor temperature. Older settings that contain only the former `temperatureMargin` value load with the stable Moderate default.

The outfit search measures each destroyable wearable definition's individual temperature-stat effect, excluding garments with no effect on either comfort limit, then uses a bounded beam search (width 32, at most six garments) to propose combinations. It exactly evaluates non-empty finalists on the pawn and rejects any outfit that would leave the pawn uncomfortable at the actual outdoor temperature. Among the remaining evaluated outfits, it prefers ones covering the full target interval with the smallest excess comfort range; if none cover it, it chooses the comfortable outfit with the smallest target shortfall. Equally scored outfits are selected randomly. Stuff-made apparel uses its default stuff variant. If no evaluated outfit is comfortable at the actual temperature, the original clothing is restored and not destroyed. Because the search is bounded and the pawn's apparel definitions may not allow any comfortable combination, unconditional comfort cannot be guaranteed in every game state; the mod preserves the original outfit instead of replacing it with a known-uncomfortable result. Equipping is checked again before the original clothing can be destroyed.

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

The `dist\WeatherWiseVisitors-v1.1.2.zip` package contains a `WeatherWiseVisitors` top-level folder. Copy or extract that folder into RimWorld's `Mods` directory.

Pushing the `v1.1.2` tag runs `.github/workflows/release.yml`, validates the tag against `About.xml`'s `modVersion`, builds the mod, creates the GitHub Release, and attaches the ZIP.