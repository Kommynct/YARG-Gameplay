using UnityEngine;

namespace YARG.Themes
{
    // Carried by generated prefabs without changing the packaged SustainLine layout.
    internal sealed class GuitarSustainStyle : MonoBehaviour
    {
        public float Width;
        public float Height;
        public float Crown;
        public Texture2D Texture;
        public Material RibbonMaterial;
        public MeshRenderer EndCap;
        public bool Flat;
        public bool UseOpenAccent;
        public float HeldEmission = 3f;
        public float HeadInset;
        public float TailWidthRatio = 1f;
        public bool NormalizeTexture;
    }
}
