# WeatherWise Visitors

WeatherWise Visitors selects a compatible outfit for newly arriving humanlike visitors so their comfortable temperature range covers the map's current outdoor temperature and an adaptive margin. The outfit is selected from apparel definitions loaded by the game, including modded apparel.

Choose **Loose (50%)**, **Moderate (30%)**, or **Close-fitting (10%)** under **Options → Mod settings → WeatherWise Visitors**; Moderate is the default. The base margin is `Abs(current outdoor map temperature) × selected percentage`. Each pawn independently multiplies that margin by a random factor from 1.05 to 1.10; at 0°C the margin remains zero. For example, at -50°C, Moderate produces a base margin of 15°C and an effective margin of 15.75–16.5°C. The target comfort interval extends that far on both sides of the actual outdoor temperature. Older settings that contain only the former `temperatureMargin` value load with the stable Moderate default.

The outfit search measures each destroyable wearable definition's individual temperature-stat effect and uses a bounded beam search (width 32, at most six garments) to propose combinations; temperature-neutral wearable garments are also considered as single-piece candidates. It exactly evaluates non-empty finalists on the pawn. Starting at the selected preset, it tries each tighter preset in order, reusing one per-pawn random factor; the first outfit covering that full target interval wins. If the Close-fitting target still has no match, it tries zero margin, so the target is just the actual outdoor temperature. If no evaluated outfit covers that temperature, it selects the closest evaluated outfit by minimizing `max(0, comfortMin - T) + max(0, T - comfortMax)`, then comfort-interval width, then garment count; exact ties are random. After equipping, actual comfort statistics must match the evaluated outfit, and a non-closest result must cover the outdoor temperature. The closest fallback may still leave a pawn uncomfortable when available apparel cannot cover the temperature; this is reported in the optional outfit log. Original apparel is restored only when no constructible, wearable outfit is found or replacement/equip/stat verification fails, and is destroyed only after successful verification.

The same settings page includes **Destroy replaced apparel**, enabled by default. When enabled, the pawn's original worn clothing is detached from its trackers and destroyed after the selected outfit is successfully equipped; it is not dropped or transferred to a guest inventory. Disable it to drop the original clothing using RimWorld's normal apparel tracking path (which Hospitality may redirect into a guest's inventory). If fitting or equipping fails, the original outfit is restored.

When Vanilla Genetics Expanded is present, its oxygen pack apparel is excluded from outfit candidates. Each outfit attempt also snapshots only VGE oxygen-canister stacks on the target map and removes only new map canisters or counts added to those stacks during that synchronous attempt. Existing map canisters, pawn-held items, and unrelated items are left untouched. Canisters dropped later by another mod's job on a subsequent tick are outside this synchronous cleanup window.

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