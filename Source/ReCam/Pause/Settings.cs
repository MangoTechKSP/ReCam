using System;
using System.IO;
using UnityEngine;

namespace ReCam.PauseSupport
{
    internal sealed class Settings
    {
        internal const KeyCode Default = KeyCode.Pause;
        internal KeyCode Key = Default;
        internal EventModifiers Modifiers;
        internal int Language = 2; // English, unless a saved preference overrides it.
        const EventModifiers Allowed = EventModifiers.Shift | EventModifiers.Control | EventModifiers.Alt;

        internal string Shortcut =>
            ((Modifiers & EventModifiers.Control) != 0 ? "Ctrl+" : "") +
            ((Modifiers & EventModifiers.Alt) != 0 ? "Alt+" : "") +
            ((Modifiers & EventModifiers.Shift) != 0 ? "Shift+" : "") +
            (Key >= KeyCode.Alpha0 && Key <= KeyCode.Alpha9 ? ((int)Key - (int)KeyCode.Alpha0).ToString() : Key.ToString());

        internal static bool Bindable(KeyCode key) =>
            (key > KeyCode.None && key < KeyCode.Numlock || key == KeyCode.Break)
            && key != KeyCode.Escape && key != KeyCode.F2 && key != KeyCode.F5 && key != KeyCode.F9
            && Enum.IsDefined(typeof(KeyCode), key);

        internal static EventModifiers Held()
        {
            EventModifiers flags = 0;
            if (Input.GetKey(KeyCode.LeftControl) || Input.GetKey(KeyCode.RightControl)) flags |= EventModifiers.Control;
            if (Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift)) flags |= EventModifiers.Shift;
            if (Input.GetKey(KeyCode.LeftAlt) || Input.GetKey(KeyCode.RightAlt)) flags |= EventModifiers.Alt;
            return flags;
        }

        internal bool Pressed() =>
            (Input.GetKeyDown(Key) || (Key==KeyCode.Pause && Input.GetKeyDown(KeyCode.Break)) ||
             (Key==KeyCode.Break && Input.GetKeyDown(KeyCode.Pause))) && Modifiers == Held();

        internal bool Load(string path)
        {
            try
            {
                if (!File.Exists(path)) return false;
                foreach (string line in File.ReadAllLines(path))
                {
                    var pair = line.Split('=');
                    if (pair.Length != 2) continue;
                    string value = pair[1].Trim();
                    switch (pair[0].Trim())
                    {
                        case "key":
                            if (Enum.TryParse(value, true, out KeyCode key) && Bindable(key)) Key = key;
                            break;
                        case "modifiers":
                            if (Enum.TryParse(value, true, out EventModifiers mods)) Modifiers = mods & Allowed;
                            break;
                        case "language":
                            Language = Math.Max(0, Array.IndexOf(Words.Codes, value));
                            break;
                    }
                }
                return true;
            }
            catch (Exception ex) { Debug.LogWarning("[ReCam] EasyPause: Settings load failed. " + ex.Message); return false; }
        }

        internal void Save(string path)
        {
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(path));
                File.WriteAllLines(path, new[] {
                    "key = " + Key, "modifiers = " + Modifiers, "language = " + Words.Codes[Language]
                });
            }
            catch (Exception ex) { Debug.LogWarning("[ReCam] EasyPause: Settings save failed. " + ex.Message); }
        }
    }
}
