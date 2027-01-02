# Shot editor

## Film the one-minute example

1. In external flight, press **Alt + F8** and select **Shot editor**. Leave the drone, cockpit, Camera Tools, and replay preview before starting a move.
2. The editor opens with a 60-second shot. Use **Play** to try it. Press **F7** to pause or resume the move and **F6** to stop it. The flight itself continues.
3. For game audio, check **Record game audio** in **Replay** first. Return to **Shot editor** and click **Play and record**. ReCam starts moving and recording together. Let the move finish, or press **F6** to finish early. The Replay tab shows recording and MP4 export progress.

This records the actual view. To pick a different angle after the flight, record a flight trajectory first and use the reshoot tools. The [recording guide](recording-quickstart.md) explains the two workflows.

## Build a move

Choose **Blocks**. Each colored row describes one step. Select a row to adjust its numbers below the list. Drag a slider, hold Shift for fine adjustments, or type an exact number. Each slider has its own reset button.

- Drag a row by the dots at its left, or use **↑** and **↓** to reorder it. **Start** stays at the top.
- Click a **+** button to insert a step after the selected row. Click **×** to remove a step. Use **Revert edits** to undo the most recent edit.
- Select a step to inspect its endpoint, or drag across the colored time strip. The readout shows time, orbit angle, pitch, distance, and focal length. This lets you inspect the path without moving the flight camera.
- **Apply path** copies the result to the camera move tab. **Import path** brings the current path into the editor as absolute poses. **Example 60 s** restores the example.

## Write a shot

Switch to **Code** to edit the same sequence as text. The example holds the opening view, sweeps around the vessel, raises the camera, moves closer, tightens the lens, and eases out to a wider final pose.

```text
start 0 12 125 50
hold 3
orbit 20 100
pitch 6 8
dolly 8 -45
zoom 6 30
move 14 180 10 160 60
hold 3
```

| Instruction | Result |
| --- | --- |
| `start yaw pitch distance focal` | Sets the first pose at zero seconds. |
| `orbit seconds degrees` | Adds a signed angle around the vessel. |
| `pitch seconds degrees` | Adds a signed elevation angle. |
| `dolly seconds metres` | Moves closer with a negative value or farther away with a positive one. |
| `zoom seconds mm` | Changes the focal length by a signed number of millimetres. |
| `hold seconds` | Keeps the same pose relative to the vessel. |
| `move seconds yaw pitch distance focal` | Transitions to an absolute pose, changing all four values together. |

Time values are durations. Angles are in degrees, distance in metres, and focal length in millimetres. For example, `zoom 6 30` takes six seconds to go from 50 mm to 80 mm. Reordering relative steps changes where the next step begins.

Write one command per line. Use spaces or commas between values and a decimal point for fractions. The editor accepts Chinese command names and comments beginning with `#` or `//`. Switching tabs preserves source formatting. Editing a block regenerates the text in standard command form and removes comments. **Copy** puts the script on the clipboard.

The editor accepts 2–32 commands including the starting pose, up to 8,192 characters and 0.5–300 seconds in total. Every step after the start needs a positive duration. Keep each resulting pose within ±3,600° yaw, ±89° pitch, 2–60,000 m distance, and 8–2,000 mm focal length. Correct any numbered error before playing the path.

## Keep a script

In **Library**, enter an optional name and select **Save a copy**. ReCam creates a timestamped UTF-8 `.recam` file in **ReCam/Shots** under the game folder. Click a filename to load it. The refresh button updates the list after you copy a file into the folder. You can save an unfinished script, leave the scene, and load it later. ReCam interprets only the camera commands listed above. It needs no network connection or API key.
