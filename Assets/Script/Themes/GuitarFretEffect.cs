using System;
using UnityEngine;

namespace YARG.Themes
{
    [Serializable]
    internal struct GuitarFretEffect
    {
        private static readonly int BaseColor = Shader.PropertyToID("_Color");
        private static readonly int ParticleColor = Shader.PropertyToID("_BaseColor");
        private static readonly int EmissionColor = Shader.PropertyToID("_EmissionColor");

        public MeshRenderer Renderer;
        public ParticleSystem Particles;
        public bool Override;
        public bool Disabled;
        public bool IsRingFlame;
        public float Duration;
        public float Expand;
        public float Rise;
        public float Emission;
        public float OpenOpacity;
        public string[] Slots;

        private Vector3 _scale;
        private Vector3 _position;
        private Color _color;
        private float _startedAt;
        private bool _visible;

        public void Initialize()
        {
            if (Renderer == null) return;
            _scale = Renderer.transform.localScale;
            _position = Renderer.transform.localPosition;
            Renderer.gameObject.SetActive(false);
        }

        public void Play(Color color, MaterialPropertyBlock block, bool open = false)
        {
            if (Disabled || Renderer == null) return;
            if (open) color.a *= OpenOpacity;
            _startedAt = Time.time;
            _color = color;
            _visible = true;
            Renderer.gameObject.SetActive(true);
            Update(block);
            if (Particles != null)
            {
                Particles.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
                var main = Particles.main;
                main.startColor = color;
                block.Clear();
                block.SetColor(BaseColor, color);
                block.SetColor(EmissionColor, color * Emission);
                Particles.GetComponent<ParticleSystemRenderer>().SetPropertyBlock(block);
                Particles.Play();
            }
        }

        public void Update(MaterialPropertyBlock block)
        {
            if (!_visible) return;
            float t = (Time.time - _startedAt) / Duration;
            if (t >= 1f)
            {
                _visible = false;
                Renderer.gameObject.SetActive(false);
                return;
            }

            Renderer.transform.localScale = _scale * Mathf.Lerp(1f, Expand, t);
            Renderer.transform.localPosition = _position + Vector3.up * (t * Rise);
            float fade = 1f - t;
            var color = IsRingFlame ? _color : _color * fade;
            block.Clear();
            for (int i = 0; i < Slots.Length; i++)
            {
                var tint = Slots[i] switch
                {
                    "hot" => Color.Lerp(color, Color.white * (IsRingFlame ? 1f : fade), 0.44f),
                    "shadow" => color * 0.38f,
                    _ => color
                };
                if (IsRingFlame)
                {
                    float alpha = _color.a * fade;
                    tint *= 1f + Emission;
                    tint.a = alpha;
                    block.SetColor(ParticleColor, tint);
                }
                block.SetColor(BaseColor, tint);
                block.SetColor(EmissionColor, tint * Emission);
                Renderer.SetPropertyBlock(block, i);
            }
        }
    }
}
