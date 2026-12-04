using UnityEngine;

namespace YARG.Themes
{
    // Keep runtime-only fields off ThemeNote. Older bundles serialize its original layout.
    internal sealed class GuitarNoteStyle : MonoBehaviour
    {
        public MeshRenderer Renderer;
        public string[] Slots;
        public float Emission;
    }
}
