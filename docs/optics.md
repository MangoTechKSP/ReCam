# Camera simulation

Enable the camera in external flight view or at the Space Center. In **Lens**, drag the focal scale, click near a tick or enter millimetres. Shift gives one-tenth sensitivity. The adjacent reset affects only that control and restores focal length to 50 mm. Map, tracking and IVA views keep their own field of view. Choose from [eight sensors](sensors.md). The default 36 mm gate at 50 mm and 3∶2 gives a vertical field of about 26.99°.

| Setting | Range and behaviour |
| --- | --- |
| Focal length | 8–2000 mm. Auto switches to a Newtonian reflector above 100 mm. Either lens can be forced. |
| Aperture | f/1–f/32. Fresh and reset lenses use manual exposure. At fixed shutter, ISO and EV, f/2.8 gives four times the linear brightness of f/5.6. |
| ISO | 25–12800, default 100. Type, drag, halve, reset or double it. Gain also applies with compensation. ISO, aperture and shutter apply globally during reshoots. |
| Shutter | Enter the denominator for 1/15–1/8000 s. Manual reference is 1/500 s. Faster shutters freeze more shimmer. |
| Exposure | −5 to +5 EV. Each stop doubles linear brightness. Filter auto exposure can adjust it further. |
| Physical depth of field | Off by default. Thin-lens blur caps radius at 13 pixels. Focus keeps the original sample. Mild blur uses four bilinear taps and larger blur uses a 12-point spiral. Reflector taps move outward to simulate central obstruction. |
| Focus distance | Zero tracks the plane through vessel centre of mass. Fallback is 1500 m. Lock stores axial distance. Infinity uses 100000 m. |
| Focus trim | −300 to +300 µm of sensor travel. Selecting autofocus again clears trim. |
| Air turbulence | 0–4, default 1. Near and high-altitude views weaken the effect. Zero disables air and exhaust heat. |
| Solar rays | Auto refractors use none below f/3.5, six up to f/8 and eight from f/8. Reflectors use four. Override with off, 4, 6, 8, 10 or 12. |
| Flare | 0–3, default 1. Adjusts solar glare, ghosts, rays and HDR reflections while retaining the disk. Engine flares remain under the control of their own renderer. |

### HDR lens flares

In exterior flight and at the space center, use an HDR profile such as **ReCam Daylight**. The reflections use the primary view when an HDR filter is active. Camera simulation and photo mode keep the scene camera's HDR setting when no filter is active. A floating-point lens buffer preserves exposure headroom until SDR display mapping. Ordinary white surfaces, isolated hot pixels and large uniform bright regions are rejected. A visible, compact HDR source can produce a flare regardless of which mod emitted it. The renderer does not boost light materials or replace KSP light parts. Dim or clipped SDR lights can therefore keep their usual appearance.

| Camera control | Effect |
| --- | --- |
| Brightness threshold | 1–8, default 1.65. Raise it to reduce reflections from dimmer lights. |
| Horizontal streaks | 0–3. Longer blue wings and a narrow, source-colored center follow the sensor axis. |
| Streak length | 0.2–2 times the normal length. |
| Scattering halo | 0–3. Soft glow around the source with a faint chromatic rim. |
| Lens ghosts | 0–3. Internal reflections change size with aperture and compress toward the edge of the frame. |

Set the three strengths to zero to remove just this layer. The master flare intensity also scales the layer. Reflector mode with camera simulation, original view, cabin views, editors, map and menu skip it. ReCam skips this layer whenever the ProceduralLensFlares assembly is loaded, even if its own toggle is off. Remove that mod to use ReCam's implementation. Graded replays use the same effect when the scene buffer is HDR. Ungraded HDR exports keep their original path.

The shader measures light at quarter resolution before grain and UI. Overlapping windows share each light by its energy and position, without keeping a previous frame. An additive draw builds the optical images at half resolution. The existing finishing pass combines them in linear light before grading. Its exposure meter is shared when active. See `build/Reflections.png` after running the Unity checks.

### Advanced optics

Advanced optics adjusts reflector crossover, ray thresholds and length, shimmer speed and exhaust heat. Real diffraction also depends on blades and supports. See [starburst imaging research](https://www.nature.com/articles/s41598-018-34400-z).

## Light and exposure

Relative light equals (5.6 / f-number)² × (500 / shutter denominator). Manual linear brightness multiplies this by ISO / 100 and 2 raised to EV. Compensation offsets aperture and shutter brightness changes while photon counts still vary.

The 18% gray noise estimate is standard deviation as a percentage of signal, calculated from lens and sensor settings without scanning the image. Shadows have higher relative noise. Clipping, filter exposure, grain and tone mapping affect the result.

## Test shots

1. Use **Autofocus** and **Soft focus** for about a 1.2-pixel blur diameter. Full frame at 3840 pixels and f/5.6 gives about +63 µm. Recalculate after format, aperture or resolution changes.
2. Disable automatic filter exposure and tone mapping. ISO 100 to 200 doubles unclipped linear RGB. Changing 1/500 to 1/1000 s in manual mode restores brightness. Enable sensor noise to see the signal change.
3. Set crosswind from −40 to +40 m/s and try diffraction softness. The model uses 550 nm and the [first Airy minimum](https://www.edmundoptics.com/knowledge-center/application-notes/imaging/limitations-on-resolution-and-contrast-the-airy-disk/), skipping negligible effects. Slow shutters smooth turbulence. Filter motion blur handles vessel trails.

Large defocus alone needs an auxiliary image at one quarter of each dimension. Focused and trimmed regions retain source resolution. ISO gain shares the optics pass, which is skipped with all image effects off and gain at unity.

![Focus and turbulence checks in Unity](FocusViews.png)

The top row compares focus, +90 µm trim and a 350 m subject with focus locked at 1 km. The lower row compares 1/8000 s, 1/15 s and foreground occlusion using synthetic depth.

## Long lenses

Start at 600–1000 mm, f/5.6 and turbulence 1. For returns try [fixed tracking](director.md). Visual references include [long-lens tracking](https://www.youtube.com/watch?v=dpxB1S-ohEU&t=399s) and [return footage](https://www.youtube.com/watch?v=dpxB1S-ohEU&t=1610s) from Everyday Astronaut and Cosmic Perspective. Videos are external.

The model integrates an exponential refractive-index structure constant along the camera path. It estimates 550 nm blur from the [Fried parameter](https://academic.oup.com/mnras/article/436/3/1968/2907738) and [seeing angle](https://academic.oup.com/mnras/article/529/3/2208/7617711). Three noise layers at different velocities drive local distortion and softening. Sea-level strength is 2 × 10⁻¹⁴ m⁻²ᐟ³ with scale height 1/32 of atmospheric height, capped at 2400 m. A horizontal 1 km shot at standard pressure, 1000 mm and 1920 pixels gives about 1.92 pixels. Noise textures allocate on demand.

Following [launch and recovery footage](https://www.youtube.com/watch?v=yxv_kP5ci2k), ReCam treats distant air and nozzle heat separately. Active thrust forms a combined expanding plume scaled by pressure and projected size. Depth protects foreground objects. Individual nozzles, separated vessels and layer winds are approximations. Transparent clouds, flames and distant camera geometry may lack usable depth.

## Compatibility and restoration

- ReAtmo retains the photosphere, clouds and occlusion. ReCam adjusts in-memory solar flare styles. Reflectors suppress solar ghosts, colored halos, streaks and filter chromatic aberration. Enable diffraction in ReAtmo to see solar rays.
- Bright pixels no longer generate starbursts. While camera simulation is active, ReCam also suppresses sharp rays on ReAtmo vessel lamps and leaves their glow intact. ReCam restores the lamp settings on exit. The engine flare is independent.
- On shutdown or scene exit, ReCam restores fields it still owns. Reflection detects incompatible layouts and logs a fallback without changing ReAtmo files.
- Without active ReAtmo flares, the stock path handles the primary star using celestial occlusion and centre depth. Partial eclipses are approximate.
- Camera Tools retains projection control. ReCam infers focal length from the current view on a copy, preserving the manual setting. Stopping releases projection changes.

## Verification

```powershell
dotnet build Tests/Optics/OpticsTests.csproj -c Release
& .\Tests\Optics\bin\Release\net472\OpticsTests.exe 'E:\SteamLibrary\steamapps\common\Kerbal Space Program'
```

Omit the game path for optics math alone. Supply it for optional assembly checks with temporary flare styles, or specify another ReAtmo.dll as the second argument. Standalone Unity renders synthetic scenes and writes `build/Optics.png`. Verify occlusion, staging and mod interactions in flight.
