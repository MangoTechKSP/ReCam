[assembly:System.Runtime.CompilerServices.InternalsVisibleTo("Assembly-CSharp")]
namespace ReCam
{
    public static class ToolbarProbe
    {
        public static bool Attached => ToolbarApi.TogglePause != null;
        public static bool Frozen => ToolbarApi.IsPaused();
        public static string Hint => ToolbarApi.PauseHint();
        public static void Click() => ToolbarApi.TogglePause();
    }
}
