using System.Collections.Generic;
using UnityEngine;

namespace ShogiBeyond
{
    public sealed class ShogiBoard3DView : MonoBehaviour
    {
        private readonly Dictionary<PieceKind, GameObject> _piecePrefabs = new Dictionary<PieceKind, GameObject>();
        private Transform _pieceRoot;
        private Transform _highlightRoot;
        private GameObject _boardPrefab;
        private GameObject _boardInstance;
        private Material _moveHighlightMaterial;
        private Material _lastMoveHighlightMaterial;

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
            _moveHighlightMaterial = CreateHighlightMaterial("MoveHighlight_Cyan", new Color(0f, 0.95f, 1f, 0.38f), new Color(0f, 0.9f, 1f), 1.8f);
            _lastMoveHighlightMaterial = CreateHighlightMaterial("LastMoveHighlight_Pink", new Color(1f, 0.1f, 0.58f, 0.42f), new Color(1f, 0.08f, 0.55f), 1.6f);

            if (_boardPrefab != null)
                _boardInstance = Instantiate(_boardPrefab, transform);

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

        public void SetHighlights(IEnumerable<BoardPos> moveTargets, BoardPos? lastFrom, BoardPos? lastTo)
        {
            Initialize();
            ClearHighlights();
            if (!IsReady)
                return;

            if (lastFrom.HasValue)
                CreateHighlight(lastFrom.Value, _lastMoveHighlightMaterial, 0.82f);
            if (lastTo.HasValue)
                CreateHighlight(lastTo.Value, _lastMoveHighlightMaterial, 0.88f);
            if (moveTargets == null)
                return;

            foreach (var target in moveTargets)
                CreateHighlight(target, _moveHighlightMaterial, 0.72f);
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
            renderer.sharedMaterial = material;
            var collider = highlight.GetComponent<Collider>();
            if (collider != null)
                Destroy(collider);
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
            return material;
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
}
