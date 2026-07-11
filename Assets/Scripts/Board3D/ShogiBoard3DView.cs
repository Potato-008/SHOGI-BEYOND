using System.Collections.Generic;
using UnityEngine;

namespace ShogiBeyond
{
    public sealed class ShogiBoard3DView : MonoBehaviour
    {
        private readonly Dictionary<PieceKind, GameObject> _piecePrefabs = new Dictionary<PieceKind, GameObject>();
        private Transform _pieceRoot;
        private Transform _highlightRoot;
        private Transform _neonGridRoot;
        private GameObject _boardPrefab;
        private GameObject _boardInstance;
        private Material _moveHighlightMaterial;
        private Material _selectedHighlightMaterial;

        public bool IsReady { get; private set; }

        public void Initialize()
        {
            if (IsReady)
                return;

            _boardPrefab = Resources.Load<GameObject>("Board3D/Board3D");
            LoadPiece(PieceKind.Pawn, "fu");
            LoadPiece(PieceKind.Lance, "kyosha");
            LoadPiece(PieceKind.Knight, "keima");
            LoadPiece(PieceKind.Silver, "ginsho");
            LoadPiece(PieceKind.Gold, "kinsho");
            LoadPiece(PieceKind.Bishop, "kakugyo");
            LoadPiece(PieceKind.Rook, "hisha");
            LoadPiece(PieceKind.King, "ousho");

            _pieceRoot = new GameObject("Pieces").transform;
            _pieceRoot.SetParent(transform, false);
            _highlightRoot = new GameObject("Highlights").transform;
            _highlightRoot.SetParent(transform, false);
            _neonGridRoot = new GameObject("NeonGrid").transform;
            _neonGridRoot.SetParent(transform, false);
            _moveHighlightMaterial = CreateHighlightMaterial("MoveHighlight_Cyan", new Color(0f, 0.95f, 1f, 0.38f), new Color(0f, 0.9f, 1f), 1.8f);
            _selectedHighlightMaterial = CreateHighlightMaterial("SelectedHighlight_Gold", new Color(1f, 0.82f, 0.16f, 0.46f), new Color(1f, 0.72f, 0.08f), 1.9f);

            if (_boardPrefab != null)
                _boardInstance = Instantiate(_boardPrefab, transform);

            CreateNeonGrid();

            IsReady = _boardPrefab != null && _piecePrefabs.Count > 0;
        }

        public void Sync(ShogiState state)
        {
            Initialize();
            ClearPieces();
            ClearHighlights();
            if (state == null || !IsReady)
                return;

            for (var y = 0; y < 9; y++)
            {
                for (var x = 0; x < 9; x++)
                {
                    var piece = state.Board[x, y];
                    if (piece == null)
                        continue;

                    SpawnPiece(piece, x, y);
                }
            }
        }

        public void SetHighlights(IEnumerable<BoardPos> moveTargets, BoardPos? selected)
        {
            Initialize();
            ClearHighlights();
            if (!IsReady)
                return;

            if (selected.HasValue)
                CreateHighlight(selected.Value, _selectedHighlightMaterial, 0.94f);
            if (moveTargets == null)
                return;

            foreach (var target in moveTargets)
                CreateHighlight(target, _moveHighlightMaterial, 0.72f);
        }

        public void FadeOutHighlights(float duration)
        {
            if (_highlightRoot == null)
                return;

            for (var i = _highlightRoot.childCount - 1; i >= 0; i--)
            {
                var fade = _highlightRoot.GetChild(i).GetComponent<ShogiBoard3DHighlightFade>();
                if (fade != null)
                    fade.FadeOutAndDestroy(duration);
                else
                    Destroy(_highlightRoot.GetChild(i).gameObject);
            }
        }

        private void LoadPiece(PieceKind kind, string prefabName)
        {
            var prefab = Resources.Load<GameObject>("Board3D/Piece3D_" + prefabName);
            if (prefab != null)
                _piecePrefabs[kind] = prefab;
        }

        private void SpawnPiece(Piece piece, int boardX, int boardY)
        {
            var prefabKind = BasePrefabKind(piece.Kind);
            if (!_piecePrefabs.TryGetValue(prefabKind, out var prefab) || prefab == null)
                return;

            var instance = Instantiate(prefab, _pieceRoot);
            instance.transform.localPosition = new Vector3(boardX - 4f, 0.08f, 4f - boardY);
            instance.transform.localRotation = Quaternion.Euler(0f, piece.Owner == PlayerSide.Sente ? 0f : 180f, 0f);
            instance.transform.localScale = Vector3.one * 0.86f;

            var visual = instance.GetComponent<ShogiPiece3D>();
            if (visual != null)
                visual.Setup(PieceLabel(piece.Kind), piece.Owner == PlayerSide.Sente);
        }

        private void ClearPieces()
        {
            if (_pieceRoot == null)
                return;

            for (var i = _pieceRoot.childCount - 1; i >= 0; i--)
                Destroy(_pieceRoot.GetChild(i).gameObject);
        }

        private void ClearHighlights()
        {
            if (_highlightRoot == null)
                return;

            for (var i = _highlightRoot.childCount - 1; i >= 0; i--)
                Destroy(_highlightRoot.GetChild(i).gameObject);
        }

        private void CreateHighlight(BoardPos pos, Material material, float size)
        {
            var highlight = GameObject.CreatePrimitive(PrimitiveType.Cube);
            highlight.name = "CellHighlight";
            highlight.transform.SetParent(_highlightRoot, false);
            highlight.transform.localPosition = new Vector3(pos.X - 4f, 0.034f, 4f - pos.Y);
            highlight.transform.localScale = new Vector3(size, 0.012f, size);
            var renderer = highlight.GetComponent<Renderer>();
            var runtimeMaterial = new Material(material);
            renderer.sharedMaterial = runtimeMaterial;
            highlight.AddComponent<ShogiBoard3DHighlightFade>().FadeIn(renderer, runtimeMaterial, 0.18f);
            var collider = highlight.GetComponent<Collider>();
            if (collider != null)
                Destroy(collider);
        }

        private void CreateNeonGrid()
        {
            if (_neonGridRoot == null || _neonGridRoot.childCount > 0)
                return;

            const float min = -4.5f;
            const float y = 0.024f;
            for (var i = 0; i <= 9; i++)
            {
                var p = min + i;
                var major = i == 0 || i == 9;
                CreateGridBar("MajorFile_" + i, new Vector3(p, y, 0f), new Vector3(major ? 0.042f : 0.018f, 0.012f, 9f), GridColorByZ(0f), major ? 2.35f : 1.35f);
                CreateGridBar("MajorRank_" + i, new Vector3(0f, y, p), new Vector3(9f, 0.012f, major ? 0.042f : 0.018f), GridColorByZ(p), major ? 2.35f : 1.35f);
            }

            for (var i = 0; i < 9; i++)
            {
                for (var q = 1; q < 4; q++)
                {
                    var p = min + i + q * 0.25f;
                    CreateGridBar("SubFile_" + i + "_" + q, new Vector3(p, y - 0.004f, 0f), new Vector3(0.006f, 0.006f, 9f), WithAlpha(GridColorByZ(0f), 0.42f), 0.55f);
                    CreateGridBar("SubRank_" + i + "_" + q, new Vector3(0f, y - 0.004f, p), new Vector3(9f, 0.006f, 0.006f), WithAlpha(GridColorByZ(p), 0.42f), 0.55f);
                }
            }

            for (var z = 1; z < 9; z++)
            {
                for (var x = 1; x < 9; x++)
                {
                    var dot = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                    dot.name = "GridDot_" + x + "_" + z;
                    dot.transform.SetParent(_neonGridRoot, false);
                    dot.transform.localPosition = new Vector3(min + x, y + 0.012f, min + z);
                    dot.transform.localScale = Vector3.one * 0.072f;
                    dot.GetComponent<Renderer>().sharedMaterial = CreateNeonMaterial("GridDotMaterial_" + x + "_" + z, GridColorByZ(min + z), 2.8f, 0.95f);
                    var collider = dot.GetComponent<Collider>();
                    if (collider != null)
                        Destroy(collider);
                }
            }
        }

        private void CreateGridBar(string name, Vector3 position, Vector3 scale, Color color, float emission)
        {
            var bar = GameObject.CreatePrimitive(PrimitiveType.Cube);
            bar.name = name;
            bar.transform.SetParent(_neonGridRoot, false);
            bar.transform.localPosition = position;
            bar.transform.localScale = scale;
            bar.GetComponent<Renderer>().sharedMaterial = CreateNeonMaterial(name + "_Material", color, emission, color.a);
            var collider = bar.GetComponent<Collider>();
            if (collider != null)
                Destroy(collider);
        }

        private static Color GridColorByZ(float z)
        {
            var t = Mathf.InverseLerp(-4.5f, 4.5f, z);
            return Color.Lerp(new Color(0f, 0.9f, 1f, 0.9f), new Color(1f, 0.16f, 0.72f, 0.9f), t);
        }

        private static Color WithAlpha(Color color, float alpha)
        {
            color.a = alpha;
            return color;
        }

        private static Material CreateNeonMaterial(string name, Color color, float emission, float alpha)
        {
            color.a = alpha;
            var shader = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
            var material = new Material(shader) { name = name };
            if (material.HasProperty("_BaseColor"))
                material.SetColor("_BaseColor", color);
            if (material.HasProperty("_Color"))
                material.SetColor("_Color", color);
            if (material.HasProperty("_EmissionColor"))
                material.SetColor("_EmissionColor", color * emission);
            material.EnableKeyword("_EMISSION");
            SetMaterialFloat(material, "_Surface", 1f);
            SetMaterialFloat(material, "_Blend", 0f);
            SetMaterialFloat(material, "_ZWrite", 0f);
            SetMaterialFloat(material, "_SrcBlend", (float)UnityEngine.Rendering.BlendMode.SrcAlpha);
            SetMaterialFloat(material, "_DstBlend", (float)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
            material.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent;
            material.SetOverrideTag("RenderType", "Transparent");
            material.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            return material;
        }

        private static Material CreateHighlightMaterial(string name, Color baseColor, Color emissionColor, float emissionStrength)
        {
            var shader = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
            var material = new Material(shader) { name = name };
            if (material.HasProperty("_BaseColor"))
                material.SetColor("_BaseColor", baseColor);
            if (material.HasProperty("_Color"))
                material.SetColor("_Color", baseColor);
            if (material.HasProperty("_EmissionColor"))
                material.SetColor("_EmissionColor", emissionColor * emissionStrength);
            material.EnableKeyword("_EMISSION");
            SetMaterialFloat(material, "_Surface", 1f);
            SetMaterialFloat(material, "_Blend", 0f);
            SetMaterialFloat(material, "_ZWrite", 0f);
            SetMaterialFloat(material, "_SrcBlend", (float)UnityEngine.Rendering.BlendMode.SrcAlpha);
            SetMaterialFloat(material, "_DstBlend", (float)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
            material.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent;
            material.SetOverrideTag("RenderType", "Transparent");
            material.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            return material;
        }

        private static void SetMaterialFloat(Material material, string property, float value)
        {
            if (material.HasProperty(property))
                material.SetFloat(property, value);
        }

        private static PieceKind BasePrefabKind(PieceKind kind)
        {
            switch (kind)
            {
                case PieceKind.ProPawn: return PieceKind.Pawn;
                case PieceKind.ProLance: return PieceKind.Lance;
                case PieceKind.ProKnight: return PieceKind.Knight;
                case PieceKind.ProSilver: return PieceKind.Silver;
                case PieceKind.Horse: return PieceKind.Bishop;
                case PieceKind.Dragon: return PieceKind.Rook;
                case PieceKind.Merged: return PieceKind.Gold;
                default: return kind;
            }
        }

        private static string PieceLabel(PieceKind kind)
        {
            switch (kind)
            {
                case PieceKind.King: return "\u738b";
                case PieceKind.Pawn: return "\u6b69\u5175";
                case PieceKind.Lance: return "\u9999\u8eca";
                case PieceKind.Knight: return "\u6842\u99ac";
                case PieceKind.Silver: return "\u9280\u5c06";
                case PieceKind.Gold: return "\u91d1\u5c06";
                case PieceKind.Bishop: return "\u89d2\u884c";
                case PieceKind.Rook: return "\u98db\u8eca";
                case PieceKind.ProPawn: return "\u3068";
                case PieceKind.ProLance: return "\u6210\u9999";
                case PieceKind.ProKnight: return "\u6210\u6842";
                case PieceKind.ProSilver: return "\u6210\u9280";
                case PieceKind.Horse: return "\u99ac";
                case PieceKind.Dragon: return "\u9f8d";
                case PieceKind.Merged: return "\u5408";
                default: return "?";
            }
        }
    }

    public sealed class ShogiBoard3DHighlightFade : MonoBehaviour
    {
        private Renderer _renderer;
        private Material _material;
        private Color _baseColor;
        private Color _emissionColor;
        private float _fadeDuration = 0.18f;
        private float _elapsed;
        private bool _fadeOut;

        public void FadeIn(Renderer targetRenderer, Material material, float duration)
        {
            _renderer = targetRenderer;
            _material = material;
            _fadeDuration = Mathf.Max(0.01f, duration);
            _elapsed = 0f;
            _fadeOut = false;
            _baseColor = GetColor("_BaseColor", GetColor("_Color", Color.white));
            _emissionColor = GetColor("_EmissionColor", Color.black);
            ApplyAlpha(0f);
        }

        public void FadeOutAndDestroy(float duration)
        {
            _renderer = GetComponent<Renderer>();
            _material = _renderer != null ? _renderer.sharedMaterial : null;
            if (_material == null)
            {
                Destroy(gameObject);
                return;
            }

            _fadeDuration = Mathf.Max(0.01f, duration);
            _elapsed = 0f;
            _fadeOut = true;
        }

        private void Update()
        {
            if (_material == null || _renderer == null)
                return;

            _elapsed += Time.deltaTime;
            var t = Mathf.Clamp01(_elapsed / _fadeDuration);
            var eased = t * t * (3f - 2f * t);
            ApplyAlpha(_fadeOut ? 1f - eased : eased);

            if (_fadeOut && t >= 1f)
                Destroy(gameObject);
        }

        private Color GetColor(string property, Color fallback)
        {
            return _material != null && _material.HasProperty(property) ? _material.GetColor(property) : fallback;
        }

        private void ApplyAlpha(float alphaScale)
        {
            var color = _baseColor;
            color.a = _baseColor.a * alphaScale;
            if (_material.HasProperty("_BaseColor"))
                _material.SetColor("_BaseColor", color);
            if (_material.HasProperty("_Color"))
                _material.SetColor("_Color", color);
            if (_material.HasProperty("_EmissionColor"))
                _material.SetColor("_EmissionColor", _emissionColor * alphaScale);
        }
    }
}
