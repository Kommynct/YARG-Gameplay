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

        internal void UseEffectsFrom(ThemeFret source, bool hitOnly = false)
        {
            var root = new GameObject("Selected fret effects").transform;
            root.SetParent(transform, false);
            var copies = new Dictionary<EffectGroup, EffectGroup>();

            HitEffect = Copy(HitEffect, source.HitEffect);
            OpenHitEffect = Copy(OpenHitEffect, source.OpenHitEffect);
            if (!hitOnly)
            {
                MissEffect = Copy(MissEffect, source.MissEffect);
                OpenMissEffect = Copy(OpenMissEffect, source.OpenMissEffect);
                SustainEffect = Copy(SustainEffect, source.SustainEffect);
                PressedEffect = Copy(PressedEffect, source.PressedEffect);
            }

            EffectGroup Copy(EffectGroup old, EffectGroup effect)
            {
                if (effect == null) return old;
                if (old != null) old.gameObject.SetActive(false);
                if (copies.TryGetValue(effect, out var copy)) return copy;

                copy = Instantiate(effect, root);
                Transform original = effect.transform;
                Transform sourceRoot = source.transform;
                copy.transform.localPosition = sourceRoot.InverseTransformPoint(original.position);
                copy.transform.localRotation = Quaternion.Inverse(sourceRoot.rotation) * original.rotation;
                var sourceScale = sourceRoot.lossyScale;
                var scale = original.lossyScale;
                copy.transform.localScale = new Vector3(
                    sourceScale.x == 0f ? scale.x : scale.x / sourceScale.x,
                    sourceScale.y == 0f ? scale.y : scale.y / sourceScale.y,
                    sourceScale.z == 0f ? scale.z : scale.z / sourceScale.z);
                copies.Add(effect, copy);
                return copy;
            }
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