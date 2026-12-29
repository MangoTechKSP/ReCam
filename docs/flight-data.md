# Recording and reshooting a flight

In external flight view, open **Replay → Reshoot flight**, check **Record game audio** and select **Record flight path**. Wait at least two physics updates before **Stop and save**. This records positions and poses for new shots. A flat video retains only the original view.

Once a flight recording is running, you can enter the cockpit and use **Stop and save** there or return to external flight. Switching views keeps the same trajectory and audio timeline. Use [video capture](replay.md) to keep the actual cockpit image. Reshooting and camera moves require external view.

Return to the same celestial body, preferably near the original location with the same parts installed. Vessel, trajectory and telemetry overlays appear in the output when enabled. From left to right the strip shows replay time, altitude in metres, surface speed in m/s and focal length in mm.

![Telemetry strip in the output](FlightHud.png)

## Recording camera moves during playback

1. Select a flight or use the latest track. Stop Camera Tools and select **Preview reshoot**. ReCam waits for KSP to pause live flight. On exit it releases only the pause it initiated.
2. Scrub or step by frame. Mark the in point and choose playback and export speed. Set **Move duration (s)** or mark the out point directly. Reset beside the duration extends the move to the end of the recording. Reset beside the in and out points restores the entire flight.
3. **F6** or **Record camera move** starts at the in point. Press **F7** to pause and reframe, then press it again to resume. The toolbar and [built-in EasyPause](replay.md) also control playback.
4. Reaching the out point saves the move. **F6**, **Finish take** or **Esc** saves a partial move. If too short, play further first. **Discard take** restores the original framing. Return to the in point to review.
5. Open **Camera takes** to load `CameraTakes/camera-*.csv`. Restore the previous view if needed. **Save camera setup** writes the default edit to `camera.csv`.

The duration field and recording counter use seconds of finished video. Pausing to reframe adds no time. With an in point of 10 seconds and a speed of 0.25×, setting an 8-second move puts the out point at 12 seconds. Changing speed afterward keeps both points fixed and updates the displayed duration. The maximum is the remaining flight time divided by the selected speed.

Moves store camera parameters at track times. Stationary samples merge. At 2048 samples the recorder simplifies intermediate points while preserving turns, pauses and mode changes. Split long or fast moves into sections. Esc ends an active take before it exits preview.

## Camera controls

| Mode | Controls |
| --- | --- |
| Free orbit | Right-drag around the target relative to local north and the horizon. Scroll for distance. Enter offsets in metres under camera position. |
| Vessel follow | Follow body orientation. Choose nose, tail or side. |
| Flyby | Track from a station based on the in point. Relocate after the selected distance or set zero to stay fixed. |
| Drone | Hold the right mouse button outside the panel. Move with WASD, descend with Q and climb with E. Mouse motion steers. The camera moves independently from the in point even if the vessel leaves view. |
| Forward | Look ahead from the nose. Adjust position, aim and roll. This external view has no cockpit model. |

Shift-scroll or type to change focal length. Drone and forward views take plain scrolling for zoom. Shift-drag for precision and reset each slider separately.

For manual animation, frame the first shot, click **Add or update**, move forward and add another key. Matching modes interpolate smoothly. Mode changes or a hard cut on the next key switch instantly. Click a time to edit it. Import maps the current [Motion](director.md) path across the trim range.

Offline rendering positions the camera at each target time. Submit 1–4 frames per batch (default 1). CPU compression uses automatic or 1–4 workers, bounded by buffers and processors. One writer orders frames and indexes. A full queue stalls rendering to preserve timing.

### Full-quality playback and slow motion

Set speed from 0.05× to 5×. Saving the setup stores it. Older files use 1×. The 4K120 full-resolution and Dolby Vision presets enable full-quality playback. **Render in Dolby Vision** selects the latter, returns to the in point and opens offline rendering. Review frame count, duration, disk estimate and [encoder requirements](movies.md) before exporting. For HDR10, disable automatic RPU generation and export HEVC. Stay in flight until done or cancel.

Full quality renders at target resolution and fits the window. Position and orientation interpolate between physics samples. Each update advances at most one target frame. Disable it for a lighter preview up to 720p without changing the export. At 0.25× and 120 fps, a frame advances 1/480 second of flight and plays for 1/120 second. Find output under `Renders/take-…/`.

The original `audio.wav` preserves the recorded mix regardless of angle. Preview pitch follows speed. Export trims from the in point and retimes while preserving pitch. Older flights without audio remain silent.

### Pulling focus

Enable physical depth of field. Enter foreground focus and add a key. Move forward, lock focus to the vessel and add a second key. Keep depth of field enabled at both ends, use the same camera mode and disable hard cuts. Focus interpolates in reciprocal distance.

Keyed focus works in SDR and HDR. Camera simulation adds exposure, diffraction and wind. Heat uses recorded thrust and current atmosphere. Shimmer follows clip time and stops while paused. Pixel blur varies with resolution for the same trim.

## What the track stores

- Each physics update samples the active vessel at universal time. Duplicate timestamps are skipped. Switching vessel or body, moving backward in time or packing the vessel ends the segment.
- Double-precision body-fixed coordinates survive floating-origin changes. Playback uses current body position and rotation, shape-preserving cubic position interpolation and quaternion spherical interpolation.
- Visible rigid meshes are captured at start and when part count, root or control point changes. Layouts switch at their recorded times. A byte per engine stores thrust fraction for approximate nozzle plumes. The trajectory uses up to 512 vertices.
- In-session playback reuses cached meshes and materials. Reloading resolves parts by name and mesh index. During rendering ReCam temporarily hides and restores the live vessel and effects. Playback leaves the real craft and save in place.

## Files and recovery

Back up the entire `ReCam/Flights/flight-…/` directory under KSP, including `flight.bin`, `audio.wav`, `CameraTakes/`, `camera.csv` and `title.txt`. Export `telemetry.csv` for times, zero-based layout indexes, body-fixed positions, quaternions, altitude, surface speed and engine thrust percentages. Local +Z points along the control-point nose and +Y along its negative forward axis.

## Limits

Only the recorded active vessel is tracked. Detached debris, other craft, animations without part-count changes, skinning, complex plumes, smoke and per-frame materials are not fully captured. Part variants and mod changes can affect old shots. Weather, lighting, terrain detail and loading range depend on the current scene.
