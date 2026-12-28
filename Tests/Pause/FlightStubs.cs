// Standalone Unity fixture only. No game assemblies, executable or save data.
using System;
using System.Collections.Generic;
using UnityEngine;

class KSPAddon : Attribute
{
    public enum Startup { Flight }
    public KSPAddon(Startup startup, bool once) { }
}
static class KSPUtil { public static string ApplicationRootPath => System.IO.Path.GetDirectoryName(UnityEngine.Application.dataPath); }
static class FlightGlobals { public static bool ready = true; }
static class FlightDriver { public static bool Pause; }
enum GameScenes { FLIGHT, SPACECENTER }
static class HighLogic { public const GameScenes LoadedScene = GameScenes.FLIGHT; }
namespace KSP.Localization { static class Localizer { public static string CurrentLanguage = "zh-cn"; } }
namespace TMPro { class TMP_InputField : MonoBehaviour { } }

static class GameEvents
{
    public class Signal
    {
        Action handlers;
        public void Add(Action action) => handlers += action;
        public void Remove(Action action) => handlers -= action;
        public void Fire() => handlers?.Invoke();
    }
    public class SceneSignal
    {
        Action<GameScenes> handlers;
        public void Add(Action<GameScenes> action) => handlers += action;
        public void Remove(Action<GameScenes> action) => handlers -= action;
        public void Fire() => handlers?.Invoke(GameScenes.SPACECENTER);
    }
    public static Signal onHideUI = new Signal(), onShowUI = new Signal(),
        onGUIApplicationLauncherReady = new Signal(), onGUIApplicationLauncherDestroyed = new Signal();
    public static SceneSignal onGameSceneLoadRequested = new SceneSignal();
}

[Flags]
enum ControlTypes : ulong
{
    None = 0, PAUSE = 64, CAMERACONTROLS = 1024, TIMEWARP = 2048, QUICKLOAD = 32768,
    VESSEL_SWITCHING = 65536, APPLAUNCHER_BUTTONS = 0x2000000000000, MAP_UI = 0x10000000000000,
    TARGETING = 0x80000000000000, TWEAKABLES = 0x800000000001000,
    ALL_SHIP_CONTROLS = ~(PAUSE | CAMERACONTROLS | TIMEWARP | MAP_UI | TARGETING | VESSEL_SWITCHING | QUICKLOAD),
    KEYBOARDINPUT = 0x47073e0ffffeffd
}
static class InputLockManager
{
    public static Dictionary<string,ulong> lockStack = new Dictionary<string,ulong>();
    public static void SetControlLock(ControlTypes controls, string id) => lockStack[id] = (ulong)controls;
    public static void RemoveControlLock(string id) => lockStack.Remove(id);
    public static bool IsAllLocked(ControlTypes mask)
    {
        foreach (var controls in lockStack.Values) mask &= ~(ControlTypes)controls;
        return mask == ControlTypes.None;
    }
}

namespace KSP.UI.Screens
{
    class ApplicationLauncherButton : MonoBehaviour
    {
        public Texture Icon;
        public Action Open, Close;
        public void SetTexture(Texture icon) => Icon = icon;
        public void SetTrue(bool call) { if (call) Open(); }
        public void SetFalse(bool call) { if (call) Close(); }
    }
    class ApplicationLauncher : MonoBehaviour
    {
        public enum AppScenes { FLIGHT=1, MAPVIEW=2 }
        public static ApplicationLauncher Instance;
        public static bool Ready => Instance;
        public ApplicationLauncherButton Button;
        public ApplicationLauncherButton AddModApplication(Action open, Action close, Action a, Action b, Action c, Action d, AppScenes scenes, Texture icon)
        {
            Button = gameObject.AddComponent<ApplicationLauncherButton>();
            Button.Open = open; Button.Close = close; Button.Icon = icon; return Button;
        }
        public void RemoveModApplication(ApplicationLauncherButton button) { Destroy(button); Button = null; }
    }
}

namespace ReCam.PauseSupport
{
    static class Application { public static bool isFocused = true; }
    static class Input
    {
        public static KeyCode key, modifier;
        public static Vector3 mousePosition => Vector3.zero;
        public static bool anyKeyDown => key != KeyCode.None;
        public static bool GetKeyDown(KeyCode k) => k == key;
        public static bool GetKey(KeyCode k) => k == key || k == modifier;
        public static bool GetKeyUp(KeyCode k) => false;
    }
}
