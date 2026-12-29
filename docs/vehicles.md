# ReVehicles integration

ReCam 1.0.13 discovers the public global type below once during flight initialization. Neither plugin needs an assembly reference to the other. Use static properties for allocation-free state reads. Public static Boolean fields are also accepted.

```csharp
public static class ReVehiclesBridge
{
    public static bool Available { get; }
    public static bool CabinActive { get; }
    public static void TogglePanel() { /* Toggle the active aircraft panel. */ }
    public static void OpenTutorial() { /* Open the active aircraft tutorial. */ }
}
```

Return true for `Available` only when the active aircraft owns the controls. Resolve the current aircraft again when an action runs. ReCam dispatches one action on the next Update, outside IMGUI layout and repaint. A bridge exception disables that binding so the rest of ReCam remains usable.

The aircraft and book icons appear before Settings. They do not change the saved tab mask. Map view, video playback, reshoot preview and non-flight scenes hide them. A vehicle change that removes the buttons cancels pending clicks.

### Cockpit switching

The camera menu in ReCam 1.0.14 works independently of the plane and book icons. A bridge can optionally expose `public static bool SetCabinActive(bool active)`. Open the captain's seat for true, close the cabin and release its locks for false, and return true on success. Update `CabinActive` synchronously.

For the ReVehicles 0.0.1 bridge, ReCam checks the signatures of the captain and exit operations on the existing cabin controller. It invokes them only on a view selection. If the entry point is unavailable, a crewed vessel can still use stock IVA. Neither ReVehicles nor ReCivil is required for external or drone view.

## Camera and input ownership

Keep the walkthrough camera disabled for automatic rendering, assign its own render texture and call `Camera.Render()` from the aircraft plugin. ReCam neither attaches image effects to that camera nor changes its projection. ReCam stops active directed moves, suspends external lens overrides and ignores F6/F7 in the independent cabin. The external lens setting returns on exit. The cabin is drawn as UI and is excluded from ReCam's world-camera video.

On the Unity main thread, read `public static bool ReCam.ToolbarApi.BlocksVehicleInput { get; }`. The reflection getter is `get_BlocksVehicleInput`. In Update and OnGUI the property reports drone control, full-screen playback, reshoot preview, ReCam pointer capture or active text editing. When true, skip vehicle input and hit testing for that frame or GUI event. Keep the cabin open. A passive guide line does not claim the pointer. Only release input locks owned by your own plugin.

## Explicit registration

If automatic discovery is unsuitable, the following method on `ReCam.ToolbarApi` takes priority over the discovered bridge.

```csharp
public static Action AttachVehicles(Func<bool> available, Func<bool> cabinActive,
    Action togglePanel, Action openTutorial)
```

Find the type in the loaded ReCam assembly, cache its public static method and pass the four delegates in order. Invoke the returned cleanup action when the owner unloads. Repeated cleanup is safe. A stale cleanup cannot remove a newer registration. Removing the override restores automatic discovery. The standard bridge requires no explicit registration or cleanup.
