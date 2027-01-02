# Record a flight and make an MP4

Open **Alt + F8 → Replay** before the maneuver. Choose what you want to keep.

| Goal | Tab | What happens during playback |
| --- | --- | --- |
| Keep the camera image, including the original lighting and effects | **Video capture** | Live flight continues. The recorded angle is fixed. |
| Change the camera angle later or render a 4K slow-motion shot | **Reshoot flight** | The preview pauses live flight and reconstructs the recorded vessel. |

Both modes can record game audio. MP4 export requires [FFmpeg](movies.md). Folders below are relative to the KSP installation.

## Make a short video

1. In **Video capture**, enable **Record game audio**. Select **Recommended settings** for up to 1080p, 30 fps and JPG 98. This applies the settings without starting the recording.
2. Press **Start recording** and fly for ten seconds. ReCam captures the main camera without the KSP interface. The panel can stay open.
3. Press **Stop and export MP4**. Wait for recording and encoding to finish, then choose **Open folder**. Look for `ReCam/take-…/ReCam-….mp4`. The quick export uses the recorded dimensions and selected capture rate at normal speed. It keeps the source frames and skips motion interpolation.
4. To check the shot in KSP, select **Play from start**. Press **Esc** to return to the live view. **Your vessel keeps flying while you watch.**

For slow motion, custom frame rates or upscaling, use **Stop and save**, set the playback speed and export options, then press the MP4 export button. A saved take contains individual frames until you export it. If you see dropped frames, try 720p or a lower capture rate. [More about video capture](replay.md)

## Change the angle after landing

1. In external flight view, select **Reshoot flight → Record flight path** before the maneuver. Afterward, press **Stop and save**. Use **Flight recordings** to open an earlier flight on the same celestial body.
2. Choose **Preview reshoot**. Live flight pauses. Press **F7** to play or pause the recorded motion. In **Camera view**, set the in and out points and the playback speed. At **0.25×**, two seconds of flight become eight seconds of video.
3. Right-drag outside the panel to turn the camera. In **Free camera**, scroll to change distance or hold **Shift** and scroll to change focal length. In **Drone**, hold the right mouse button and use **WASD** to move and **Q/E** to descend or climb.
4. For a moving shot, press **F6** to record camera movement from the in point. Use **F7** to pause for adjustments, then press **F6** to finish. Skip this step for a fixed angle.
5. Select **Offline render → 4K 120 · Full resolution**. Check the frame count and free disk space, then choose **Export MP4 / H.264**. Wait for encoding to finish before leaving the preview. The result is in `ReCam/Flights/flight-…/Renders/take-…/ReCam.mp4`.

Test a short segment first. A native offline render draws each output frame even when the game runs slowly. The flight path stores the active vessel and its motion. Weather, debris, smoke and engine effects may differ from the original flight. [Reshoot controls and limits](flight-data.md)
