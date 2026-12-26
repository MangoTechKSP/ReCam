using UnityEngine;

namespace ReCam
{
    // Unity calls this component on the audio thread. The original mix is read-only.
    public sealed class GameAudioTap : MonoBehaviour
    {
        internal volatile PcmCapture Capture;
        void OnAudioFilterRead(float[] data,int channels) => Capture?.Feed(data,channels);
        void OnDestroy() { Capture=null; }
    }
}
