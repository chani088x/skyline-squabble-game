using UnityEngine;

namespace SkylineSquabble.App
{
    /// <summary>The Boot scene's only job: make the session object and load the game behind the loading screen.</summary>
    public sealed class BootLoader : MonoBehaviour
    {
        void Start()
        {
            AppSession.Current.Load(AppSession.MainScene);
        }
    }
}
