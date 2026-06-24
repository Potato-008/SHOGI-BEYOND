using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace ShogiBeyond
{
    public enum ScreenId { Title, Name, Mode, Gacha, Cost, Online, Guard, Game }
    public enum GameMode { Normal, Cost, Merge, Gacha, CpuBattle }
    public enum PlayerSide { Sente, Gote }
    public enum PieceKind
    {
        King, Pawn, Lance, Knight, Silver, Gold, Bishop, Rook,
        ProPawn, ProLance, ProKnight, ProSilver, Horse, Dragon, Merged
    }

    [Serializable]
    public sealed class Piece
    {
        public PieceKind Kind;
        public PlayerSide Owner;
        public PieceKind[] Materials;

        public Piece(PieceKind kind, PlayerSide owner, PieceKind[] materials = null)
        {
            Kind = kind;
            Owner = owner;
            Materials = materials;
        }

        public Piece Clone()
        {
            return new Piece(Kind, Owner, Materials == null ? null : (PieceKind[])Materials.Clone());
        }
    }

    public struct BoardPos : IEquatable<BoardPos>
    {
        public int X;
        public int Y;

        public BoardPos(int x, int y)
        {
            X = x;
            Y = y;
        }

        public bool Equals(BoardPos other) => X == other.X && Y == other.Y;
        public override bool Equals(object obj) => obj is BoardPos other && Equals(other);
        public override int GetHashCode() => (X * 397) ^ Y;
    }

    public sealed class MoveOption
    {
        public BoardPos From;
        public BoardPos To;
        public PieceKind? DropKind;
        public bool CanPromote;
        public bool MustPromote;
        public bool IsMerge;
    }

    public sealed class ShogiState
    {
        public readonly Piece[,] Board = new Piece[9, 9];
        public readonly Dictionary<PlayerSide, Dictionary<PieceKind, int>> Hands = new Dictionary<PlayerSide, Dictionary<PieceKind, int>>();
        public PlayerSide Turn = PlayerSide.Sente;
        public GameMode Mode = GameMode.Normal;
        public BoardPos? LastFrom;
        public BoardPos? LastTo;
        public bool GameOver;
        public PlayerSide? Winner;
        public string ResultReason = "";
        private readonly List<string> _positionHistory = new List<string>();

        public ShogiState()
        {
            Hands[PlayerSide.Sente] = NewHand();
            Hands[PlayerSide.Gote] = NewHand();
        }

        private static Dictionary<PieceKind, int> NewHand()
        {
            return new Dictionary<PieceKind, int>
            {
                [PieceKind.Pawn] = 0, [PieceKind.Lance] = 0, [PieceKind.Knight] = 0,
                [PieceKind.Silver] = 0, [PieceKind.Gold] = 0, [PieceKind.Bishop] = 0,
                [PieceKind.Rook] = 0
            };
        }

        public static ShogiState CreateStandard(GameMode mode)
        {
            var state = new ShogiState { Mode = mode };
            state.SetupStandard();
            state.RememberPosition();
            return state;
        }

        public static ShogiState CreateGacha(Dictionary<PieceKind, int> weights)
        {
            var state = new ShogiState { Mode = GameMode.Gacha };
            state.SetupGacha(weights);
            state.RememberPosition();
            return state;
        }

        public static ShogiState CreateCost(PieceKind?[,] senteSetup)
        {
            var state = new ShogiState { Mode = GameMode.Cost };
            state.Board[4, 8] = new Piece(PieceKind.King, PlayerSide.Sente);
            state.Board[4, 0] = new Piece(PieceKind.King, PlayerSide.Gote);
            for (var y = 6; y <= 8; y++)
            {
                for (var x = 0; x < 9; x++)
                {
                    var kind = senteSetup[x, y - 6];
                    if (!kind.HasValue || kind == PieceKind.King) continue;
                    if (x == 4 && y == 8) continue;
                    state.Board[x, y] = new Piece(kind.Value, PlayerSide.Sente);
                    state.Board[8 - x, 8 - y] = new Piece(kind.Value, PlayerSide.Gote);
                }
            }
            state.RememberPosition();
            return state;
        }

        private void SetupStandard()
        {
            var back = new[] { PieceKind.Lance, PieceKind.Knight, PieceKind.Silver, PieceKind.Gold, PieceKind.King, PieceKind.Gold, PieceKind.Silver, PieceKind.Knight, PieceKind.Lance };
            for (var x = 0; x < 9; x++)
            {
                Board[x, 8] = new Piece(back[x], PlayerSide.Sente);
                Board[x, 6] = new Piece(PieceKind.Pawn, PlayerSide.Sente);
                Board[x, 0] = new Piece(back[8 - x], PlayerSide.Gote);
                Board[x, 2] = new Piece(PieceKind.Pawn, PlayerSide.Gote);
            }
            Board[1, 7] = new Piece(PieceKind.Bishop, PlayerSide.Sente);
            Board[7, 7] = new Piece(PieceKind.Rook, PlayerSide.Sente);
            Board[1, 1] = new Piece(PieceKind.Rook, PlayerSide.Gote);
            Board[7, 1] = new Piece(PieceKind.Bishop, PlayerSide.Gote);
        }

        private void SetupGacha(Dictionary<PieceKind, int> weights)
        {
            var slots = new List<BoardPos>();
            for (var x = 0; x < 9; x++)
            {
                slots.Add(new BoardPos(x, 8));
                slots.Add(new BoardPos(x, 6));
            }
            slots.Add(new BoardPos(1, 7));
            slots.Add(new BoardPos(7, 7));

            Board[4, 8] = new Piece(PieceKind.King, PlayerSide.Sente);
            Board[4, 0] = new Piece(PieceKind.King, PlayerSide.Gote);
            var pawnFiles = new HashSet<int>();
            foreach (var slot in slots.Where(p => !(p.X == 4 && p.Y == 8)))
            {
                var kind = PickWeighted(weights, pawnFiles.Contains(slot.X));
                if (kind == PieceKind.Pawn) pawnFiles.Add(slot.X);
                Board[slot.X, slot.Y] = new Piece(kind, PlayerSide.Sente);
                Board[8 - slot.X, 8 - slot.Y] = new Piece(kind, PlayerSide.Gote);
            }
        }

        private static PieceKind PickWeighted(Dictionary<PieceKind, int> weights, bool noPawn)
        {
            var candidates = weights.Where(kv => kv.Value > 0 && (!noPawn || kv.Key != PieceKind.Pawn)).ToList();
            var total = candidates.Sum(kv => kv.Value);
            var roll = UnityEngine.Random.Range(0, total);
            foreach (var kv in candidates)
            {
                roll -= kv.Value;
                if (roll < 0) return kv.Key;
            }
            return PieceKind.Gold;
        }

        public List<MoveOption> LegalMovesFrom(BoardPos from, bool includeCheckFilter = true)
        {
            var piece = Board[from.X, from.Y];
            if (piece == null || piece.Owner != Turn || GameOver) return new List<MoveOption>();
            var options = PseudoMoves(from, piece);
            return includeCheckFilter ? options.Where(IsLegalAfter).ToList() : options;
        }

        public List<MoveOption> LegalDrops(PieceKind kind, bool includeMergeTargets, bool enforceDropPawnMate = true)
        {
            var result = new List<MoveOption>();
            if (!Hands[Turn].TryGetValue(kind, out var count) || count <= 0 || GameOver) return result;
            for (var y = 0; y < 9; y++)
            {
                for (var x = 0; x < 9; x++)
                {
                    var target = Board[x, y];
                    var to = new BoardPos(x, y);
                    if (target == null)
                    {
                        if (CanDrop(kind, Turn, x, y) && (!enforceDropPawnMate || !WouldBeDropPawnMate(kind, to)))
                            result.Add(new MoveOption { DropKind = kind, To = to });
                    }
                    else if (includeMergeTargets && Mode == GameMode.Merge && target.Owner == Turn && target.Kind != PieceKind.Merged)
                    {
                        var merge = MergePiece(target.Kind, kind);
                        if (merge != null)
                            result.Add(new MoveOption { DropKind = kind, To = to, IsMerge = true });
                    }
                }
            }
            return result.Where(IsLegalAfter).ToList();
        }

        public void Apply(MoveOption move, bool promote = false)
        {
            if (GameOver) return;
            LastFrom = move.DropKind.HasValue ? null : move.From;
            LastTo = move.To;

            if (move.DropKind.HasValue)
            {
                Hands[Turn][move.DropKind.Value]--;
                if (move.IsMerge)
                {
                    var basePiece = Board[move.To.X, move.To.Y];
                    Board[move.To.X, move.To.Y] = new Piece(PieceKind.Merged, Turn, new[] { basePiece.Kind, move.DropKind.Value });
                }
                else
                {
                    Board[move.To.X, move.To.Y] = new Piece(move.DropKind.Value, Turn);
                }
            }
            else
            {
                var moving = Board[move.From.X, move.From.Y];
                var captured = Board[move.To.X, move.To.Y];
                Board[move.From.X, move.From.Y] = null;
                if (captured != null)
                {
                    Capture(captured);
                    if (captured.Kind == PieceKind.King || (captured.Kind == PieceKind.Merged && captured.Materials != null && captured.Materials.Contains(PieceKind.King)))
                    {
                        GameOver = true;
                        Winner = Turn;
                        ResultReason = "King captured";
                    }
                }
                if ((promote || move.MustPromote) && CanPromoteKind(moving.Kind))
                    moving.Kind = Promote(moving.Kind);
                Board[move.To.X, move.To.Y] = moving;
            }

            if (!GameOver)
            {
                Turn = Opponent(Turn);
                RememberPosition();
                if (IsRepetition())
                {
                    GameOver = true;
                    Winner = null;
                    ResultReason = "Repetition draw";
                }
                else if (AllLegalMoves(Turn).Count == 0 && IsInCheck(Turn))
                {
                    GameOver = true;
                    Winner = Opponent(Turn);
                    ResultReason = "Checkmate";
                }
            }
        }

        public List<MoveOption> AllLegalMoves(PlayerSide side, bool enforceDropPawnMate = true)
        {
            var saved = Turn;
            Turn = side;
            var moves = new List<MoveOption>();
            for (var y = 0; y < 9; y++)
                for (var x = 0; x < 9; x++)
                    if (Board[x, y]?.Owner == side)
                        moves.AddRange(LegalMovesFrom(new BoardPos(x, y)));
            foreach (var hand in Hands[side].Where(kv => kv.Value > 0))
                moves.AddRange(LegalDrops(hand.Key, Mode == GameMode.Merge, enforceDropPawnMate));
            Turn = saved;
            return moves;
        }

        public bool IsInCheck(PlayerSide side)
        {
            var king = FindKing(side);
            if (!king.HasValue) return true;
            var attacker = Opponent(side);
            for (var y = 0; y < 9; y++)
            {
                for (var x = 0; x < 9; x++)
                {
                    var p = Board[x, y];
                    if (p == null || p.Owner != attacker) continue;
                    foreach (var move in PseudoMoves(new BoardPos(x, y), p))
                        if (move.To.Equals(king.Value)) return true;
                }
            }
            return false;
        }

        private BoardPos? FindKing(PlayerSide side)
        {
            for (var y = 0; y < 9; y++)
                for (var x = 0; x < 9; x++)
                {
                    var p = Board[x, y];
                    if (p == null || p.Owner != side) continue;
                    if (p.Kind == PieceKind.King || (p.Kind == PieceKind.Merged && p.Materials != null && p.Materials.Contains(PieceKind.King)))
                        return new BoardPos(x, y);
                }
            return null;
        }

        private List<MoveOption> PseudoMoves(BoardPos from, Piece piece)
        {
            var result = new List<MoveOption>();
            foreach (var vector in MoveVectors(piece))
            {
                var x = from.X + vector.x;
                var y = from.Y + vector.y;
                while (InBoard(x, y))
                {
                    var target = Board[x, y];
                    if (target == null || target.Owner != piece.Owner)
                    {
                        var to = new BoardPos(x, y);
                        var canPromote = CanPromoteKind(piece.Kind) && (InPromotionZone(piece.Owner, from.Y) || InPromotionZone(piece.Owner, y));
                        result.Add(new MoveOption
                        {
                            From = from,
                            To = to,
                            CanPromote = canPromote,
                            MustPromote = MustPromote(piece.Kind, piece.Owner, y)
                        });
                    }
                    if (target != null || !vector.slide) break;
                    x += vector.x;
                    y += vector.y;
                }
            }
            return result;
        }

        private IEnumerable<(int x, int y, bool slide)> MoveVectors(Piece piece)
        {
            var dir = piece.Owner == PlayerSide.Sente ? -1 : 1;
            if (piece.Kind == PieceKind.Merged && piece.Materials != null)
            {
                var set = new HashSet<string>();
                foreach (var material in piece.Materials)
                {
                    foreach (var vector in MoveVectors(new Piece(material, piece.Owner)))
                    {
                        var key = vector.x + "," + vector.y + "," + vector.slide;
                        if (set.Add(key)) yield return vector;
                    }
                }
                if (piece.Materials.Contains(PieceKind.Pawn) && piece.Materials.Contains(PieceKind.Pawn))
                    yield return (0, dir * 2, false);
                if (piece.Materials.Contains(PieceKind.Pawn) && piece.Materials.Contains(PieceKind.Gold))
                    yield return (0, dir * 2, false);
                yield break;
            }

            switch (piece.Kind)
            {
                case PieceKind.King:
                    foreach (var v in KingLike()) yield return v;
                    break;
                case PieceKind.Gold:
                case PieceKind.ProPawn:
                case PieceKind.ProLance:
                case PieceKind.ProKnight:
                case PieceKind.ProSilver:
                    yield return (0, dir, false); yield return (-1, dir, false); yield return (1, dir, false);
                    yield return (-1, 0, false); yield return (1, 0, false); yield return (0, -dir, false);
                    break;
                case PieceKind.Silver:
                    yield return (0, dir, false); yield return (-1, dir, false); yield return (1, dir, false);
                    yield return (-1, -dir, false); yield return (1, -dir, false);
                    break;
                case PieceKind.Pawn:
                    yield return (0, dir, false);
                    break;
                case PieceKind.Lance:
                    yield return (0, dir, true);
                    break;
                case PieceKind.Knight:
                    yield return (-1, dir * 2, false); yield return (1, dir * 2, false);
                    break;
                case PieceKind.Bishop:
                    yield return (-1, -1, true); yield return (1, -1, true); yield return (-1, 1, true); yield return (1, 1, true);
                    break;
                case PieceKind.Rook:
                    yield return (0, -1, true); yield return (0, 1, true); yield return (-1, 0, true); yield return (1, 0, true);
                    break;
                case PieceKind.Horse:
                    yield return (-1, -1, true); yield return (1, -1, true); yield return (-1, 1, true); yield return (1, 1, true);
                    yield return (0, -1, false); yield return (0, 1, false); yield return (-1, 0, false); yield return (1, 0, false);
                    break;
                case PieceKind.Dragon:
                    yield return (0, -1, true); yield return (0, 1, true); yield return (-1, 0, true); yield return (1, 0, true);
                    yield return (-1, -1, false); yield return (1, -1, false); yield return (-1, 1, false); yield return (1, 1, false);
                    break;
            }
        }

        private static IEnumerable<(int x, int y, bool slide)> KingLike()
        {
            for (var y = -1; y <= 1; y++)
                for (var x = -1; x <= 1; x++)
                    if (x != 0 || y != 0) yield return (x, y, false);
        }

        private bool CanDrop(PieceKind kind, PlayerSide side, int x, int y)
        {
            if (kind == PieceKind.Pawn && HasUnpromotedPawnOnFile(side, x)) return false;
            if ((kind == PieceKind.Pawn || kind == PieceKind.Lance) && IsFinalRank(side, y)) return false;
            if (kind == PieceKind.Knight && IsFinalTwoRanks(side, y)) return false;
            return true;
        }

        private bool WouldBeDropPawnMate(PieceKind kind, BoardPos to)
        {
            if (kind != PieceKind.Pawn) return false;
            var clone = Clone();
            clone.Hands[Turn][kind]--;
            clone.Board[to.X, to.Y] = new Piece(kind, Turn);
            clone.Turn = Opponent(Turn);
            return clone.IsInCheck(clone.Turn) && clone.AllLegalMoves(clone.Turn, false).Count == 0;
        }

        private bool IsLegalAfter(MoveOption move)
        {
            var clone = Clone();
            clone.ApplyWithoutTurnAdvance(move);
            return !clone.IsInCheck(Turn);
        }

        private void ApplyWithoutTurnAdvance(MoveOption move)
        {
            if (move.DropKind.HasValue)
            {
                if (move.IsMerge)
                {
                    var basePiece = Board[move.To.X, move.To.Y];
                    Board[move.To.X, move.To.Y] = new Piece(PieceKind.Merged, Turn, new[] { basePiece.Kind, move.DropKind.Value });
                }
                else Board[move.To.X, move.To.Y] = new Piece(move.DropKind.Value, Turn);
                return;
            }
            var moving = Board[move.From.X, move.From.Y];
            Board[move.From.X, move.From.Y] = null;
            Board[move.To.X, move.To.Y] = moving;
        }

        private ShogiState Clone()
        {
            var clone = new ShogiState { Turn = Turn, Mode = Mode, GameOver = GameOver, Winner = Winner };
            for (var y = 0; y < 9; y++)
                for (var x = 0; x < 9; x++)
                    clone.Board[x, y] = Board[x, y]?.Clone();
            foreach (var side in Hands.Keys)
                foreach (var kv in Hands[side])
                    clone.Hands[side][kv.Key] = kv.Value;
            return clone;
        }

        private void Capture(Piece captured)
        {
            if (captured.Kind == PieceKind.King) return;
            if (captured.Kind == PieceKind.Merged && captured.Materials != null)
            {
                foreach (var material in captured.Materials)
                {
                    var demoted = Demote(material);
                    if (demoted != PieceKind.King) Hands[Turn][demoted]++;
                }
                return;
            }
            Hands[Turn][Demote(captured.Kind)]++;
        }

        private void RememberPosition() => _positionHistory.Add(PositionKey());
        private bool IsRepetition() => _positionHistory.Count(k => k == _positionHistory[_positionHistory.Count - 1]) >= 4;

        private string PositionKey()
        {
            var parts = new List<string> { Turn.ToString() };
            for (var y = 0; y < 9; y++)
                for (var x = 0; x < 9; x++)
                {
                    var p = Board[x, y];
                    parts.Add(p == null ? "." : ((int)p.Owner + ":" + (int)p.Kind));
                }
            foreach (var side in new[] { PlayerSide.Sente, PlayerSide.Gote })
                foreach (var kv in Hands[side].OrderBy(k => k.Key))
                    parts.Add(side + ":" + kv.Key + ":" + kv.Value);
            return string.Join("|", parts);
        }

        private PieceKind? MergePiece(PieceKind board, PieceKind hand)
        {
            var a = Demote(board);
            var b = Demote(hand);
            if (a == PieceKind.King && (b == PieceKind.Pawn || b == PieceKind.Gold)) return PieceKind.Merged;
            if (b == PieceKind.King && (a == PieceKind.Pawn || a == PieceKind.Gold)) return PieceKind.Merged;
            var allowed = new HashSet<string>
            {
                Key(PieceKind.Pawn, PieceKind.Pawn), Key(PieceKind.Pawn, PieceKind.Lance), Key(PieceKind.Pawn, PieceKind.Knight),
                Key(PieceKind.Pawn, PieceKind.Silver), Key(PieceKind.Pawn, PieceKind.Gold), Key(PieceKind.Lance, PieceKind.Knight),
                Key(PieceKind.Lance, PieceKind.Silver), Key(PieceKind.Knight, PieceKind.Silver), Key(PieceKind.Bishop, PieceKind.Pawn),
                Key(PieceKind.Rook, PieceKind.Pawn)
            };
            return allowed.Contains(Key(a, b)) ? PieceKind.Merged : null;
        }

        private static string Key(PieceKind a, PieceKind b) => ((int)Math.Min((int)a, (int)b)) + ":" + ((int)Math.Max((int)a, (int)b));
        public static PlayerSide Opponent(PlayerSide side) => side == PlayerSide.Sente ? PlayerSide.Gote : PlayerSide.Sente;
        public static bool InBoard(int x, int y) => x >= 0 && x < 9 && y >= 0 && y < 9;
        public static bool InPromotionZone(PlayerSide side, int y) => side == PlayerSide.Sente ? y <= 2 : y >= 6;
        public static bool IsFinalRank(PlayerSide side, int y) => side == PlayerSide.Sente ? y == 0 : y == 8;
        public static bool IsFinalTwoRanks(PlayerSide side, int y) => side == PlayerSide.Sente ? y <= 1 : y >= 7;
        public static bool CanPromoteKind(PieceKind kind) => kind == PieceKind.Pawn || kind == PieceKind.Lance || kind == PieceKind.Knight || kind == PieceKind.Silver || kind == PieceKind.Bishop || kind == PieceKind.Rook;
        public static bool MustPromote(PieceKind kind, PlayerSide side, int y) => (kind == PieceKind.Pawn || kind == PieceKind.Lance) && IsFinalRank(side, y) || kind == PieceKind.Knight && IsFinalTwoRanks(side, y);
        public bool HasUnpromotedPawnOnFile(PlayerSide side, int x) { for (var y = 0; y < 9; y++) if (Board[x, y]?.Owner == side && Board[x, y].Kind == PieceKind.Pawn) return true; return false; }
        public static PieceKind Promote(PieceKind kind) => kind == PieceKind.Pawn ? PieceKind.ProPawn : kind == PieceKind.Lance ? PieceKind.ProLance : kind == PieceKind.Knight ? PieceKind.ProKnight : kind == PieceKind.Silver ? PieceKind.ProSilver : kind == PieceKind.Bishop ? PieceKind.Horse : kind == PieceKind.Rook ? PieceKind.Dragon : kind;
        public static PieceKind Demote(PieceKind kind) => kind == PieceKind.ProPawn ? PieceKind.Pawn : kind == PieceKind.ProLance ? PieceKind.Lance : kind == PieceKind.ProKnight ? PieceKind.Knight : kind == PieceKind.ProSilver ? PieceKind.Silver : kind == PieceKind.Horse ? PieceKind.Bishop : kind == PieceKind.Dragon ? PieceKind.Rook : kind;
    }

    public sealed class ShogiBeyondApp : MonoBehaviour
    {
        private const string PlayerNameKey = "shogi_beyond_player_name";
        private readonly Dictionary<PieceKind, int> _costs = new Dictionary<PieceKind, int>
        {
            [PieceKind.Pawn] = 1, [PieceKind.Lance] = 2, [PieceKind.Knight] = 2,
            [PieceKind.Silver] = 3, [PieceKind.Gold] = 3, [PieceKind.Bishop] = 5, [PieceKind.Rook] = 5
        };
        private readonly Dictionary<PieceKind, int> _gachaWeights = new Dictionary<PieceKind, int>
        {
            [PieceKind.Pawn] = 40, [PieceKind.Lance] = 14, [PieceKind.Knight] = 14,
            [PieceKind.Silver] = 10, [PieceKind.Gold] = 10, [PieceKind.Bishop] = 6, [PieceKind.Rook] = 6
        };

        private Canvas _canvas;
        private Font _font;
        private string _playerName;
        private ShogiState _game;
        private GameMode _selectedMode = GameMode.Normal;
        private BoardPos? _selectedBoard;
        private PieceKind? _selectedHand;
        private List<MoveOption> _activeMoves = new List<MoveOption>();
        private readonly PieceKind?[,] _costSetup = new PieceKind?[9, 3];
        private readonly Dictionary<GameMode, int[]> _stats = new Dictionary<GameMode, int[]>();

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Bootstrap()
        {
            if (FindObjectOfType<ShogiBeyondApp>() != null) return;
            var go = new GameObject("Shogi Beyond App");
            DontDestroyOnLoad(go);
            go.AddComponent<ShogiBeyondApp>();
        }

        private void Awake()
        {
            Application.targetFrameRate = 60;
            _font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            if (_font == null) _font = Resources.GetBuiltinResource<Font>("Arial.ttf");
            _playerName = PlayerPrefs.GetString(PlayerNameKey, "");
            LoadStats();
            BuildCanvas();
            ShowTitle();
        }

        private void BuildCanvas()
        {
            var eventSystem = FindObjectOfType<EventSystem>();
            if (eventSystem == null)
            {
                var es = new GameObject("EventSystem");
                es.AddComponent<EventSystem>();
                var inputSystemModule = Type.GetType("UnityEngine.InputSystem.UI.InputSystemUIInputModule, Unity.InputSystem");
                if (inputSystemModule != null) es.AddComponent(inputSystemModule);
                else es.AddComponent<StandaloneInputModule>();
            }

            var canvasGo = new GameObject("Shogi Beyond Canvas");
            _canvas = canvasGo.AddComponent<Canvas>();
            _canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvasGo.AddComponent<CanvasScaler>().uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            canvasGo.GetComponent<CanvasScaler>().referenceResolution = new Vector2(1080, 1920);
            canvasGo.AddComponent<GraphicRaycaster>();
        }

        private void Clear()
        {
            for (var i = _canvas.transform.childCount - 1; i >= 0; i--)
                Destroy(_canvas.transform.GetChild(i).gameObject);
            _selectedBoard = null;
            _selectedHand = null;
            _activeMoves.Clear();
        }

        private RectTransform Panel(string name, Color color)
        {
            Clear();
            var go = new GameObject(name);
            go.transform.SetParent(_canvas.transform, false);
            var image = go.AddComponent<Image>();
            image.color = color;
            var rt = go.GetComponent<RectTransform>();
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = Vector2.zero;
            rt.offsetMax = Vector2.zero;
            return rt;
        }

        private void ShowTitle()
        {
            var root = Panel("Title", Color.black);
            var title = Text(root, "SHOGI\nBEYOND", 112, new Vector2(0.5f, 0.62f), new Vector2(860, 280), Color.white);
            title.fontStyle = FontStyle.BoldAndItalic;
            title.alignment = TextAnchor.MiddleCenter;
            StartCoroutine(FadeIn(title, 0.4f));
            Text(root, "cyan / magenta / lime outline layers", 24, new Vector2(0.5f, 0.50f), new Vector2(700, 60), new Color(0.5f, 0.95f, 1f));
            Button(root, "< < <   START   > > >", new Vector2(0.5f, 0.38f), new Vector2(620, 110), Color.white, () =>
            {
                if (IsBannedOrMaintenance()) ShowGuard(false);
                else if (string.IsNullOrWhiteSpace(_playerName)) ShowName();
                else ShowMode();
            });
        }

        private System.Collections.IEnumerator FadeIn(Graphic graphic, float seconds)
        {
            var color = graphic.color;
            for (var t = 0f; t < seconds; t += Time.deltaTime)
            {
                color.a = Mathf.Clamp01(t / seconds);
                graphic.color = color;
                yield return null;
            }
            color.a = 1f;
            graphic.color = color;
        }

        private bool IsBannedOrMaintenance() => PlayerPrefs.GetInt("ops_maintenance", 0) == 1 || PlayerPrefs.GetInt("ops_ban", 0) == 1;

        private void ShowName()
        {
            var root = Panel("Name", Color.black);
            Text(root, "PLAYER NAME", 64, new Vector2(0.5f, 0.68f), new Vector2(760, 100), Color.white);
            var input = Input(root, string.IsNullOrWhiteSpace(_playerName) ? "" : _playerName, new Vector2(0.5f, 0.55f), new Vector2(760, 92));
            var error = Text(root, "", 28, new Vector2(0.5f, 0.47f), new Vector2(760, 80), new Color(1f, 0.35f, 0.35f));
            Button(root, "SAVE", new Vector2(0.5f, 0.38f), new Vector2(500, 92), Lime(), () =>
            {
                var normalized = NormalizeName(input.text);
                if (normalized.Length < 1)
                {
                    error.text = "Name is required.";
                    return;
                }
                _playerName = normalized.Substring(0, Math.Min(16, normalized.Length));
                PlayerPrefs.SetString(PlayerNameKey, _playerName);
                PlayerPrefs.Save();
                ShowMode();
            });
        }

        private static string NormalizeName(string value)
        {
            return string.Join(" ", (value ?? "").Trim().Split(new[] { ' ', '\t', '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries));
        }

        private void ShowMode()
        {
            var root = Panel("Mode", Color.black);
            Text(root, "SETECT MODE", 64, new Vector2(0.5f, 0.88f), new Vector2(850, 90), Color.white);
            Text(root, "Player: " + _playerName, 30, new Vector2(0.36f, 0.81f), new Vector2(520, 60), Color.white);
            Button(root, "Change", new Vector2(0.75f, 0.81f), new Vector2(220, 64), Color.white, ShowName);
            Button(root, "Online Lobby", new Vector2(0.5f, 0.73f), new Vector2(700, 86), new Color(0.15f, 0.9f, 1f), ShowOnline);

            ModeButton(root, "Normal Shogi", 0.62f, () => StartGame(GameMode.Normal));
            ModeButton(root, "Cost Shogi", 0.53f, ShowCost);
            ModeButton(root, "Merge Shogi", 0.44f, () => StartGame(GameMode.Merge));
            ModeButton(root, "Gacha Shogi", 0.35f, ShowGacha);
            ModeButton(root, "CPU Battle - Coming Soon", 0.26f, () => Toast(root, "CPU Battle is shown in menu only."));
            Text(root, StatsText(), 24, new Vector2(0.5f, 0.14f), new Vector2(840, 140), Color.white);
        }

        private void ModeButton(RectTransform root, string label, float y, Action action)
        {
            var b = Button(root, label, new Vector2(0.5f, y), new Vector2(760, 86), Lime(), action);
            b.GetComponentInChildren<Text>().color = Color.black;
            b.GetComponentInChildren<Text>().fontStyle = FontStyle.Bold;
        }

        private void ShowGacha()
        {
            _selectedMode = GameMode.Gacha;
            var preview = ShogiState.CreateGacha(_gachaWeights);
            var root = Panel("Gacha", Color.black);
            Text(root, "GACHA RESULT", 58, new Vector2(0.5f, 0.9f), new Vector2(820, 88), Color.white);
            DrawMiniBoard(root, preview, new Vector2(0.5f, 0.56f), 760);
            Button(root, "Reroll", new Vector2(0.33f, 0.16f), new Vector2(300, 78), Color.white, ShowGacha);
            Button(root, "Start", new Vector2(0.67f, 0.16f), new Vector2(300, 78), Lime(), () =>
            {
                _game = preview;
                ShowGame();
            });
            Back(root);
        }

        private void ShowCost()
        {
            _selectedMode = GameMode.Cost;
            var root = Panel("Cost", Color.black);
            Text(root, "COST SETUP", 54, new Vector2(0.5f, 0.91f), new Vector2(820, 80), Color.white);
            var cost = CostTotal();
            Text(root, "Cost " + cost + " / 39", 34, new Vector2(0.5f, 0.85f), new Vector2(700, 58), cost <= 39 ? Color.white : Color.red);
            DrawCostEditor(root);
            Button(root, "Clear", new Vector2(0.25f, 0.15f), new Vector2(240, 70), Color.white, () => { Array.Clear(_costSetup, 0, _costSetup.Length); ShowCost(); });
            Button(root, "Favorite Save", new Vector2(0.5f, 0.15f), new Vector2(280, 70), Color.white, SaveCostFavorite);
            Button(root, "Start", new Vector2(0.75f, 0.15f), new Vector2(240, 70), cost <= 39 ? Lime() : Color.gray, () =>
            {
                if (CostTotal() <= 39)
                {
                    _game = ShogiState.CreateCost(_costSetup);
                    ShowGame();
                }
            });
            Button(root, "Load Favorite", new Vector2(0.5f, 0.09f), new Vector2(420, 56), new Color(0.15f, 0.9f, 1f), LoadCostFavorite);
            Back(root);
        }

        private void DrawCostEditor(RectTransform root)
        {
            var pieces = new[] { PieceKind.Pawn, PieceKind.Lance, PieceKind.Knight, PieceKind.Silver, PieceKind.Gold, PieceKind.Bishop, PieceKind.Rook };
            for (var i = 0; i < pieces.Length; i++)
            {
                var kind = pieces[i];
                Button(root, PieceLabel(kind) + "\n" + _costs[kind], new Vector2(0.14f + i * 0.12f, 0.76f), new Vector2(105, 78), Color.white, () =>
                {
                    PlayerPrefs.SetString("cost_selected_piece", kind.ToString());
                });
            }

            var size = 76f;
            for (var row = 0; row < 3; row++)
            {
                for (var x = 0; x < 9; x++)
                {
                    var cx = 0.1f + x * 0.1f;
                    var cy = 0.62f - row * 0.09f;
                    var px = x;
                    var py = row;
                    var fixedKing = px == 4 && py == 2;
                    var label = fixedKing ? "K" : (_costSetup[px, py].HasValue ? PieceLabel(_costSetup[px, py].Value) : "");
                    Button(root, label, new Vector2(cx, cy), new Vector2(size, size), fixedKing ? new Color(1f, 0.8f, 0.25f) : new Color(0.16f, 0.16f, 0.16f), () =>
                    {
                        if (fixedKing) return;
                        var selected = PlayerPrefs.GetString("cost_selected_piece", PieceKind.Pawn.ToString());
                        _costSetup[px, py] = Enum.TryParse(selected, out PieceKind parsed) ? parsed : PieceKind.Pawn;
                        if (ViolatesNifu(px, py)) _costSetup[px, py] = null;
                        ShowCost();
                    });
                }
            }
        }

        private bool ViolatesNifu(int x, int changedRow)
        {
            if (_costSetup[x, changedRow] != PieceKind.Pawn) return false;
            for (var y = 0; y < 3; y++)
                if (y != changedRow && _costSetup[x, y] == PieceKind.Pawn) return true;
            return false;
        }

        private int CostTotal()
        {
            var total = 0;
            foreach (var kind in _costSetup)
                if (kind.HasValue && _costs.TryGetValue(kind.Value, out var cost))
                    total += cost;
            return total;
        }

        private void SaveCostFavorite()
        {
            PlayerPrefs.SetString("cost_favorite_1", SerializeCostSetup());
            PlayerPrefs.Save();
            ShowCost();
        }

        private void LoadCostFavorite()
        {
            DeserializeCostSetup(PlayerPrefs.GetString("cost_favorite_1", ""));
            ShowCost();
        }

        private string SerializeCostSetup()
        {
            var values = new List<string>();
            for (var y = 0; y < 3; y++)
                for (var x = 0; x < 9; x++)
                    values.Add(_costSetup[x, y]?.ToString() ?? "-");
            return string.Join(",", values);
        }

        private void DeserializeCostSetup(string value)
        {
            Array.Clear(_costSetup, 0, _costSetup.Length);
            var parts = value.Split(',');
            if (parts.Length != 27) return;
            var i = 0;
            for (var y = 0; y < 3; y++)
                for (var x = 0; x < 9; x++, i++)
                    if (Enum.TryParse(parts[i], out PieceKind kind))
                        _costSetup[x, y] = kind;
        }

        private void ShowOnline()
        {
            var root = Panel("Online", Color.black);
            Text(root, "ONLINE LOBBY", 58, new Vector2(0.5f, 0.9f), new Vector2(820, 90), Color.white);
            Text(root, "Player ID: local-" + Math.Abs(SystemInfo.deviceUniqueIdentifier.GetHashCode()).ToString("X"), 26, new Vector2(0.5f, 0.82f), new Vector2(900, 60), Color.white);
            Text(root, "Unity build currently uses a local lobby mock. Supabase REST/Realtime can be wired after SDK/API choice.", 25, new Vector2(0.5f, 0.74f), new Vector2(880, 110), new Color(0.65f, 0.9f, 1f));
            Button(root, "Create Room: Gacha", new Vector2(0.5f, 0.62f), new Vector2(700, 78), Lime(), () => Toast(root, "Room " + RandomCode() + " created."));
            Button(root, "Random Match", new Vector2(0.5f, 0.53f), new Vector2(700, 78), Lime(), () => Toast(root, "Matched locally. Starting Gacha."));
            Button(root, "Friend Request Inbox", new Vector2(0.5f, 0.44f), new Vector2(700, 78), Color.white, () => Toast(root, "No incoming requests."));
            Text(root, StatsText(), 26, new Vector2(0.5f, 0.29f), new Vector2(850, 180), Color.white);
            Back(root);
        }

        private static string RandomCode()
        {
            const string chars = "ABCDEFGHJKLMNPQRSTUVWXYZ23456789";
            return new string(Enumerable.Range(0, 6).Select(_ => chars[UnityEngine.Random.Range(0, chars.Length)]).ToArray());
        }

        private void ShowGuard(bool banned)
        {
            var root = Panel("Guard", Color.black);
            Text(root, banned ? "ACCESS LIMITED" : "MAINTENANCE", 64, new Vector2(0.5f, 0.62f), new Vector2(860, 100), Color.white);
            Text(root, banned ? "This account cannot play right now." : "Service is temporarily unavailable.", 30, new Vector2(0.5f, 0.52f), new Vector2(820, 90), Color.white);
            Button(root, "Retry", new Vector2(0.5f, 0.4f), new Vector2(440, 78), Lime(), ShowTitle);
        }

        private void StartGame(GameMode mode)
        {
            if (mode == GameMode.CpuBattle)
            {
                ShowMode();
                return;
            }
            _selectedMode = mode;
            _game = ShogiState.CreateStandard(mode);
            ShowGame();
        }

        private void ShowGame()
        {
            var root = Panel("Game", new Color(0.02f, 0.02f, 0.02f));
            Text(root, _game.Mode + " / Turn: " + _game.Turn, 34, new Vector2(0.5f, 0.95f), new Vector2(900, 60), Color.white);
            if (_game.IsInCheck(_game.Turn) && !_game.GameOver)
                Text(root, "CHECK", 30, new Vector2(0.5f, 0.91f), new Vector2(300, 50), Color.red);
            DrawHands(root, PlayerSide.Gote, 0.82f);
            DrawBoard(root);
            DrawHands(root, PlayerSide.Sente, 0.18f);
            Button(root, "Resign", new Vector2(0.23f, 0.055f), new Vector2(260, 62), Color.white, () =>
            {
                _game.GameOver = true;
                _game.Winner = ShogiState.Opponent(_game.Turn);
                _game.ResultReason = "Resigned";
                FinishGame();
            });
            Button(root, "Menu", new Vector2(0.77f, 0.055f), new Vector2(260, 62), Color.white, ShowMode);

            if (_game.GameOver)
            {
                var result = _game.Winner.HasValue ? (_game.Winner == PlayerSide.Sente ? "SENTE WIN" : "GOTE WIN") : "DRAW";
                Text(root, result + "\n" + _game.ResultReason, 60, new Vector2(0.5f, 0.5f), new Vector2(820, 220), new Color(1f, 0.95f, 0.15f));
                Button(root, "Save Cost Favorite", new Vector2(0.5f, 0.28f), new Vector2(480, 72), _game.Mode == GameMode.Cost ? Lime() : Color.gray, () => { if (_game.Mode == GameMode.Cost) SaveCostFavorite(); });
            }
        }

        private void FinishGame()
        {
            var stats = _stats[_game.Mode];
            if (!_game.Winner.HasValue) stats[2]++;
            else if (_game.Winner.Value == PlayerSide.Sente) stats[0]++;
            else stats[1]++;
            SaveStats();
            ShowGame();
        }

        private void DrawBoard(RectTransform root)
        {
            var boardSize = 900f;
            var cell = boardSize / 9f;
            var board = new GameObject("Board").AddComponent<RectTransform>();
            board.SetParent(root, false);
            board.anchorMin = board.anchorMax = new Vector2(0.5f, 0.5f);
            board.sizeDelta = new Vector2(boardSize, boardSize);
            board.anchoredPosition = Vector2.zero;
            var bg = board.gameObject.AddComponent<Image>();
            bg.color = new Color(0.72f, 0.54f, 0.27f);

            for (var y = 0; y < 9; y++)
            {
                for (var x = 0; x < 9; x++)
                {
                    var pos = new BoardPos(x, y);
                    var piece = _game.Board[x, y];
                    var highlight = _activeMoves.Any(m => m.To.Equals(pos));
                    var last = (_game.LastFrom.HasValue && _game.LastFrom.Value.Equals(pos)) || (_game.LastTo.HasValue && _game.LastTo.Value.Equals(pos));
                    var color = highlight ? new Color(0.65f, 1f, 0.15f) : last ? new Color(0.15f, 0.85f, 1f) : new Color(0.84f, 0.67f, 0.36f);
                    var label = piece == null ? "" : PieceLabel(piece.Kind);
                    var b = Button(board, label, new Vector2((x + 0.5f) / 9f, 1f - (y + 0.5f) / 9f), new Vector2(cell - 4, cell - 4), color, () => OnBoardTap(pos));
                    var t = b.GetComponentInChildren<Text>();
                    t.fontSize = piece?.Kind == PieceKind.Merged ? 24 : 38;
                    t.color = piece?.Owner == PlayerSide.Gote ? new Color(0.12f, 0.12f, 0.12f) : Color.black;
                    if (piece?.Owner == PlayerSide.Gote) t.transform.localEulerAngles = new Vector3(0, 0, 180);
                }
            }
        }

        private void DrawHands(RectTransform root, PlayerSide side, float y)
        {
            var label = side == PlayerSide.Sente ? "Sente hand" : "Gote hand";
            Text(root, label, 24, new Vector2(0.12f, y), new Vector2(220, 46), Color.white);
            var pieces = new[] { PieceKind.Pawn, PieceKind.Lance, PieceKind.Knight, PieceKind.Silver, PieceKind.Gold, PieceKind.Bishop, PieceKind.Rook };
            for (var i = 0; i < pieces.Length; i++)
            {
                var kind = pieces[i];
                var count = _game.Hands[side][kind];
                var color = side == _game.Turn && count > 0 ? Color.white : new Color(0.25f, 0.25f, 0.25f);
                Button(root, PieceLabel(kind) + "x" + count, new Vector2(0.27f + i * 0.085f, y), new Vector2(82, 56), color, () =>
                {
                    if (side != _game.Turn || count <= 0) return;
                    _selectedBoard = null;
                    _selectedHand = kind;
                    _activeMoves = _game.LegalDrops(kind, _game.Mode == GameMode.Merge);
                    ShowGame();
                });
            }
        }

        private void OnBoardTap(BoardPos pos)
        {
            if (_game.GameOver) return;
            var selectedMove = _activeMoves.FirstOrDefault(m => m.To.Equals(pos));
            if (selectedMove != null)
            {
                if (selectedMove.CanPromote && !selectedMove.MustPromote)
                {
                    _game.Apply(selectedMove, true);
                }
                else _game.Apply(selectedMove);

                _selectedBoard = null;
                _selectedHand = null;
                _activeMoves.Clear();
                if (_game.GameOver) FinishGame();
                else ShowGame();
                return;
            }

            var piece = _game.Board[pos.X, pos.Y];
            if (piece != null && piece.Owner == _game.Turn)
            {
                _selectedHand = null;
                _selectedBoard = pos;
                _activeMoves = _game.LegalMovesFrom(pos);
                ShowGame();
                return;
            }

            _selectedBoard = null;
            _selectedHand = null;
            _activeMoves.Clear();
            ShowGame();
        }

        private void DrawMiniBoard(RectTransform root, ShogiState state, Vector2 anchor, float boardSize)
        {
            var holder = new GameObject("MiniBoard").AddComponent<RectTransform>();
            holder.SetParent(root, false);
            holder.anchorMin = holder.anchorMax = anchor;
            holder.sizeDelta = new Vector2(boardSize, boardSize);
            holder.anchoredPosition = Vector2.zero;
            holder.gameObject.AddComponent<Image>().color = new Color(0.72f, 0.54f, 0.27f);
            var cell = boardSize / 9f;
            for (var y = 0; y < 9; y++)
                for (var x = 0; x < 9; x++)
                {
                    var piece = state.Board[x, y];
                    var b = Button(holder, piece == null ? "" : PieceLabel(piece.Kind), new Vector2((x + 0.5f) / 9f, 1f - (y + 0.5f) / 9f), new Vector2(cell - 4, cell - 4), new Color(0.84f, 0.67f, 0.36f), () => { });
                    b.interactable = false;
                    b.GetComponentInChildren<Text>().fontSize = 26;
                }
        }

        private Button Button(Transform root, string label, Vector2 anchor, Vector2 size, Color color, Action action)
        {
            var go = new GameObject("Button");
            go.transform.SetParent(root, false);
            var image = go.AddComponent<Image>();
            image.color = color;
            var button = go.AddComponent<Button>();
            button.onClick.AddListener(() => action());
            var rt = go.GetComponent<RectTransform>();
            rt.anchorMin = rt.anchorMax = anchor;
            rt.sizeDelta = size;
            rt.anchoredPosition = Vector2.zero;
            var text = Text(rt, label, 30, new Vector2(0.5f, 0.5f), size, Color.black);
            text.raycastTarget = false;
            return button;
        }

        private Text Text(Transform root, string value, int size, Vector2 anchor, Vector2 rectSize, Color color)
        {
            var go = new GameObject("Text");
            go.transform.SetParent(root, false);
            var text = go.AddComponent<Text>();
            text.text = value;
            text.font = _font;
            text.fontSize = size;
            text.color = color;
            text.alignment = TextAnchor.MiddleCenter;
            text.horizontalOverflow = HorizontalWrapMode.Wrap;
            text.verticalOverflow = VerticalWrapMode.Truncate;
            var rt = go.GetComponent<RectTransform>();
            rt.anchorMin = rt.anchorMax = anchor;
            rt.sizeDelta = rectSize;
            rt.anchoredPosition = Vector2.zero;
            return text;
        }

        private InputField Input(Transform root, string value, Vector2 anchor, Vector2 size)
        {
            var go = new GameObject("Input");
            go.transform.SetParent(root, false);
            go.AddComponent<Image>().color = Color.white;
            var input = go.AddComponent<InputField>();
            var text = Text(go.transform, value, 34, new Vector2(0.5f, 0.5f), new Vector2(size.x - 28, size.y - 20), Color.black);
            text.alignment = TextAnchor.MiddleLeft;
            input.textComponent = text;
            input.text = value;
            var placeholder = Text(go.transform, "name", 30, new Vector2(0.5f, 0.5f), new Vector2(size.x - 28, size.y - 20), new Color(0.45f, 0.45f, 0.45f));
            placeholder.alignment = TextAnchor.MiddleLeft;
            input.placeholder = placeholder;
            var rt = go.GetComponent<RectTransform>();
            rt.anchorMin = rt.anchorMax = anchor;
            rt.sizeDelta = size;
            return input;
        }

        private void Back(RectTransform root)
        {
            Button(root, "Back", new Vector2(0.12f, 0.055f), new Vector2(210, 58), Color.white, ShowMode);
        }

        private void Toast(RectTransform root, string message)
        {
            Text(root, message, 28, new Vector2(0.5f, 0.2f), new Vector2(850, 80), new Color(1f, 0.95f, 0.15f));
        }

        private static Color Lime() => new Color(0.75f, 1f, 0.02f);

        private static string PieceLabel(PieceKind kind)
        {
            switch (kind)
            {
                case PieceKind.King: return "K";
                case PieceKind.Pawn: return "P";
                case PieceKind.Lance: return "L";
                case PieceKind.Knight: return "N";
                case PieceKind.Silver: return "S";
                case PieceKind.Gold: return "G";
                case PieceKind.Bishop: return "B";
                case PieceKind.Rook: return "R";
                case PieceKind.ProPawn: return "+P";
                case PieceKind.ProLance: return "+L";
                case PieceKind.ProKnight: return "+N";
                case PieceKind.ProSilver: return "+S";
                case PieceKind.Horse: return "H";
                case PieceKind.Dragon: return "D";
                case PieceKind.Merged: return "M";
                default: return "?";
            }
        }

        private void LoadStats()
        {
            foreach (GameMode mode in Enum.GetValues(typeof(GameMode)))
            {
                _stats[mode] = new[]
                {
                    PlayerPrefs.GetInt("stats_" + mode + "_w", 0),
                    PlayerPrefs.GetInt("stats_" + mode + "_l", 0),
                    PlayerPrefs.GetInt("stats_" + mode + "_d", 0)
                };
            }
        }

        private void SaveStats()
        {
            foreach (var kv in _stats)
            {
                PlayerPrefs.SetInt("stats_" + kv.Key + "_w", kv.Value[0]);
                PlayerPrefs.SetInt("stats_" + kv.Key + "_l", kv.Value[1]);
                PlayerPrefs.SetInt("stats_" + kv.Key + "_d", kv.Value[2]);
            }
            PlayerPrefs.Save();
        }

        private string StatsText()
        {
            return string.Join("\n", _stats.Where(kv => kv.Key != GameMode.CpuBattle).Select(kv => kv.Key + "  W:" + kv.Value[0] + " L:" + kv.Value[1] + " D:" + kv.Value[2]));
        }
    }
}
