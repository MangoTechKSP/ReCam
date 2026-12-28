# Cloud droplets

**Camera simulation → Lens** enables cloud condensation by default. Droplets collect inside wet clouds, drift under gravity and airflow, then evaporate. Adjust amount, wind strength and evaporation time (1–60 seconds, default 12). Preview simulates about three seconds of cloud even in clear skies or without weather data. Wiping clears existing drops. New ones can form immediately inside a cloud.

## Sampling and compatibility

- About every 0.12 seconds, ReCam reads the local camera's latest completed ReAtmo frame, accepting the current or previous frame. Spawning stops during scene setup, camera changes with stale data, map updates and out-of-bounds views.
- A connected weather map can still show clear skies. Sampling uses camera altitude, which may differ from vessel altitude.
- Only rendered liquid volumetric layers with maps contribute. Flat substitutes, cirrus, disabled volumes and optically empty regions are excluded. Column optical depth, cloud base, thickness and minimum top fraction estimate local moisture. Map resolution and refresh rate limit accuracy at holes, edges and brief crossings.
- Relative wind subtracts camera velocity in the body-fixed frame from local wind after transforming both to common world coordinates. The result in camera space uses m/s and keeps moving residual drops after exit.
- Existing ReAtmo lens water, snow or heavy rain suppresses new drops. ReCam reads cached maps without additional device requests or changes to ReAtmo files, settings or resources. Manual preview remains available when automatic sampling stops.

## Read-only verification

Schema tests inspect camera indexes, weather layers, map bounds, wind fields and sampling signatures by reflection. Earlier checks covered ReAtmo 1.4.2 and 1.4.3. Numerical tests vary altitude and column thickness. These checks cannot validate in-flight appearance or timing. Supply the KSP directory and optionally additional assemblies.

```powershell
dotnet build Tests/Weather/WeatherTests.csproj -c Release
& .\Tests\Weather\bin\Release\net472\WeatherTests.exe 'E:\SteamLibrary\steamapps\common\Kerbal Space Program' '..\ReAtmo\build\out\Release\ReAtmo.dll'
```
