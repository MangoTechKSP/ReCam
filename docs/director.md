# Camera moves

Use this page for live flight. To film multiple takes from a saved flight while physics is paused, see [reshoots](flight-data.md).

In external flight view, open **Motion**, enter a duration and orbit angle, choose a preset and press **Play** or **F6**. The default move lasts 30 seconds. Select **Play and record** to capture the move and export an MP4 automatically. **F7** pauses the camera path while flight and recording continue. Generating a preset replaces the path. Copy the keyframes first to keep a backup.

To change the length of an existing path, edit **Duration s** (0.5–300 seconds) and select **Apply path**. Starting playback also applies pending changes. A 12-second path shortened to 6 seconds reaches its original 4-second key at 2 seconds. Camera positions, framing, focal lengths and relative timing stay the same. Editing keyframe times directly updates the duration when you apply the path.

Press **F7** to pause or resume and **F6** to stop. These shortcuts also work with the panel closed or the interface hidden. Use the keys without modifiers. A matching built-in EasyPause shortcut takes priority.

| Preset | Movement |
| --- | --- |
| Orbit, push in, pull back, follow | Start at the current distance and elevation. Negative angles and multiple turns are supported. |
| Dolly zoom | Change distance and focal length together to preserve subject size while perspective changes. |
| Low launch | Start near level, tilt up and pull back with a zoom. |
| Tower dive | Descend and swing around the vessel. Tracking follows the vessel without detecting towers. |
| Fixed tracking | Lock the first position to latitude, longitude and altitude on the current body. Pan and zoom for distant launches or returns. |
| Left and right overhead | Pass near the zenith from either side, stopping at 89° to avoid a singularity. |
| Spiral focus | Orbit repeatedly while closing in and varying focal length. Enable physical depth of field and set focus distance to zero to track focus. |

Horizontal and vertical framing offsets use image width and height. Velocity lead looks up to two seconds ahead using surface velocity, capped at 28% of frame width. Pausing freezes path time while tracking continues. Scrub with the progress slider. Stop, Esc or manual camera input outside the panel exits. Vessel switches, map view, IVA and Camera Tools interrupt playback.

## Editing paths

Enter cumulative seconds, orbit degrees, elevation degrees, range in metres and focal length in millimetres. Zero orbit is the initial horizontal direction from vessel to camera. Positive elevation looks down. This 12-second half orbit zooms while pulling back.

```csv
0,0,12,125,50
6,90,20,160,65
12,180,12,125,50
```

Use 2–32 keys starting at zero with strictly increasing times. Duration must be 0.5–300 seconds, orbit ±3600°, elevation ±89°, range 2–60000 m and focal length 8–2000 mm. Use decimal points and ordinary or full-width commas. Invalid imports preserve the old path. Valid imports wait for playback.

Duration and angle fields generate presets. Edit CSV values directly for custom timing. CSV stores only the five columns. Reimporting restores vessel-relative motion. Select fixed tracking again for a ground lock and set framing offsets separately.

## Implementation and limits

- Monotone cubic Hermite interpolation uses unwrapped angles, zero endpoint speed and continuous first derivatives. Logarithmic distance and focal length preserve dolly zoom ratios.
- ReCam temporarily synchronizes local, scaled-space and sky views before rendering. After the last world camera, it checks the parent and written pose before restoring local transforms. FlightCamera stays attached and game controls stay live. Stopping restores the original focal length.
- When `CamTools.fetch.cameraToolActive` is true, ReCam yields movement and field of view while keeping [optics](optics.md). Other mods writing poses may conflict.
- Low passes allow about two metres above terrain. Buildings, vessels and towers lack full collision checks. Terrain corrections can change range. Fixed tracking preserves the starting altitude even at high elevations.

Build with `dotnet build Tests/Director/DirectorTests.csproj -c Release` and run `Tests/Director/bin/Release/net472/DirectorTests.exe`. Checks cover validation, multi-turn paths, interpolation, eleven presets and dolly zoom. Verify handoffs, restoration and obstructions in flight.
