using UnityEngine;
using YARG.Assets.Script.Gameplay.Player;
using YARG.Gameplay.Player;
using YARG.Themes;

namespace YARG.Gameplay.Visuals
{
    public class SustainLine : MonoBehaviour
    {
        private const float MINIMUM_ALLOWED_LUMINANCE = 0.3f;
        private const float MISSED_NOTE_LUMINANCE = 0.25f;

        private static readonly Color MissedNoteColor = new(
            MISSED_NOTE_LUMINANCE,
            MISSED_NOTE_LUMINANCE,
            MISSED_NOTE_LUMINANCE,
            1f
        );

        private static readonly int EmissionColor = Shader.PropertyToID("_EmissionColor");
        private static readonly int IsActive      = Shader.PropertyToID("_IsActive");
        private static readonly int WhammyAmount  = Shader.PropertyToID("_WhammyAmount");

        [SerializeField]
        private Material _sustainMaterial;
        [SerializeField]
        private float _sustainWidth = 0.1f;
        [SerializeField]
        private int _subdivisions = 1; // Number of subdivisions on start/end edges
        [SerializeField]
        private bool _setShaderProperties = true;

        private GuitarSustainStyle _folderStyle;
        internal Material SustainMaterial => _sustainMaterial;
        internal bool UsesOpenAccent => _folderStyle != null && _folderStyle.UseOpenAccent;
        private static readonly int BaseColor = Shader.PropertyToID("_BaseColor");
        private static readonly int LegacyColor = Shader.PropertyToID("_Color");
        private static readonly int MainTexture = Shader.PropertyToID("_MainTex");
        private static readonly int BaseMap = Shader.PropertyToID("_BaseMap");
        private MaterialPropertyBlock _folderCapProperties;
        private MaterialPropertyBlock _folderLineProperties;

        internal void SetPreviewMaterial(Material material)
        {
            _sustainMaterial = material;
            _setShaderProperties = false;
        }

        private MeshRenderer _meshRenderer;
        private MeshFilter _meshFilter;
        private Mesh _sustainMesh;
        private Material _materialInstance;
        private TrackPlayer _player;
        private Vector3[] _vertices;
        private Vector3[] _normals;
        private Vector2[] _uvs;

        private SustainState _hitState = SustainState.Waiting;
        private float _whammyFactor;

        private float _secondaryAmplitudeTime;
        private float _tertiaryAmplitudeTime;

        // Mesh properties
        private float _currentLength;
        private float _currentStartZ;

        private Color? _secondaryColor = null;

        private void Awake()
        {
            _player = GetComponentInParent<TrackPlayer>();
            _folderStyle = GetComponent<GuitarSustainStyle>();
            if (_folderStyle != null)
            {
                if (_folderStyle.Width > 0f) _sustainWidth = _folderStyle.Width;
                if (_folderStyle.Crown > 0f) _subdivisions = Mathf.Max(4, _subdivisions);
            }

            // Setup mesh components
            _meshRenderer = GetComponent<MeshRenderer>();
            if (_meshRenderer == null)
            {
                _meshRenderer = gameObject.AddComponent<MeshRenderer>();
            }

            _meshFilter = GetComponent<MeshFilter>();
            if (_meshFilter == null)
            {
                _meshFilter = gameObject.AddComponent<MeshFilter>();
            }

            // Create material instance
            if (_sustainMaterial != null)
            {
                if (_folderStyle != null)
                {
                    _meshRenderer.sharedMaterial = _folderStyle.RibbonMaterial ?? _sustainMaterial;
                    _folderLineProperties = new MaterialPropertyBlock();
                    if (_folderStyle.Texture != null)
                    {
                        _folderLineProperties.SetTexture(MainTexture, _folderStyle.Texture);
                        _folderLineProperties.SetTexture(BaseMap, _folderStyle.Texture);
                    }
                    _meshRenderer.SetPropertyBlock(_folderLineProperties);
                }
                else
                {
                    _materialInstance = new Material(_sustainMaterial);
                    _meshRenderer.sharedMaterial = _materialInstance;
                }
            }

            // Create the mesh
            CreateSustainMesh();
        }

        private void CreateSustainMesh()
        {
            _sustainMesh = new Mesh();
            _sustainMesh.name = "SustainLine";

            // Ensure subdivisions is at least 1
            int subdivisions = Mathf.Max(1, _subdivisions);
            EnsureMeshBuffers(subdivisions);

            // Calculate triangle count: subdivisions * 2 triangles per subdivision
            int triangleCount = subdivisions * 2;
            int[] triangles = new int[triangleCount * 3];

            // Set up UVs and normals
            for (int i = 0; i < _vertices.Length; i++)
            {
                _normals[i] = Vector3.up;
            }

            // Set up UVs for start edge (right side in UV space)
            int verticesPerEdge = subdivisions + 1;
            for (int i = 0; i < verticesPerEdge; i++)
            {
                float t = (float)i / subdivisions; // 0 to 1 across the width
                _uvs[i] = new Vector2(1f, 1f - t); // Right side, top to bottom
            }

            // Set up UVs for end edge (left side in UV space)
            for (int i = 0; i < verticesPerEdge; i++)
            {
                float t = (float)i / subdivisions; // 0 to 1 across the width
                _uvs[verticesPerEdge + i] = new Vector2(0f, 1f - t); // Left side, top to bottom
            }

            // Set up triangles with consistent winding
            int triangleIndex = 0;
            for (int i = 0; i < subdivisions; i++)
            {
                // Vertex indices for this quad segment
                int bottomLeft = i;                    // Start edge, left vertex
                int bottomRight = i + 1;              // Start edge, right vertex
                int topLeft = verticesPerEdge + i;    // End edge, left vertex
                int topRight = verticesPerEdge + i + 1; // End edge, right vertex

                // First triangle: bottomLeft -> topLeft -> bottomRight
                triangles[triangleIndex++] = bottomLeft;
                triangles[triangleIndex++] = topLeft;
                triangles[triangleIndex++] = bottomRight;

                // Second triangle: bottomRight -> topLeft -> topRight
                triangles[triangleIndex++] = bottomRight;
                triangles[triangleIndex++] = topLeft;
                triangles[triangleIndex++] = topRight;
            }

            _sustainMesh.vertices = _vertices;
            _sustainMesh.normals = _normals;
            _sustainMesh.uv = _uvs;
            _sustainMesh.triangles = triangles;

            // Ensure proper bounds and validate mesh
            _sustainMesh.RecalculateNormals();
            _sustainMesh.RecalculateBounds();

            // Validate the mesh has the expected triangle count
            int expectedTriangles = subdivisions * 2 * 3;
            if (triangles.Length != expectedTriangles)
            {
                Debug.LogError($"SustainLine: Triangle count mismatch! Expected {expectedTriangles}, got {triangles.Length}");
            }

            _meshFilter.mesh = _sustainMesh;
        }

        private void EnsureMeshBuffers(int subdivisions)
        {
            int verticesPerEdge = subdivisions + 1;
            int totalVertices = verticesPerEdge * 2;

            if (_vertices is { Length: var length } && length == totalVertices)
            {
                return;
            }

            _vertices = new Vector3[totalVertices];
            _normals = new Vector3[totalVertices];
            _uvs = new Vector2[totalVertices];
        }

        public void Initialize(float len)
        {
            _currentLength = len;
            _currentStartZ = 0f;
            _hitState = SustainState.Waiting;
            UpdateMeshGeometry();
            ResetAmplitudes();
        }

        public void SetState(SustainState state, Color c)
        {
            bool ribbonStartChanged = _hitState != state && _folderStyle is { HeadInset: > 0f };
            _hitState = state;
            if (ribbonStartChanged)
            {
                if (state == SustainState.Hitting && _player != null)
                    _currentStartZ = GetHeldStart();
                UpdateMeshGeometry();
            }

            if (_materialInstance == null && _folderLineProperties == null) return;

            Color color = GetBrighterColorIfTooDark(c);

            // Blend with secondary color if set (for barre sustains)
            if (_secondaryColor.HasValue)
            {
                color = Color.Lerp(color, GetBrighterColorIfTooDark(_secondaryColor.Value), 0.5f);
            }

            if (_folderStyle != null && _folderStyle.EndCap != null)
            {
                _folderCapProperties ??= new MaterialPropertyBlock();
                var capColor = state == SustainState.Missed ? MissedNoteColor : color;
                _folderCapProperties.SetColor(BaseColor, capColor);
                _folderCapProperties.SetColor(LegacyColor, capColor);
                _folderStyle.EndCap.SetPropertyBlock(_folderCapProperties);
            }

            if (_folderLineProperties != null)
            {
                if (state == SustainState.Missed) color = MissedNoteColor;
                float emission = state == SustainState.Hitting ? _folderStyle.HeldEmission : state == SustainState.Missed ? 0.4f : 1f;
                _folderLineProperties.SetColor(BaseColor, color);
                _folderLineProperties.SetColor(LegacyColor, color);
                _folderLineProperties.SetColor(EmissionColor, color * emission);
                _folderLineProperties.SetInt(IsActive, state == SustainState.Hitting ? 1 : 0);
                _folderLineProperties.SetFloat(WhammyAmount, _whammyFactor);
                _meshRenderer.SetPropertyBlock(_folderLineProperties);
                if (state == SustainState.Missed) ResetAmplitudes();
                return;
            }

            switch (state)
            {
                case SustainState.Waiting:
                    _materialInstance.color = color;
                    _materialInstance.SetColor(EmissionColor, color);
                    if (_materialInstance.HasProperty(IsActive)) _materialInstance.SetInt(IsActive, 0);
                    break;
                case SustainState.Hitting:
                    _materialInstance.color = color;
                    _materialInstance.SetColor(EmissionColor, color * 3f);
                    if (_materialInstance.HasProperty(IsActive)) _materialInstance.SetInt(IsActive, 1);
                    break;
                case SustainState.Missed:
                    _materialInstance.color = MissedNoteColor;
                    _materialInstance.SetColor(EmissionColor, MissedNoteColor * 0.4f);
                    if (_materialInstance.HasProperty(IsActive)) _materialInstance.SetInt(IsActive, 0);
                    ResetAmplitudes();
                    break;
            }
        }

        public void SetSecondaryColor(Color secondary)
        {
            _secondaryColor = secondary;
        }

        private void ResetAmplitudes()
        {
            if (!_setShaderProperties) return;

            _whammyFactor = 0f;
        }

        public void UpdateSustainLine()
        {
            UpdateLengthForHit();
            UpdateAnimation();
        }

        private void UpdateLengthForHit()
        {
            if (_hitState != SustainState.Hitting)
            {
                return;
            }

            // Get the new line start position. Said position should be at
            // the strike line and relative to the note itself.
            float newStart = GetHeldStart();

            if (Mathf.Abs(_currentStartZ - newStart) > 0.001f)
            {
                _currentStartZ = newStart;
                UpdateMeshGeometry();
            }
        }

        private float GetHeldStart() =>
            Mathf.Min(_currentLength, TrackPlayer.STRIKE_LINE_POS - transform.parent.localPosition.z);

        private void UpdateAnimation()
        {
            if ((_folderStyle != null && _folderStyle.Flat) || !_setShaderProperties || _hitState != SustainState.Hitting ||
                (_materialInstance == null && _folderLineProperties == null))
            {
                return;
            }

            // Update whammy factor
            if (_player is FiveFretGuitarPlayer guitarPlayer)
            {
                // Make sure to lerp it to prevent jumps
                _whammyFactor = Mathf.Lerp(_whammyFactor, guitarPlayer.WhammyFactor, Time.deltaTime * 6f);
            }

            // Update whammy factor
            if (_player is FiveLaneKeysPlayer keysPlayer)
            {
                // Make sure to lerp it to prevent jumps
                _whammyFactor = Mathf.Lerp(_whammyFactor, keysPlayer.WhammyFactor, Time.deltaTime * 6f);
            }

            // Change line amplitude
            if (_folderLineProperties != null)
            {
                _folderLineProperties.SetFloat(WhammyAmount, _whammyFactor);
                _meshRenderer.SetPropertyBlock(_folderLineProperties);
            }
            else
            {
                _materialInstance.SetFloat(WhammyAmount, _whammyFactor);
            }
        }

        private void UpdateMeshGeometry()
        {
            if (_sustainMesh == null) return;

            // Ensure subdivisions is at least 1
            int subdivisions = Mathf.Max(1, _subdivisions);
            EnsureMeshBuffers(subdivisions);
            int verticesPerEdge = subdivisions + 1;
            float halfWidth = _sustainWidth * 0.5f;
            if (_folderStyle != null && _folderStyle.EndCap != null)
            {
                _folderStyle.EndCap.transform.localPosition = new Vector3(0f, 0.01f + _folderStyle.Height + _folderStyle.Crown, _currentLength);
            }

            // Keep an incoming ribbon behind its head. Once hit, its start follows the strikeline.
            float headInset = _folderStyle != null && _hitState != SustainState.Hitting ? _folderStyle.HeadInset : 0f;
            float start = Mathf.Min(_currentLength, headInset > 0f ? Mathf.Max(headInset, _currentStartZ) : _currentStartZ);
            float startProgress = _currentLength > 0f ? Mathf.Clamp01(start / _currentLength) : 0f;
            float startU = _folderStyle != null && _folderStyle.NormalizeTexture
                ? 1f - startProgress : _currentLength - start;
            float tailHalfWidth = halfWidth * (_folderStyle != null ? _folderStyle.TailWidthRatio : 1f);
            float startHalfWidth = Mathf.Lerp(halfWidth, tailHalfWidth, startProgress);

            // Create start edge vertices.
            for (int i = 0; i < verticesPerEdge; i++)
            {
                float t = (float)i / subdivisions; // 0 to 1 across the width
                float x = Mathf.Lerp(-startHalfWidth, startHalfWidth, t);
                _vertices[i] = new Vector3(x, CrownHeight(t), start);
                _normals[i] = Vector3.up;
                _uvs[i] = new Vector2(startU, 1f - t);
            }

            // Create end edge vertices (at _currentLength)
            for (int i = 0; i < verticesPerEdge; i++)
            {
                float t = (float)i / subdivisions; // 0 to 1 across the width
                float x = Mathf.Lerp(-tailHalfWidth, tailHalfWidth, t);
                _vertices[verticesPerEdge + i] = new Vector3(x, 0.01f + CrownHeight(t), _currentLength); // Slightly elevated
                _normals[verticesPerEdge + i] = Vector3.up;
                _uvs[verticesPerEdge + i] = new Vector2(0f, 1f - t);
            }

            _sustainMesh.vertices = _vertices;
            _sustainMesh.normals = _normals;
            _sustainMesh.uv = _uvs;
            _sustainMesh.RecalculateNormals();
            _sustainMesh.RecalculateBounds();
        }

        private float CrownHeight(float t) => _folderStyle != null
            ? _folderStyle.Height + _folderStyle.Crown * 4f * t * (1f - t) : 0f;

        private void OnDestroy()
        {
            if (_materialInstance != null)
            {
                DestroyImmediate(_materialInstance);
            }

            if (_sustainMesh != null)
            {
                DestroyImmediate(_sustainMesh);
            }
        }

        private static Color GetBrighterColorIfTooDark(Color color)
        {
            var resultingColor = new Color(color.r, color.g, color.b, color.a);

            // Magic numbers rooted in color theory
            double perceivedLuminance
                = 0.2126 * color.r
                + 0.7152 * color.g
                + 0.0722 * color.b;

            // No adjustment needed
            if (perceivedLuminance > MINIMUM_ALLOWED_LUMINANCE)
            {
                return resultingColor;
            }

            // In the case that the color is literally solid black
            if (perceivedLuminance <= 0f)
            {
                resultingColor.r = MINIMUM_ALLOWED_LUMINANCE;
                resultingColor.g = MINIMUM_ALLOWED_LUMINANCE;
                resultingColor.b = MINIMUM_ALLOWED_LUMINANCE;

                return resultingColor;
            }

            // If the color isn't literally black, we won't have a divide by 0 issue
            float scale = MINIMUM_ALLOWED_LUMINANCE / (float) perceivedLuminance;

            // Apply the scale uniformly
            resultingColor.r = Mathf.Clamp01(color.r * scale);
            resultingColor.g = Mathf.Clamp01(color.g * scale);
            resultingColor.b = Mathf.Clamp01(color.b * scale);

            return resultingColor;
        }
    }
}
