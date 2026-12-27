using UnityEngine;

namespace ReCam
{
    public sealed partial class ReCamScene
    {
        // KSP can fire EveryScene several times during one editor load. The
        // first supported instance owns all UI, callbacks and settings until
        // its actual destruction, including across a temporary disable.
        static ReCamScene owner;

        void Start()
        {
            string scene=CurrentScene();
            if(scene==null || owner)
            {
                enabled=false;
                Destroy(this);
                return;
            }
            owner=this;
            try { Initialize(scene); }
            catch
            {
                enabled=false;
                Destroy(this);
                throw;
            }
        }

        void OnDestroy()
        {
            // Destroy is deferred. A discarded copy must not release the live owner.
            if(!ReferenceEquals(owner,this)) return;
            owner=null;
            Shutdown();
        }
    }
}
