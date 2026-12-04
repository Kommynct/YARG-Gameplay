using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using YARG.Helpers.Authoring;

namespace YARG.Themes
{
    // WARNING: Changing this could break themes or venues!
    //
    // Changing the serialized fields in this file will result in older themes
    // not working properly. Only change if you need to.

    public class ThemeFret : MonoBehaviour
    {
        private const float FRET_SIZE = 2f / 5f;

        [Space]
        [SerializeField]
        private MeshMaterialIndex[] _coloredMaterials;
        [SerializeField]
        private MeshMaterialIndex[] _innerMaterials;

        // Secondary half materials (for 6-fret dual-half frets)
        [Space]
        [SerializeField]
        private MeshMaterialIndex[] _secondaryColoredMaterials;
        [SerializeField]
        private MeshMaterialIndex[] _secondaryInnerMaterials;

        [field: Space]
        [field: SerializeField]
        public EffectGroup HitEffect { get; private set; }
        [field: SerializeField]
        public EffectGroup OpenHitEffect { get; private set; }
        [field: SerializeField]
        public EffectGroup MissEffect { get; private set; }
        [field: SerializeField]
        public EffectGroup OpenMissEffect { get; private set; }
        [field: SerializeField]
        public EffectGroup SustainEffect { get; private set; }
        [field: SerializeField]
        public EffectGroup PressedEffect { get; private set; }

        // Secondary half press effect
        [field: Space]
        [field: SerializeField]
        public EffectGroup SecondaryPressedEffect { get; private set; }

        [field: Space]
        [field: SerializeField]
        public Animator Animator { get; private set; }

        private void OnDrawGizmos()
        {
            Gizmos.color = Color.green;
            Gizmos.DrawWireCube(transform.position, new Vector3(FRET_SIZE, 0f, FRET_SIZE));
        }

        /// <summary>
        /// Warning! This can be slow. Cache values if needed repeatedly.
        /// </summary>
        public IEnumerable<Material> GetColoredMaterials()
        {
            return _coloredMaterials.Select(i => i.Mesh.materials[i.MaterialIndex]);
        }

        /// <summary>
        /// Warning! This can be slow. Cache values if needed repeatedly.
        /// </summary>
        public IEnumerable<Material> GetInnerColoredMaterials()
        {
            return _innerMaterials.Select(i => i.Mesh.materials[i.MaterialIndex]);
        }

        /// <summary>
        /// Warning! This can be slow. Cache values if needed repeatedly.
        /// </summary>
        public IEnumerable<Material> GetSecondaryColoredMaterials()
        {
            return _secondaryColoredMaterials?.Select(i => i.Mesh.materials[i.MaterialIndex]) ?? System.Linq.Enumerable.Empty<Material>();
        }

        /// <summary>
        /// Warning! This can be slow. Cache values if needed repeatedly.
        /// </summary>
        public IEnumerable<Material> GetSecondaryInnerColoredMaterials()
        {
            return _secondaryInnerMaterials?.Select(i => i.Mesh.materials[i.MaterialIndex]) ?? System.Linq.Enumerable.Empty<Material>();
        }

        internal void HideFretGeometry()
        {
            foreach (var renderer in GetComponentsInChildren<MeshRenderer>(true))
            {
                if (renderer.GetComponentInParent<EffectGroup>() == null)
                {
                    renderer.enabled = false;
                }
            }
            _coloredMaterials = System.Array.Empty<MeshMaterialIndex>();
            _innerMaterials = System.Array.Empty<MeshMaterialIndex>();
        }

        internal void TransformFretGeometry(Vector3 scale, Vector3 offset, Vector3 rotation)
        {
            foreach (var renderer in GetComponentsInChildren<MeshRenderer>(true))
            {
                if (renderer.GetComponentInParent<EffectGroup>() != null || renderer.transform == transform) continue;
                renderer.transform.localScale = Vector3.Scale(renderer.transform.localScale, scale);
                renderer.transform.localPosition += offset;
                renderer.transform.localRotation *= Quaternion.Euler(rotation);
            }
        }

        public void SetBreMode(bool breMode)
        {
            HitEffect.SetBreMode(breMode);
        }
    }
}