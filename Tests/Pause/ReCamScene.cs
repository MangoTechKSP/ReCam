using UnityEngine;

namespace ReCam
{
    // Run the plugin's SceneLifetime.cs under Unity with KSP services stubbed.
    public sealed partial class ReCamScene : MonoBehaviour
    {
        internal static int Initializations, Cleanups;
        internal static string SimulatedScene;
        internal readonly ToolbarLayout Bar = new ToolbarLayout();
        static string CurrentScene() => SimulatedScene;

        void Initialize(string scene)
        {
            Initializations++;
            Bar.Arrange(1920,1080,31,1);
        }

        void Shutdown()
        {
            Cleanups++;
            Bar.Dispose();
        }
    }
}
