using System;
using UnityEngine;
using UnityEngine.LowLevel;
using FixedPhase = UnityEngine.PlayerLoop.FixedUpdate;

namespace ReCam.PauseSupport
{
    // Keep Unity's fixed-step clock consuming ticks, but skip the work in those
    // ticks (including KSP's Planetarium, PhysX and WaitForFixedUpdate). Removing
    // the clock itself can leave a backlog. Render time and warp stay untouched.
    internal sealed class PhysicsPause
    {
        PlayerLoopSystem[] saved;
        internal bool Active => saved != null;

        static void Idle() { }

        internal bool Freeze()
        {
            if (Active) return true;
            var loop = PlayerLoop.GetCurrentPlayerLoop();
            var phases = loop.subSystemList;
            if (phases == null) return false;
            int index = Array.FindIndex(phases, phase => phase.type == typeof(FixedPhase));
            if (index < 0) return false;
            var tasks = phases[index].subSystemList;
            if (tasks == null || !Array.Exists(tasks, task => task.type == typeof(FixedPhase.ScriptRunBehaviourFixedUpdate))
                || !Array.Exists(tasks, task => task.type == typeof(FixedPhase.PhysicsFixedUpdate))) return false;

            phases[index].subSystemList = new[] {
                new PlayerLoopSystem { type = typeof(PhysicsPause), updateDelegate = Idle }
            };
            PlayerLoop.SetPlayerLoop(loop);
            saved = tasks;
            return true;
        }

        internal void Resume()
        {
            if (!Active) return;
            // Re-read the current loop so other mods' changes to it survive.
            var loop = PlayerLoop.GetCurrentPlayerLoop();
            var phases = loop.subSystemList;
            int index = phases == null ? -1 : Array.FindIndex(phases, phase => phase.type == typeof(FixedPhase));
            var tasks = index < 0 ? null : phases[index].subSystemList;
            int marker = tasks == null ? -1 : Array.FindIndex(tasks, task => task.type == typeof(PhysicsPause));
            if (marker >= 0)
            {
                var restored = new PlayerLoopSystem[tasks.Length - 1 + saved.Length];
                Array.Copy(tasks, restored, marker);
                Array.Copy(saved, 0, restored, marker, saved.Length);
                Array.Copy(tasks, marker + 1, restored, marker + saved.Length, tasks.Length - marker - 1);
                phases[index].subSystemList = restored;
                PlayerLoop.SetPlayerLoop(loop);
            }
            else Debug.LogWarning("[ReCam] EasyPause: Another component replaced the fixed update loop.");
            saved = null;
        }
    }
}
