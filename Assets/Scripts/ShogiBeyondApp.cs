using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Net.WebSockets;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.Networking;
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

    public static class ShogiBeyondTheme
    {
        public static readonly Color Cream = new Color32(238, 232, 215, 255);
        public static readonly Color Ink = new Color32(9, 10, 12, 255);
        public static readonly Color LogoPurple = new Color32(105, 77, 150, 255);
        public static readonly Color Mint = new Color32(140, 218, 206, 255);
        public static readonly Color Seafoam = new Color32(93, 178, 168, 255);
        public static readonly Color Sun = new Color32(255, 205, 35, 255);
        public static readonly Color Coral = new Color32(255, 92, 115, 255);
        public static readonly Color HotPink = new Color32(239, 63, 121, 255);
        public static readonly Color Lime = new Color32(190, 255, 5, 255);
        public static readonly Color SpaceNavy = new Color32(7, 15, 42, 255);
        public static readonly Color DeepNavy = new Color32(10, 22, 55, 255);
        public static readonly Color PanelBlue = new Color32(36, 72, 100, 255);
        public static readonly Color RetroCream = new Color32(255, 222, 153, 255);
        public static readonly Color RetroOrange = new Color32(255, 126, 35, 255);
        public static readonly Color AlertRed = new Color32(245, 55, 52, 255);
        public static readonly Color CyberBlack = new Color32(1, 5, 18, 255);
        public static readonly Color CyberPanel = new Color32(3, 18, 48, 238);
        public static readonly Color CyberCyan = new Color32(31, 221, 255, 255);
        public static readonly Color CyberBlue = new Color32(20, 115, 255, 255);
        public static readonly Color CyberViolet = new Color32(173, 63, 255, 255);
        public static readonly Color CyberPink = new Color32(255, 77, 218, 255);
        public static readonly Color CyberGreen = new Color32(50, 255, 155, 255);

        public static readonly Color[] LogoLayerColors =
        {
            HotPink,
            Coral,
            Sun,
            Seafoam,
            Mint,
            LogoPurple
        };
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
                        ResultReason = "王将を捕獲";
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
        private const string AppBuild = "Unity Supabase build 2026-07-04-01";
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
        private SupabaseConfig _supabaseConfig;
        private SupabaseSession _supabaseSession;
        private string _supabaseStatus = "Not connected.";
        private string _supabaseLastRoomId = "";
        private string _supabaseLastMatchId = "";
        private int _supabaseMoveNumber;
        private string _lastRoomCode = "";
        private string _invitePlayerId = "";
        private string _pollingMatchId = "";
        private string _realtimeMatchId = "";
        private ClientWebSocket _realtimeSocket;
        private CancellationTokenSource _realtimeCts;
        private int _realtimeRef;
        private bool _waitingForOpponent;
        private bool _cleanupRequestedThisSession;
        private bool _modeMenuOpen;
        private bool _modeDebugHideChrome;
        private bool _skipNextModeIntro;
        private RectTransform _modeRoot;
        private RectTransform _modeTitleWindow;
        private RectTransform _modeFrame;
        private bool _waitingInRandomMatch;
        private RectTransform _randomMatchActionMenu;
        private string _gameStatus = "Tap a piece.";
        private ShogiState _game;
        private GameMode _selectedMode = GameMode.Normal;
        private BoardPos? _selectedBoard;
        private PieceKind? _selectedHand;
        private List<MoveOption> _activeMoves = new List<MoveOption>();
        private readonly PieceKind?[,] _costSetup = new PieceKind?[9, 3];
        private readonly Dictionary<GameMode, int[]> _stats = new Dictionary<GameMode, int[]>();
        private readonly Queue<Action> _mainThreadActions = new Queue<Action>();
        private ShogiBoard3DView _board3DView;
        private Camera _board3DCamera;
        private RenderTexture _board3DTexture;
        private Texture2D _cyberTunnelBackgroundTexture;
        private Texture2D _titleLogoTexture;

        private readonly struct Board3DLayout
        {
            public Board3DLayout(Vector2 center, float size)
            {
                Center = center;
                Size = size;
            }

            public Vector2 Center { get; }
            public float Size { get; }
        }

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
            _supabaseConfig = LoadSupabaseConfig();
            LoadStats();
            BuildCanvas();
            ShowTitle();
        }

        private void Update()
        {
            while (true)
            {
                Action action = null;
                lock (_mainThreadActions)
                {
                    if (_mainThreadActions.Count > 0)
                        action = _mainThreadActions.Dequeue();
                }

                if (action == null) break;
                action();
            }
        }

        private void OnDestroy()
        {
            StopRealtimeSubscription();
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
            var root = Panel("Title", ShogiBeyondTheme.CyberBlack);
            DrawCyberBackground(root);
            DrawNeonLogo(root);
            Text(root, AppBuild, 14, new Vector2(0.5f, 0.965f), new Vector2(850, 32), WithAlpha(ShogiBeyondTheme.CyberCyan, 0.7f));
            var start = Button(root, "TAP TO START", new Vector2(0.5f, 0.195f), new Vector2(620, 90), WithAlpha(ShogiBeyondTheme.CyberPanel, 0.01f), () =>
            {
                if (IsBannedOrMaintenance()) ShowGuard(false);
                else if (string.IsNullOrWhiteSpace(_playerName)) ShowName();
                else ShowMode();
            });
            var startText = start.GetComponentInChildren<Text>();
            startText.color = ShogiBeyondTheme.RetroCream;
            startText.fontStyle = FontStyle.Bold;
            startText.fontSize = 34;
        }

        private void DrawCyberBackground(RectTransform root)
        {
            DrawCyberTunnelBackground(root);
        }

        private void DrawCyberTunnelBackground(RectTransform root)
        {
            var raw = new GameObject("CyberTunnelBackground").AddComponent<RawImage>();
            raw.transform.SetParent(root, false);
            var rt = raw.GetComponent<RectTransform>();
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = Vector2.zero;
            rt.offsetMax = Vector2.zero;
            raw.raycastTarget = false;
            raw.texture = EnsureCyberTunnelBackgroundTexture();
            raw.color = raw.texture == null ? ShogiBeyondTheme.CyberBlack : Color.white;
            if (raw.texture != null)
                ApplyCoverUv(raw, raw.texture);
        }

        private static void ApplyCoverUv(RawImage raw, Texture texture)
        {
            var screenAspect = Screen.height <= 0 ? 9f / 16f : (float)Screen.width / Screen.height;
            var textureAspect = texture.height <= 0 ? screenAspect : (float)texture.width / texture.height;
            if (screenAspect > textureAspect)
            {
                var visibleHeight = Mathf.Clamp01(textureAspect / screenAspect);
                raw.uvRect = new Rect(0f, (1f - visibleHeight) * 0.5f, 1f, visibleHeight);
            }
            else
            {
                var visibleWidth = Mathf.Clamp01(screenAspect / textureAspect);
                raw.uvRect = new Rect((1f - visibleWidth) * 0.5f, 0f, visibleWidth, 1f);
            }
        }

        private void DrawCircuitBolts(RectTransform root, Color a, Color b)
        {
            var paths = new[]
            {
                new[] { new Vector2(0.08f, 0.78f), new Vector2(0.18f, 0.73f), new Vector2(0.2f, 0.66f), new Vector2(0.31f, 0.61f) },
                new[] { new Vector2(0.92f, 0.77f), new Vector2(0.8f, 0.71f), new Vector2(0.75f, 0.64f), new Vector2(0.64f, 0.6f) },
                new[] { new Vector2(0.08f, 0.37f), new Vector2(0.19f, 0.42f), new Vector2(0.31f, 0.39f), new Vector2(0.39f, 0.45f) },
                new[] { new Vector2(0.92f, 0.34f), new Vector2(0.78f, 0.39f), new Vector2(0.69f, 0.35f), new Vector2(0.58f, 0.42f) }
            };
            for (var i = 0; i < paths.Length; i++)
            {
                var color = i % 2 == 0 ? a : b;
                for (var p = 0; p < paths[i].Length - 1; p++)
                    DrawGridLine(root, paths[i][p], paths[i][p + 1], color, 0.55f, 5f);
            }
        }

        private void DrawNeonLogo(RectTransform root)
        {
            var texture = EnsureTitleLogoTexture();
            if (texture == null)
            {
                var fallback = Text(root, "SHOGI\nBEYOND", 92, new Vector2(0.5f, 0.775f), new Vector2(900, 260), Color.white);
                fallback.fontStyle = FontStyle.BoldAndItalic;
                fallback.alignment = TextAnchor.MiddleCenter;
                return;
            }

            var logo = new GameObject("TitleLogo").AddComponent<RawImage>();
            logo.transform.SetParent(root, false);
            logo.raycastTarget = false;
            logo.texture = texture;
            logo.color = Color.white;
            var rt = logo.GetComponent<RectTransform>();
            rt.anchorMin = new Vector2(0f, 0.78f);
            rt.anchorMax = new Vector2(1f, 0.78f);
            rt.offsetMin = new Vector2(0f, 0f);
            rt.offsetMax = new Vector2(0f, 0f);
            var parentWidth = root.rect.width > 0f ? root.rect.width : 1080f;
            var aspect = texture.width > 0 ? (float)texture.height / texture.width : 0.66f;
            rt.sizeDelta = new Vector2(0f, parentWidth * aspect);
            rt.anchoredPosition = Vector2.zero;
        }

        private void DrawHologramPedestal(RectTransform root, Vector2 anchor, float width)
        {
            AstroBlock(root, anchor + new Vector2(0f, -0.065f), new Vector2(width, 68), WithAlpha(ShogiBeyondTheme.CyberBlue, 0.4f), 0f, 8);
            AstroBlock(root, anchor + new Vector2(0f, -0.035f), new Vector2(width * 0.72f, 18), ShogiBeyondTheme.CyberCyan, 0f, 8);
            AstroBlock(root, anchor + new Vector2(0f, -0.02f), new Vector2(width * 0.5f, 8), WithAlpha(Color.white, 0.85f), 0f, 5);
            DrawOrbitCluster(root, anchor + new Vector2(0f, -0.04f), width * 0.9f, 4, WithAlpha(ShogiBeyondTheme.CyberViolet, 0.22f));
        }

        private void DrawCyberShogiPiece(Transform root, Vector2 anchor, Vector2 size, Color glow, string label)
        {
            var holder = new GameObject("CyberPiece").AddComponent<RectTransform>();
            holder.SetParent(root, false);
            holder.anchorMin = holder.anchorMax = anchor;
            holder.sizeDelta = size;
            holder.anchoredPosition = Vector2.zero;

            UiBlock(holder, new Vector2(18, -24), size * 0.92f, WithAlpha(glow, 0.18f), 28);
            UiBlock(holder, new Vector2(0, 0), size, WithAlpha(ShogiBeyondTheme.CyberCyan, 0.95f), 30);
            UiBlock(holder, new Vector2(0, -12), size - new Vector2(34, 42), WithAlpha(ShogiBeyondTheme.CyberPanel, 0.96f), 22);
            UiBlock(holder, new Vector2(0, size.y * 0.2f), new Vector2(size.x * 0.68f, 8), WithAlpha(Color.white, 0.7f), 4);
            var mark = Text(holder, label, 126, new Vector2(0.5f, 0.5f), size - new Vector2(60, 80), glow);
            mark.fontStyle = FontStyle.Bold;
            var outline = mark.gameObject.AddComponent<Outline>();
            outline.effectColor = WithAlpha(Color.white, 0.9f);
            outline.effectDistance = new Vector2(2, -2);
        }

        private void DrawCyberMiniPiece(Transform root, Vector2 anchor, Vector2 size, Color glow, string label)
        {
            AstroBlock(root, anchor + new Vector2(0.004f, -0.004f), size + new Vector2(10, 10), WithAlpha(glow, 0.26f), 0f, 8);
            AstroBlock(root, anchor, size, glow, 0f, 8);
            AstroBlock(root, anchor, size - new Vector2(10, 12), WithAlpha(ShogiBeyondTheme.CyberPanel, 0.96f), 0f, 6);
            var text = Text(root, label, Mathf.RoundToInt(size.y * 0.42f), anchor, size - new Vector2(8, 8), glow);
            text.fontStyle = FontStyle.Bold;
            text.raycastTarget = false;
        }

        private RectTransform CyberPanel(Transform root, string name, Vector2 anchor, Vector2 size)
        {
            var panel = LocalContainer(root, name, Vector2.zero, size);
            panel.anchorMin = panel.anchorMax = anchor;
            panel.anchoredPosition = Vector2.zero;
            UiBlock(panel, new Vector2(10, -10), size + new Vector2(12, 12), WithAlpha(ShogiBeyondTheme.CyberBlue, 0.2f), 22);
            UiBlock(panel, Vector2.zero, size, WithAlpha(ShogiBeyondTheme.CyberCyan, 0.92f), 20);
            UiBlock(panel, Vector2.zero, size - new Vector2(6, 6), WithAlpha(ShogiBeyondTheme.CyberPanel, 0.94f), 18);
            return panel;
        }

        private Button CyberButton(Transform root, string label, Vector2 anchor, Vector2 size, Color accent, Action action)
        {
            AstroBlock(root, anchor + new Vector2(0.006f, -0.004f), size + new Vector2(14, 14), WithAlpha(accent, 0.3f), 0f, 14);
            AstroBlock(root, anchor, size + new Vector2(8, 8), accent, 0f, 12);
            var button = Button(root, label, anchor, size, WithAlpha(ShogiBeyondTheme.CyberPanel, 0.88f), action);
            var image = button.GetComponent<Image>();
            image.sprite = RoundedSprite(12);
            image.type = Image.Type.Sliced;
            var text = button.GetComponentInChildren<Text>();
            text.color = Color.white;
            text.fontStyle = FontStyle.Bold;
            text.fontSize = 32;
            return button;
        }

        private void DrawBottomNav(RectTransform root, string[] labels)
        {
            var count = labels.Length;
            var width = 255f;
            for (var i = 0; i < count; i++)
            {
                var x = 0.18f + i * (0.64f / Mathf.Max(1, count - 1));
                CyberButton(root, labels[i], new Vector2(x, 0.075f), new Vector2(width, 86), WithAlpha(ShogiBeyondTheme.CyberBlue, 0.7f), () => { });
            }
        }

        private void DrawLayeredTitleLogo(RectTransform root)
        {
            var finalOffsets = new[]
            {
                new Vector2(48, -48),
                new Vector2(38, -38),
                new Vector2(29, -29),
                new Vector2(20, -20),
                new Vector2(11, -11),
                Vector2.zero
            };

            var layers = new List<Text>();
            for (var i = 0; i < ShogiBeyondTheme.LogoLayerColors.Length; i++)
            {
                var layer = LogoText(root, ShogiBeyondTheme.LogoLayerColors[i], finalOffsets[i], i == ShogiBeyondTheme.LogoLayerColors.Length - 1);
                layers.Add(layer);
            }

            StartCoroutine(AnimateLayeredLogo(layers, finalOffsets));
        }

        private Text LogoText(RectTransform root, Color color, Vector2 finalOffset, bool topLayer)
        {
            var text = Text(root, "SHOGI\nBEYOND", 148, new Vector2(0.5f, 0.62f), new Vector2(960, 440), color);
            text.fontStyle = FontStyle.Bold;
            text.alignment = TextAnchor.MiddleCenter;
            text.horizontalOverflow = HorizontalWrapMode.Overflow;
            text.verticalOverflow = VerticalWrapMode.Overflow;
            text.resizeTextForBestFit = true;
            text.resizeTextMinSize = 72;
            text.resizeTextMaxSize = 156;
            var outline = text.gameObject.AddComponent<Outline>();
            outline.effectColor = ShogiBeyondTheme.Ink;
            outline.effectDistance = topLayer ? new Vector2(7, -7) : new Vector2(4, -4);
            var rt = text.GetComponent<RectTransform>();
            rt.anchoredPosition = finalOffset + new Vector2(-520, 330);
            var c = text.color;
            c.a = 0f;
            text.color = c;
            return text;
        }

        private System.Collections.IEnumerator AnimateLayeredLogo(List<Text> layers, Vector2[] finalOffsets)
        {
            for (var i = 0; i < layers.Count; i++)
            {
                StartCoroutine(SlideLogoLayer(layers[i], finalOffsets[i], i * 0.055f));
            }

            yield return new WaitForSeconds((layers.Count - 1) * 0.055f + 0.42f + 0.14f + 0.12f);
        }

        private System.Collections.IEnumerator SlideLogoLayer(Text layer, Vector2 finalOffset, float delay)
        {
            yield return new WaitForSeconds(delay);
            var rt = layer.GetComponent<RectTransform>();
            var start = finalOffset + new Vector2(-520, 330);
            var overshoot = finalOffset + new Vector2(24, -24);
            var backSwing = finalOffset + new Vector2(-10, 10);
            var color = layer.color;

            for (var t = 0f; t < 0.42f; t += Time.deltaTime)
            {
                var p = EaseOutBack(Mathf.Clamp01(t / 0.42f));
                rt.anchoredPosition = Vector2.LerpUnclamped(start, overshoot, p);
                color.a = Mathf.Clamp01(t / 0.2f);
                layer.color = color;
                yield return null;
            }

            for (var t = 0f; t < 0.14f; t += Time.deltaTime)
            {
                var p = EaseOutCubic(Mathf.Clamp01(t / 0.14f));
                rt.anchoredPosition = Vector2.Lerp(overshoot, backSwing, p);
                yield return null;
            }

            for (var t = 0f; t < 0.12f; t += Time.deltaTime)
            {
                var p = EaseOutCubic(Mathf.Clamp01(t / 0.12f));
                rt.anchoredPosition = Vector2.Lerp(backSwing, finalOffset, p);
                yield return null;
            }

            rt.anchoredPosition = finalOffset;
        }

        private static float EaseOutBack(float x)
        {
            const float c1 = 1.70158f;
            const float c3 = c1 + 1f;
            return 1f + c3 * Mathf.Pow(x - 1f, 3f) + c1 * Mathf.Pow(x - 1f, 2f);
        }

        private static float EaseOutCubic(float x)
        {
            return 1f - Mathf.Pow(1f - x, 3f);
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
            var root = Panel("Name", ShogiBeyondTheme.CyberBlack);
            DrawCyberBackground(root);
            CyberPanel(root, "NamePanel", new Vector2(0.5f, 0.53f), new Vector2(960, 1260));
            Text(root, "\u30e6\u30fc\u30b6\u30fc\u540d\u3092\u5165\u529b\u3057\u3066\u304f\u3060\u3055\u3044", 34, new Vector2(0.5f, 0.82f), new Vector2(850, 70), Color.white).fontStyle = FontStyle.Bold;
            DrawCyberAvatar(root, new Vector2(0.5f, 0.66f), 250f, ShogiBeyondTheme.CyberCyan);
            var input = Input(root, string.IsNullOrWhiteSpace(_playerName) ? "Player_0824" : _playerName, new Vector2(0.5f, 0.455f), new Vector2(760, 92));
            var error = Text(root, "", 24, new Vector2(0.5f, 0.405f), new Vector2(760, 60), ShogiBeyondTheme.Coral);
            Text(root, "\u203b\u5f8c\u304b\u3089\u5909\u66f4\u3067\u304d\u307e\u3059", 22, new Vector2(0.5f, 0.36f), new Vector2(760, 48), WithAlpha(Color.white, 0.78f));
            CyberButton(root, "\u6c7a\u5b9a", new Vector2(0.5f, 0.245f), new Vector2(620, 110), ShogiBeyondTheme.CyberCyan, () =>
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
                StartCoroutine(SupabaseSaveProfileThenShowMode());
            });
            CyberButton(root, "TITLE", new Vector2(0.5f, 0.13f), new Vector2(330, 72), ShogiBeyondTheme.CyberBlue, ShowTitle);
        }

        private void DrawCyberAvatar(Transform root, Vector2 anchor, float diameter, Color accent)
        {
            AstroCircle(root, anchor, new Vector2(diameter + 54, diameter + 54), WithAlpha(accent, 0.22f));
            AstroCircle(root, anchor, new Vector2(diameter + 22, diameter + 22), WithAlpha(accent, 0.85f));
            AstroCircle(root, anchor, new Vector2(diameter - 18, diameter - 18), WithAlpha(ShogiBeyondTheme.CyberPanel, 0.92f));
            AstroCircle(root, anchor + new Vector2(0f, 0.036f), new Vector2(diameter * 0.28f, diameter * 0.28f), accent);
            AstroCircle(root, anchor + new Vector2(0f, -0.04f), new Vector2(diameter * 0.58f, diameter * 0.36f), accent);
        }

        private static string NormalizeName(string value)
        {
            return string.Join(" ", (value ?? "").Trim().Split(new[] { ' ', '\t', '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries));
        }

        private void ShowMode()
        {
            var root = Panel("Mode", ShogiBeyondTheme.CyberBlack);
            _modeRoot = root;
            DrawCyberBackground(root);
            var animateIntro = !_skipNextModeIntro;
            _skipNextModeIntro = false;

            DrawDebugChromeToggle(root);
            if (_modeDebugHideChrome)
                return;

            Text(root, AppBuild, 14, new Vector2(0.5f, 0.985f), new Vector2(900, 28), WithAlpha(ShogiBeyondTheme.CyberCyan, 0.75f));
            DrawPlayerHud(root, new Vector2(0.24f, 0.925f), _playerName, "RANK 1", ShogiBeyondTheme.CyberCyan);
            Text(root, "\u25c6 1250  \u2726 150", 28, new Vector2(0.69f, 0.925f), new Vector2(300, 54), ShogiBeyondTheme.Sun).fontStyle = FontStyle.Bold;
            var titleWindow = DrawModeTitleWindow(root, new Vector2(0.5f, 0.83f), new Vector2(730, 92));
            _modeTitleWindow = titleWindow;
            if (animateIntro) StartCoroutine(AnimateIntroPanel(titleWindow, new Vector2(-140, 0), 0f, 0.18f));
            DrawHamburger(root, new Vector2(0.91f, 0.925f));

            var modeFrame = CyberPanel(root, "ModeFrame", new Vector2(0.5f, 0.49f), new Vector2(930, 980));
            _modeFrame = modeFrame;
            if (animateIntro) StartCoroutine(AnimateIntroPanel(modeFrame, new Vector2(180, 0), 0.03f, 0.2f));

            var modeButtons = LocalContainer(modeFrame, "ModeButtons", Vector2.zero, new Vector2(860, 860));
            CyberModeCard(modeButtons, "\u30ce\u30fc\u30de\u30eb\u30e2\u30fc\u30c9", "\u901a\u5e38\u306e\u5c06\u68cb\u30eb\u30fc\u30eb\u3067\u5bfe\u6226\u3057\u307e\u3059", "\u2655", new Vector2(0, 295), ShogiBeyondTheme.CyberCyan, () => StartCoroutine(ShowModeActionMenu(modeFrame, modeButtons, GameMode.Normal)));
            CyberModeCard(modeButtons, "\u30b3\u30b9\u30c8\u30e2\u30fc\u30c9", "\u30b3\u30b9\u30c8\u5185\u3067\u81ea\u7531\u306b\u99d2\u3092\u914d\u7f6e\uff01", "C", new Vector2(0, 145), ShogiBeyondTheme.CyberGreen, () => StartCoroutine(ShowModeActionMenu(modeFrame, modeButtons, GameMode.Cost)));
            CyberModeCard(modeButtons, "\u30ac\u30c1\u30e3\u30e2\u30fc\u30c9", "\u521d\u671f\u914d\u7f6e\u304c\u30e9\u30f3\u30c0\u30e0\uff01", "\u25ce", new Vector2(0, -5), ShogiBeyondTheme.CyberViolet, () => StartCoroutine(ShowModeActionMenu(modeFrame, modeButtons, GameMode.Gacha)));
            CyberModeCard(modeButtons, "\u5408\u4f53\u30e2\u30fc\u30c9", "\u99d2\u3092\u5408\u4f53\u3055\u305b\u3066\u5f37\u5316\uff01", "\u2699", new Vector2(0, -155), ShogiBeyondTheme.RetroOrange, () => StartCoroutine(ShowModeActionMenu(modeFrame, modeButtons, GameMode.Merge)));
            CyberModeCard(modeButtons, "CPU\u5bfe\u6226", "CPU\u3068\u5bfe\u5c40\u3057\u307e\u3059", "\u25a3", new Vector2(0, -305), ShogiBeyondTheme.PanelBlue, () => Toast(root, "CPU Battle is shown in menu only."));

            DrawBottomNav(root, new[] { "\u30db\u30fc\u30e0", "\u30d5\u30ec\u30f3\u30c9", "\u5bfe\u5c40\u5c65\u6b74", "\u30b7\u30e7\u30c3\u30d7", "\u8a2d\u5b9a" });

            if (_modeMenuOpen)
                DrawModeMenu(root);
        }

        private void DrawPlayerHud(RectTransform root, Vector2 anchor, string name, string rank, Color accent)
        {
            CyberPanel(root, "PlayerHud", anchor, new Vector2(420, 105));
            DrawCyberAvatar(root, anchor + new Vector2(-0.16f, 0f), 64f, accent);
            Text(root, string.IsNullOrWhiteSpace(name) ? "Player_0824" : name, 24, anchor + new Vector2(0.02f, 0.018f), new Vector2(250, 35), Color.white).alignment = TextAnchor.MiddleLeft;
            Text(root, rank, 20, anchor + new Vector2(0.02f, -0.012f), new Vector2(250, 30), WithAlpha(Color.white, 0.8f)).alignment = TextAnchor.MiddleLeft;
            AstroBlock(root, anchor + new Vector2(0.07f, -0.037f), new Vector2(220, 8), WithAlpha(accent, 0.85f), 0f, 5);
        }

        private void CyberModeCard(Transform root, string title, string subtitle, string icon, Vector2 position, Color accent, Action action)
        {
            UiBlock(root, position + new Vector2(12, -12), new Vector2(805, 120), WithAlpha(accent, 0.22f), 12);
            UiBlock(root, position, new Vector2(805, 120), accent, 12);
            UiBlock(root, position, new Vector2(785, 104), WithAlpha(ShogiBeyondTheme.CyberPanel, 0.95f), 8);
            var button = LocalButton(root, "", position, new Vector2(805, 120), WithAlpha(Color.clear, 0.01f), action);
            var iconText = Text(root, icon, 58, new Vector2(0.5f, 0.5f), new Vector2(105, 95), accent);
            iconText.GetComponent<RectTransform>().anchoredPosition = position + new Vector2(-315, 0);
            iconText.fontStyle = FontStyle.Bold;
            Text(root, title, 31, new Vector2(0.5f, 0.5f), new Vector2(520, 46), Color.white).GetComponent<RectTransform>().anchoredPosition = position + new Vector2(70, 20);
            var sub = Text(root, subtitle, 20, new Vector2(0.5f, 0.5f), new Vector2(520, 40), WithAlpha(Color.white, 0.78f));
            sub.GetComponent<RectTransform>().anchoredPosition = position + new Vector2(70, -28);
            sub.alignment = TextAnchor.MiddleLeft;
            button.transform.SetAsLastSibling();
        }

        private RectTransform DrawModeTitleWindow(RectTransform root, Vector2 anchor, Vector2 size)
        {
            var frame = new GameObject("ModeTitleWindow").AddComponent<RectTransform>();
            frame.SetParent(root, false);
            var leftAttached = anchor.x <= 0.01f;
            frame.pivot = leftAttached ? new Vector2(0f, 0.5f) : new Vector2(0.5f, 0.5f);
            frame.anchorMin = frame.anchorMax = anchor;
            frame.sizeDelta = size;
            frame.anchoredPosition = Vector2.zero;

            var image = frame.gameObject.AddComponent<Image>();
            image.sprite = EdgeTrapezoidWindowSprite();
            image.type = Image.Type.Simple;
            image.color = Color.white;
            image.raycastTarget = false;
            var title = Text(frame, "MODE SELECT", 40, leftAttached ? new Vector2(0f, 0.5f) : new Vector2(0.5f, 0.5f), new Vector2(size.x - 70, size.y - 20), ShogiBeyondTheme.CyberPink);
            title.GetComponent<RectTransform>().pivot = leftAttached ? new Vector2(0f, 0.5f) : new Vector2(0.5f, 0.5f);
            title.GetComponent<RectTransform>().anchoredPosition = leftAttached ? new Vector2(22f, 0f) : Vector2.zero;
            title.fontStyle = FontStyle.Bold;
            var outline = title.gameObject.AddComponent<Outline>();
            outline.effectColor = ShogiBeyondTheme.CyberCyan;
            outline.effectDistance = new Vector2(2, -2);
            return frame;
        }

        private static Sprite _edgeTrapezoidWindowSprite;

        private static Sprite EdgeTrapezoidWindowSprite()
        {
            if (_edgeTrapezoidWindowSprite != null)
                return _edgeTrapezoidWindowSprite;

            const int width = 560;
            const int height = 92;
            const int slant = 42;
            const int border = 8;
            var fill = new Color32(5, 9, 27, 255);
            var texture = new Texture2D(width, height, TextureFormat.RGBA32, false);
            texture.wrapMode = TextureWrapMode.Clamp;
            var clear = new Color32(0, 0, 0, 0);
            var pixels = new Color32[width * height];
            for (var i = 0; i < pixels.Length; i++)
                pixels[i] = clear;

            var outer = BuildTitleWindowPolygon(width, height, slant, 12);
            var inner = BuildTitleWindowPolygon(width - 12, height - border * 2, slant - 10, 8);
            OffsetPolygon(inner, 0f, border);

            for (var y = 0; y < height; y++)
            {
                for (var x = 0; x < width; x++)
                {
                    var p = new Vector2(x + 0.5f, y + 0.5f);
                    if (!PointInPolygon(p, outer))
                        continue;
                    pixels[y * width + x] = PointInPolygon(p, inner) ? (Color32)fill : (Color32)ShogiBeyondTheme.RetroCream;
                }
            }

            texture.SetPixels32(pixels);
            texture.Apply();
            _edgeTrapezoidWindowSprite = Sprite.Create(texture, new Rect(0, 0, width, height), new Vector2(0f, 0.5f), 100f);
            return _edgeTrapezoidWindowSprite;
        }

        private static List<Vector2> BuildTitleWindowPolygon(float width, float height, float slant, float radius)
        {
            var topRight = new Vector2(width, height);
            var bottomRight = new Vector2(width - slant, 0f);
            var side = (bottomRight - topRight).normalized;
            var points = new List<Vector2>
            {
                new Vector2(0f, height),
                new Vector2(width - radius, height)
            };
            AddCurvePoints(points, topRight, new Vector2(width - radius, height), topRight + side * radius, 8);
            points.Add(bottomRight - side * radius);
            AddCurvePoints(points, bottomRight, bottomRight - side * radius, bottomRight + Vector2.left * radius, 8);
            points.Add(Vector2.zero);
            return points;
        }

        private static void AddCurvePoints(List<Vector2> points, Vector2 control, Vector2 start, Vector2 end, int segments)
        {
            for (var i = 1; i <= segments; i++)
            {
                var t = i / (float)segments;
                var a = Vector2.Lerp(start, control, t);
                var b = Vector2.Lerp(control, end, t);
                points.Add(Vector2.Lerp(a, b, t));
            }
        }

        private static void OffsetPolygon(List<Vector2> points, float x, float y)
        {
            for (var i = 0; i < points.Count; i++)
                points[i] += new Vector2(x, y);
        }

        private static bool PointInPolygon(Vector2 point, List<Vector2> polygon)
        {
            var inside = false;
            for (int i = 0, j = polygon.Count - 1; i < polygon.Count; j = i++)
            {
                var pi = polygon[i];
                var pj = polygon[j];
                if ((pi.y > point.y) == (pj.y > point.y))
                    continue;
                var x = (pj.x - pi.x) * (point.y - pi.y) / (pj.y - pi.y) + pi.x;
                if (point.x < x)
                    inside = !inside;
            }
            return inside;
        }

        private System.Collections.IEnumerator AnimateIntroPanel(RectTransform target, Vector2 startOffset, float delay, float duration)
        {
            if (target == null) yield break;
            var group = EnsureCanvasGroup(target.gameObject);
            var end = target.anchoredPosition;
            var start = end + startOffset;
            target.anchoredPosition = start;
            group.alpha = 0f;
            group.blocksRaycasts = false;

            if (delay > 0f)
                yield return new WaitForSeconds(delay);

            var elapsed = 0f;
            while (target != null && elapsed < duration)
            {
                elapsed += Time.deltaTime;
                var t = Mathf.Clamp01(elapsed / duration);
                var eased = Mathf.SmoothStep(0f, 1f, t);
                target.anchoredPosition = Vector2.LerpUnclamped(start, end, eased);
                group.alpha = eased;
                yield return null;
            }

            if (target == null) yield break;
            target.anchoredPosition = end;
            group.alpha = 1f;
            group.blocksRaycasts = true;
        }

        private System.Collections.IEnumerator AnimateModeTileAppear(RectTransform target, float delay)
        {
            if (target == null) yield break;
            var group = EnsureCanvasGroup(target.gameObject);
            group.alpha = 0f;
            group.blocksRaycasts = false;
            target.localScale = new Vector3(1.08f, 1.08f, 1f);

            if (delay > 0f)
                yield return new WaitForSeconds(delay);

            const float duration = 0.24f;
            var elapsed = 0f;
            while (target != null && elapsed < duration)
            {
                elapsed += Time.deltaTime;
                var t = Mathf.Clamp01(elapsed / duration);
                var eased = Mathf.SmoothStep(0f, 1f, t);
                var flicker = t < 0.82f ? 0.08f * Mathf.Sin(Time.time * 85f + delay * 31f) : 0f;
                group.alpha = Mathf.Clamp01(eased + flicker);
                var scale = Mathf.Lerp(1.08f, 1f, eased);
                target.localScale = new Vector3(scale, scale, 1f);
                yield return null;
            }

            if (target == null) yield break;
            group.alpha = 1f;
            group.blocksRaycasts = true;
            target.localScale = Vector3.one;
        }

        private System.Collections.IEnumerator AnimateModeSelectionTransition(RectTransform root, RectTransform titleWindow, RectTransform modeFrame, IEnumerator next)
        {
            var blocker = new GameObject("ModeTransitionBlocker");
            blocker.transform.SetParent(root, false);
            var blockerImage = blocker.AddComponent<Image>();
            blockerImage.color = new Color(0f, 0f, 0f, 0f);
            blockerImage.raycastTarget = true;
            var blockerRt = blocker.GetComponent<RectTransform>();
            blockerRt.anchorMin = Vector2.zero;
            blockerRt.anchorMax = Vector2.one;
            blockerRt.offsetMin = Vector2.zero;
            blockerRt.offsetMax = Vector2.zero;
            blocker.transform.SetAsLastSibling();

            var titleGroup = EnsureCanvasGroup(titleWindow.gameObject);
            var frameGroup = EnsureCanvasGroup(modeFrame.gameObject);
            var titleStart = titleWindow.anchoredPosition;
            var frameStart = modeFrame.anchoredPosition;
            var elapsed = 0f;
            const float duration = 0.11f;

            while (elapsed < duration && titleWindow != null && modeFrame != null)
            {
                elapsed += Time.deltaTime;
                var t = Mathf.Clamp01(elapsed / duration);
                var eased = Mathf.SmoothStep(0f, 1f, t);
                titleWindow.anchoredPosition = titleStart + new Vector2(-220f * eased, 0f);
                modeFrame.anchoredPosition = frameStart + new Vector2(260f * eased, 0f);
                titleGroup.alpha = 1f - eased;
                frameGroup.alpha = 1f - eased;
                blockerImage.color = new Color(0f, 0f, 0f, Mathf.Lerp(0f, 0.92f, eased));
                yield return null;
            }

            if (next != null)
                yield return next;
        }

        private void FadeInCurrentScreenFromBlack(float startAlpha = 0.92f, float duration = 0.18f)
        {
            StartCoroutine(FadeInCurrentScreenFromBlackRoutine(startAlpha, duration));
        }

        private System.Collections.IEnumerator FadeInCurrentScreenFromBlackRoutine(float startAlpha, float duration)
        {
            if (_canvas == null) yield break;
            var overlay = new GameObject("ScreenBlackFade");
            overlay.transform.SetParent(_canvas.transform, false);
            var image = overlay.AddComponent<Image>();
            image.color = new Color(0f, 0f, 0f, startAlpha);
            image.raycastTarget = true;
            var rt = overlay.GetComponent<RectTransform>();
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = Vector2.zero;
            rt.offsetMax = Vector2.zero;
            overlay.transform.SetAsLastSibling();

            var elapsed = 0f;
            while (elapsed < duration && image != null)
            {
                elapsed += Time.deltaTime;
                var t = Mathf.Clamp01(elapsed / duration);
                image.color = new Color(0f, 0f, 0f, Mathf.Lerp(startAlpha, 0f, t));
                yield return null;
            }

            if (overlay != null)
                Destroy(overlay);
        }

        private System.Collections.IEnumerator AnimateCurrentModeSelectionTransition(IEnumerator next)
        {
            if (_modeRoot != null && _modeTitleWindow != null && _modeFrame != null)
                yield return AnimateModeSelectionTransition(_modeRoot, _modeTitleWindow, _modeFrame, next);
            else if (next != null)
                yield return next;
        }

        private CanvasGroup EnsureCanvasGroup(GameObject target)
        {
            var group = target.GetComponent<CanvasGroup>();
            return group != null ? group : target.AddComponent<CanvasGroup>();
        }

        private RectTransform LocalContainer(Transform root, string name, Vector2 position, Vector2 size)
        {
            var go = new GameObject(name);
            go.transform.SetParent(root, false);
            var rt = go.AddComponent<RectTransform>();
            rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f);
            rt.sizeDelta = size;
            rt.anchoredPosition = position;
            return rt;
        }

        private System.Collections.IEnumerator ShowModeActionMenu(RectTransform modeFrame, RectTransform modeButtons, GameMode mode)
        {
            var actionMenu = LocalContainer(modeFrame, "ModeActionMenu", new Vector2(180f, 0f), new Vector2(820, 840));
            var group = EnsureCanvasGroup(actionMenu.gameObject);
            group.alpha = 0f;
            group.blocksRaycasts = false;

            var initialState = InitialStateForModeAction(mode);
            var accent = ModeAccent(mode);
            ModeAction[] actions;

            if (mode == GameMode.Cost)
            {
                actions = new[]
                {
                    new ModeAction("RANDOM MATCH", accent, () => DrawRandomMatchConfirm(actionMenu, GameMode.Cost, initialState)),
                    new ModeAction("CREATE ROOM", accent, () => DrawCreateRoomConfirm(actionMenu, GameMode.Cost, initialState)),
                    new ModeAction("ENTER ROOM ID", accent, () => DrawRoomIdEntryModal(actionMenu)),
                    new ModeAction("BOARD SETUP", accent, () => StartCoroutine(AnimateActionMenuExitRight(actionMenu, ShowCostAfterMenuExit()))),
                    new ModeAction("BACK", ShogiBeyondTheme.PanelBlue, () => StartCoroutine(HideModeActionMenu(modeButtons, actionMenu)))
                };
            }
            else
            {
                actions = new[]
                {
                    new ModeAction("RANDOM MATCH", accent, () => DrawRandomMatchConfirm(actionMenu, mode, initialState)),
                    new ModeAction("CREATE ROOM", accent, () => DrawCreateRoomConfirm(actionMenu, mode, initialState)),
                    new ModeAction("ENTER ROOM ID", accent, () => DrawRoomIdEntryModal(actionMenu)),
                    new ModeAction("BACK", ShogiBeyondTheme.PanelBlue, () => StartCoroutine(HideModeActionMenu(modeButtons, actionMenu)))
                };
            }

            DrawModeActionMenuContent(actionMenu, ModeName(mode).ToUpperInvariant() + " MENU", actions);

            var buttonsGroup = EnsureCanvasGroup(modeButtons.gameObject);
            buttonsGroup.blocksRaycasts = false;
            var buttonsStart = modeButtons.anchoredPosition;
            var actionStart = actionMenu.anchoredPosition;
            var elapsed = 0f;
            const float duration = 0.24f;

            while (elapsed < duration && modeButtons != null && actionMenu != null)
            {
                elapsed += Time.deltaTime;
                var t = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(elapsed / duration));
                modeButtons.anchoredPosition = buttonsStart + new Vector2(210f * t, 0f);
                actionMenu.anchoredPosition = actionStart + new Vector2(-180f * t, 0f);
                buttonsGroup.alpha = 1f - t;
                group.alpha = t;
                yield return null;
            }

            if (modeButtons == null || actionMenu == null) yield break;
            modeButtons.gameObject.SetActive(false);
            actionMenu.anchoredPosition = Vector2.zero;
            group.alpha = 1f;
            group.blocksRaycasts = true;
        }

        private System.Collections.IEnumerator ShowFriendInviteMenu(RectTransform modeFrame, RectTransform modeButtons)
        {
            var inviteMenu = LocalContainer(modeFrame, "FriendInviteMenu", new Vector2(180f, 0f), new Vector2(820, 840));
            var group = EnsureCanvasGroup(inviteMenu.gameObject);
            group.alpha = 0f;
            group.blocksRaycasts = false;
            DrawFriendInviteMenuContent(inviteMenu, modeButtons, null);

            var buttonsGroup = EnsureCanvasGroup(modeButtons.gameObject);
            buttonsGroup.blocksRaycasts = false;
            var buttonsStart = modeButtons.anchoredPosition;
            var menuStart = inviteMenu.anchoredPosition;
            var elapsed = 0f;
            const float duration = 0.24f;

            while (elapsed < duration && modeButtons != null && inviteMenu != null)
            {
                elapsed += Time.deltaTime;
                var t = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(elapsed / duration));
                modeButtons.anchoredPosition = buttonsStart + new Vector2(210f * t, 0f);
                inviteMenu.anchoredPosition = menuStart + new Vector2(-180f * t, 0f);
                buttonsGroup.alpha = 1f - t;
                group.alpha = t;
                yield return null;
            }

            if (modeButtons == null || inviteMenu == null) yield break;
            modeButtons.gameObject.SetActive(false);
            inviteMenu.anchoredPosition = Vector2.zero;
            group.alpha = 1f;
            group.blocksRaycasts = true;
            yield return SupabaseLoadInviteInboxIntoMenu(inviteMenu, modeButtons);
        }

        private void DrawFriendInviteMenuContent(RectTransform inviteMenu, RectTransform modeButtons, List<Dictionary<string, object>> invites)
        {
            for (var i = inviteMenu.childCount - 1; i >= 0; i--)
                Destroy(inviteMenu.GetChild(i).gameObject);

            const float titleY = 330f;
            const float listWidth = 730f;
            const float listHeight = 520f;
            const float listY = 20f;
            const float backY = -340f;
            var title = Text(inviteMenu, "\u30d5\u30ec\u30f3\u30c9\u30ea\u30b9\u30c8", 36, new Vector2(0.5f, 0.5f), new Vector2(720, 70), Color.white);
            title.GetComponent<RectTransform>().anchoredPosition = new Vector2(0f, titleY);
            title.fontStyle = FontStyle.Bold;
            UiBlock(inviteMenu, new Vector2(-230f, titleY - 46f), new Vector2(220, 4), ShogiBeyondTheme.CyberCyan, 0);
            Text(inviteMenu, "\u7533\u8acb\u4e2d", 24, new Vector2(0.5f, 0.5f), new Vector2(160, 50), WithAlpha(Color.white, 0.7f)).GetComponent<RectTransform>().anchoredPosition = new Vector2(90f, titleY);
            Text(inviteMenu, "\u691c\u7d22", 24, new Vector2(0.5f, 0.5f), new Vector2(160, 50), WithAlpha(Color.white, 0.7f)).GetComponent<RectTransform>().anchoredPosition = new Vector2(300f, titleY);

            if (invites == null)
            {
                Text(inviteMenu, "LOADING", 34, new Vector2(0.5f, 0.5f), new Vector2(listWidth, 90), ShogiBeyondTheme.CyberCyan)
                    .GetComponent<RectTransform>().anchoredPosition = new Vector2(0f, listY);
            }
            else if (invites.Count == 0)
            {
                Text(inviteMenu, "\u62db\u5f85\u304c\u3042\u308a\u307e\u305b\u3093", 34, new Vector2(0.5f, 0.5f), new Vector2(listWidth, 90), Color.white)
                    .GetComponent<RectTransform>().anchoredPosition = new Vector2(0f, listY);
            }
            else
            {
                DrawInviteScrollList(inviteMenu, invites, new Vector2(0f, listY), new Vector2(listWidth, listHeight));
            }

            ModeActionButton(inviteMenu, "BACK", new Vector2(0, backY), ShogiBeyondTheme.CyberBlue, () => StartCoroutine(HideModeActionMenu(modeButtons, inviteMenu)));
        }

        private void DrawInviteScrollList(Transform root, List<Dictionary<string, object>> invites, Vector2 position, Vector2 size)
        {
            UiBlock(root, position, size + new Vector2(18, 18), WithAlpha(ShogiBeyondTheme.CyberCyan, 0.7f), 12);
            UiBlock(root, position, size, WithAlpha(ShogiBeyondTheme.CyberPanel, 0.94f), 8);

            var viewport = LocalContainer(root, "InviteViewport", position, size - new Vector2(28, 28));
            viewport.gameObject.AddComponent<RectMask2D>();
            var content = LocalContainer(viewport, "InviteContent", Vector2.zero, new Vector2(viewport.sizeDelta.x, 1));
            content.anchorMin = new Vector2(0.5f, 1f);
            content.anchorMax = new Vector2(0.5f, 1f);
            content.pivot = new Vector2(0.5f, 1f);
            content.anchoredPosition = Vector2.zero;

            const float rowHeight = 86f;
            const float gap = 10f;
            var contentHeight = invites.Count * rowHeight + Mathf.Max(0, invites.Count - 1) * gap;
            content.sizeDelta = new Vector2(viewport.sizeDelta.x, Mathf.Max(contentHeight, viewport.sizeDelta.y));

            for (var i = 0; i < invites.Count; i++)
            {
                var invite = invites[i];
                var y = -rowHeight * 0.5f - i * (rowHeight + gap);
                var roomId = ValueString(invite, "room_id");
                var from = Shorten(ValueString(invite, "from_player_id"), 12);
                UiBlock(content, new Vector2(0, y), new Vector2(content.sizeDelta.x - 8, rowHeight), WithAlpha(ShogiBeyondTheme.CyberBlue, 0.18f), 10);
                var avatarColor = i % 2 == 0 ? ShogiBeyondTheme.CyberPink : ShogiBeyondTheme.CyberCyan;
                var avatarPos = new Vector2(-content.sizeDelta.x * 0.5f + 55, y);
                UiBlock(content, avatarPos, new Vector2(56, 56), avatarColor, 10);
                UiBlock(content, avatarPos, new Vector2(42, 42), WithAlpha(ShogiBeyondTheme.CyberPanel, 0.95f), 8);
                Text(content, "Rival_" + (7 + i) + "\nRANK " + (5 - i % 4), 21, new Vector2(0.5f, 0.5f), new Vector2(content.sizeDelta.x - 260, rowHeight - 14), Color.white)
                    .GetComponent<RectTransform>().anchoredPosition = new Vector2(-78, y);
                Text(content, i % 2 == 0 ? "\u30aa\u30f3\u30e9\u30a4\u30f3" : "\u30aa\u30d5\u30e9\u30a4\u30f3", 21, new Vector2(0.5f, 0.5f), new Vector2(150, rowHeight - 18), i % 2 == 0 ? ShogiBeyondTheme.CyberGreen : WithAlpha(Color.white, 0.75f))
                    .GetComponent<RectTransform>().anchoredPosition = new Vector2(content.sizeDelta.x * 0.5f - 250, y);
                var capturedRoomId = roomId;
                var join = LocalButton(content, "JOIN", new Vector2(content.sizeDelta.x * 0.5f - 92, y), new Vector2(150, 58), WithAlpha(ShogiBeyondTheme.AlertRed, 0.01f), () => StartCoroutine(SupabaseJoinInviteRoom(capturedRoomId)));
                UiBlock(content, new Vector2(content.sizeDelta.x * 0.5f - 92, y), new Vector2(150, 58), WithAlpha(ShogiBeyondTheme.CyberBlue, 0.9f), 8);
                var joinText = join.GetComponentInChildren<Text>();
                joinText.color = ShogiBeyondTheme.RetroCream;
                joinText.fontStyle = FontStyle.Bold;
                joinText.fontSize = 22;
                join.transform.SetAsLastSibling();
            }

            var scroll = viewport.gameObject.AddComponent<ScrollRect>();
            scroll.content = content;
            scroll.viewport = viewport;
            scroll.horizontal = false;
            scroll.vertical = true;
            scroll.movementType = ScrollRect.MovementType.Clamped;
            scroll.scrollSensitivity = 36f;
        }

        private System.Collections.IEnumerator SupabaseLoadInviteInboxIntoMenu(RectTransform inviteMenu, RectTransform modeButtons)
        {
            _supabaseStatus = "Loading invites...";
            yield return SupabaseEnsureSignedIn();
            if (_supabaseSession == null || string.IsNullOrEmpty(_supabaseSession.access_token))
            {
                DrawFriendInviteMenuContent(inviteMenu, modeButtons, new List<Dictionary<string, object>>());
                yield break;
            }

            var url = RestUrl("friend_invites")
                + "?to_player_id=eq." + UnityWebRequest.EscapeURL(_supabaseSession.user.id)
                + "&status=eq.pending&select=*&order=created_at.desc&limit=30";

            using (var request = JsonRequest(url, "GET", "", _supabaseSession.access_token))
            {
                yield return request.SendWebRequest();
                if (!IsSuccess(request))
                {
                    _supabaseStatus = "Inbox load failed: " + ResponseSummary(request);
                    DrawFriendInviteMenuContent(inviteMenu, modeButtons, new List<Dictionary<string, object>>());
                    yield break;
                }

                var rows = MiniJson.Deserialize(request.downloadHandler.text) as List<object>;
                var invites = rows == null
                    ? new List<Dictionary<string, object>>()
                    : rows.Select(row => row as Dictionary<string, object>).Where(row => row != null).ToList();
                DrawFriendInviteMenuContent(inviteMenu, modeButtons, invites);
            }
        }

        private System.Collections.IEnumerator HideModeActionMenu(RectTransform modeButtons, RectTransform actionMenu)
        {
            modeButtons.gameObject.SetActive(true);
            var buttonsGroup = EnsureCanvasGroup(modeButtons.gameObject);
            var actionGroup = EnsureCanvasGroup(actionMenu.gameObject);
            buttonsGroup.alpha = 0f;
            buttonsGroup.blocksRaycasts = false;
            actionGroup.blocksRaycasts = false;
            var buttonsStart = new Vector2(210f, 0f);
            var actionStart = Vector2.zero;
            modeButtons.anchoredPosition = buttonsStart;
            actionMenu.anchoredPosition = actionStart;
            var elapsed = 0f;
            const float duration = 0.22f;

            while (elapsed < duration && modeButtons != null && actionMenu != null)
            {
                elapsed += Time.deltaTime;
                var t = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(elapsed / duration));
                modeButtons.anchoredPosition = Vector2.Lerp(buttonsStart, Vector2.zero, t);
                actionMenu.anchoredPosition = actionStart + new Vector2(160f * t, 0f);
                buttonsGroup.alpha = t;
                actionGroup.alpha = 1f - t;
                yield return null;
            }

            if (modeButtons != null)
            {
                modeButtons.anchoredPosition = Vector2.zero;
                buttonsGroup.alpha = 1f;
                buttonsGroup.blocksRaycasts = true;
            }
            if (actionMenu != null)
                Destroy(actionMenu.gameObject);
        }

        private struct ModeAction
        {
            public readonly string Label;
            public readonly Color Accent;
            public readonly Action Action;

            public ModeAction(string label, Color accent, Action action)
            {
                Label = label;
                Accent = accent;
                Action = action;
            }
        }

        private void DrawModeActionMenuContent(Transform root, string titleText, ModeAction[] actions)
        {
            const float titleHeight = 78f;
            const float titleToButtonsMargin = 32f;
            var buttonSize = new Vector2(350f, 116f);
            const int columns = 2;
            const float columnGap = 18f;
            const float rowGap = 18f;
            var rows = Mathf.CeilToInt(actions.Length / (float)columns);
            var buttonsHeight = rows * buttonSize.y + Mathf.Max(0, rows - 1) * rowGap;
            var contentHeight = titleHeight + titleToButtonsMargin + buttonsHeight;
            var titleY = contentHeight * 0.5f - titleHeight * 0.5f;
            var title = Text(root, titleText, 38, new Vector2(0.5f, 0.5f), new Vector2(720, titleHeight), ShogiBeyondTheme.RetroCream);
            var titleRt = title.GetComponent<RectTransform>();
            titleRt.anchoredPosition = new Vector2(0f, titleY);
            title.fontStyle = FontStyle.Bold;

            var gridWidth = columns * buttonSize.x + (columns - 1) * columnGap;
            var gridTopY = titleY - titleHeight * 0.5f - titleToButtonsMargin - buttonSize.y * 0.5f;
            for (var i = 0; i < actions.Length; i++)
            {
                var row = i / columns;
                var col = i % columns;
                var x = -gridWidth * 0.5f + buttonSize.x * 0.5f + col * (buttonSize.x + columnGap);
                var y = gridTopY - row * (buttonSize.y + rowGap);
                var item = actions[i];
                ModeActionButton(root, item.Label, new Vector2(x, y), buttonSize, item.Accent, item.Action);
            }
        }

        private void DrawRandomMatchConfirm(RectTransform actionMenu, GameMode mode, ShogiState initialState)
        {
            DrawActionModal(
                actionMenu,
                "RANDOM MATCH",
                "\u3069\u3053\u304b\u306e\u8ab0\u304b\u3068\u30e9\u30f3\u30c0\u30e0\u3067\u30de\u30c3\u30c1\u30f3\u30b0\u3057\u307e\u3059\u3002\n\u30de\u30c3\u30c1\u30f3\u30b0\u3092\u958b\u59cb\u3057\u307e\u3059\u304b\uff1f",
                "YES",
                () => StartCoroutine(RunRandomMatchFromActionMenu(actionMenu, mode, initialState)),
                true);
        }

        private void DrawCreateRoomConfirm(RectTransform actionMenu, GameMode mode, ShogiState initialState)
        {
            DrawActionModal(
                actionMenu,
                "CREATE ROOM",
                "\u5bfe\u5c40\u306e\u90e8\u5c4b\u304c\u4f5c\u308c\u307e\u3059\u3002\n\u30eb\u30fc\u30e0ID\u3092\u5171\u6709\u3059\u308b\u3068\u3053\u3067\u3001\u53cb\u9054\u3068\u5bfe\u5c40\u3059\u308b\u3053\u3068\u304c\u3067\u304d\u307e\u3059\u3002\n\u90e8\u5c4b\u3092\u4f5c\u308a\u307e\u3059\u304b\uff1f",
                "YES",
                () => StartCoroutine(AnimateCurrentModeSelectionTransition(StartRoomCreateImmediate(mode, initialState))),
                true);
        }

        private void DrawRoomIdEntryModal(RectTransform actionMenu)
        {
            var modal = DrawActionModal(
                actionMenu,
                "ENTER ROOM ID",
                "\u30eb\u30fc\u30e0ID\u3092\u5165\u529b\u3059\u308b\u3053\u3068\u3067\u3001\u53cb\u9054\u306e\u90e8\u5c4b\u306b\u5165\u3063\u3066\u5bfe\u5c40\u3059\u308b\u3053\u3068\u304c\u3067\u304d\u307e\u3059\u3002",
                "\u90e8\u5c4b\u306b\u5165\u308b",
                null,
                false);
            var input = Input(modal, _lastRoomCode, new Vector2(0.5f, 0.43f), new Vector2(500, 70));
            ModeActionButton(modal, "\u90e8\u5c4b\u306b\u5165\u308b", new Vector2(0, -125), new Vector2(420, 78), ShogiBeyondTheme.AlertRed, () =>
            {
                _lastRoomCode = NormalizeName(input.text).ToUpperInvariant();
                StartCoroutine(AnimateCurrentModeSelectionTransition(StartJoinRoomImmediate(_lastRoomCode)));
            });
            ModeActionButton(modal, "BACK", new Vector2(0, -220), new Vector2(420, 78), ShogiBeyondTheme.PanelBlue, () => Destroy(modal.gameObject));
        }

        private RectTransform DrawActionModal(RectTransform actionMenu, string titleText, string bodyText, string yesLabel, Action yesAction, bool includeNo)
        {
            var existing = actionMenu.Find("ActionModal");
            if (existing != null)
                Destroy(existing.gameObject);

            var modal = LocalContainer(actionMenu, "ActionModal", Vector2.zero, new Vector2(760, 610));
            EnsureCanvasGroup(modal.gameObject).blocksRaycasts = true;
            UiBlock(modal, new Vector2(10, -10), new Vector2(778, 628), ShogiBeyondTheme.Ink, 22);
            UiBlock(modal, Vector2.zero, new Vector2(760, 610), ShogiBeyondTheme.RetroCream, 22);
            UiBlock(modal, Vector2.zero, new Vector2(720, 570), ShogiBeyondTheme.DeepNavy, 16);
            var title = Text(modal, titleText, 34, new Vector2(0.5f, 0.5f), new Vector2(650, 70), ShogiBeyondTheme.RetroCream);
            title.GetComponent<RectTransform>().anchoredPosition = new Vector2(0, 205);
            title.fontStyle = FontStyle.Bold;
            var body = Text(modal, bodyText, 25, new Vector2(0.5f, 0.5f), new Vector2(620, 190), ShogiBeyondTheme.RetroCream);
            body.GetComponent<RectTransform>().anchoredPosition = new Vector2(0, 70);
            body.alignment = TextAnchor.MiddleCenter;

            if (yesAction != null)
                ModeActionButton(modal, yesLabel, new Vector2(includeNo ? -150 : 0, -210), new Vector2(includeNo ? 250 : 420, 78), ShogiBeyondTheme.AlertRed, yesAction);
            if (includeNo)
                ModeActionButton(modal, "NO", new Vector2(150, -210), new Vector2(250, 78), ShogiBeyondTheme.PanelBlue, () => Destroy(modal.gameObject));

            return modal;
        }

        private void DrawMatchingStatus(RectTransform actionMenu, string message)
        {
            for (var i = actionMenu.childCount - 1; i >= 0; i--)
                Destroy(actionMenu.GetChild(i).gameObject);

            var title = Text(actionMenu, message, 40, new Vector2(0.5f, 0.5f), new Vector2(700, 90), ShogiBeyondTheme.RetroCream);
            title.GetComponent<RectTransform>().anchoredPosition = new Vector2(0, 70);
            title.fontStyle = FontStyle.Bold;
            DrawLoadingBars(actionMenu, new Vector2(0, -35));
        }

        private void DrawLoadingBars(Transform root, Vector2 center)
        {
            for (var i = 0; i < 4; i++)
            {
                var color = i % 2 == 0 ? ShogiBeyondTheme.RetroCream : ShogiBeyondTheme.Mint;
                UiBlock(root, center + new Vector2((i - 1.5f) * 70f, 0), new Vector2(46, 12), color, 6);
            }
        }

        private System.Collections.IEnumerator RunRandomMatchFromActionMenu(RectTransform actionMenu, GameMode mode, ShogiState fallbackInitialState)
        {
            DrawMatchingStatus(actionMenu, "\u30de\u30c3\u30c1\u30f3\u30b0\u4e2d");
            _selectedMode = mode;
            _waitingForOpponent = true;
            _waitingInRandomMatch = true;
            _randomMatchActionMenu = actionMenu;
            _supabaseLastRoomId = "";
            _supabaseLastMatchId = "";
            _lastRoomCode = "";
            _supabaseMoveNumber = 0;

            yield return SupabaseEnsureSignedIn();
            if (_supabaseSession == null || string.IsNullOrEmpty(_supabaseSession.access_token))
            {
                DrawMatchingStatus(actionMenu, "SIGN IN FAILED");
                yield break;
            }

            var modeName = ModeName(mode);
            using (var request = JsonRequest(RandomMatchRoomsUrl(modeName), "GET", "", _supabaseSession.access_token))
            {
                yield return request.SendWebRequest();
                if (IsSuccess(request))
                {
                    var rooms = MiniJson.Deserialize(request.downloadHandler.text) as List<object>;
                    if (rooms != null && rooms.Count > 0)
                    {
                        var room = rooms[0] as Dictionary<string, object>;
                        _lastRoomCode = ValueString(room, "code");
                        var opponentName = "\u5bfe\u6226\u76f8\u624b";
                        yield return LoadDisplayName(ValueString(room, "host_player_id"), value =>
                        {
                            if (!string.IsNullOrWhiteSpace(value))
                                opponentName = value;
                        });
                        DrawMatchingStatus(actionMenu, opponentName + "\u3068\u30de\u30c3\u30c1\u30f3\u30b0\u3057\u307e\u3057\u305f");
                        yield return new WaitForSeconds(0.85f);
                        _waitingInRandomMatch = false;
                        _randomMatchActionMenu = null;
                        yield return AnimateCurrentModeSelectionTransition(SupabaseJoinRoomByCode(_lastRoomCode, true));
                        if (!string.IsNullOrEmpty(_supabaseLastMatchId))
                            FadeInCurrentScreenFromBlack();
                        else if (actionMenu != null)
                            DrawMatchingStatus(actionMenu, "MATCHING FAILED");
                        yield break;
                    }
                }
            }

            yield return SupabaseCreateOnlineMatch(mode, "waiting", fallbackInitialState, "random");
            if (_supabaseStatus.StartsWith("Created", StringComparison.Ordinal))
            {
                _waitingForOpponent = true;
                _waitingInRandomMatch = true;
                _randomMatchActionMenu = actionMenu;
                _supabaseStatus = "\u30de\u30c3\u30c1\u30f3\u30b0\u4e2d";
                StartRealtimeSubscription(_supabaseLastMatchId);
                DrawMatchingStatus(actionMenu, "\u30de\u30c3\u30c1\u30f3\u30b0\u4e2d");
            }
            else
            {
                DrawMatchingStatus(actionMenu, "MATCHING FAILED");
            }
        }

        private System.Collections.IEnumerator RunJoinRoomFromActionMenu(RectTransform actionMenu, string code)
        {
            DrawMatchingStatus(actionMenu, "JOINING ROOM");
            yield return SupabaseJoinRoomByCode(code, true);
            if (actionMenu != null)
                DrawMatchingStatus(actionMenu, "JOIN FAILED");
        }

        private System.Collections.IEnumerator StartJoinRoomImmediate(string code)
        {
            _waitingForOpponent = false;
            _waitingInRandomMatch = false;
            _randomMatchActionMenu = null;
            _lastRoomCode = NormalizeName(code).ToUpperInvariant();
            _supabaseLastRoomId = "";
            _supabaseLastMatchId = "";
            _supabaseStatus = "Joining room " + _lastRoomCode + "...";
            ShowWaitingRoom();
            FadeInCurrentScreenFromBlack();

            yield return SupabaseJoinRoomByCode(_lastRoomCode, true);
            if (string.IsNullOrEmpty(_supabaseLastMatchId))
            {
                _supabaseStatus = "Join failed. Please check the room ID.";
                ShowWaitingRoom();
            }
        }

        private System.Collections.IEnumerator AnimateActionMenuExitRight(RectTransform actionMenu, IEnumerator next)
        {
            var group = EnsureCanvasGroup(actionMenu.gameObject);
            group.blocksRaycasts = false;
            var start = actionMenu.anchoredPosition;
            var elapsed = 0f;
            const float duration = 0.18f;
            while (elapsed < duration && actionMenu != null)
            {
                elapsed += Time.deltaTime;
                var t = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(elapsed / duration));
                actionMenu.anchoredPosition = start + new Vector2(180f * t, 0f);
                group.alpha = 1f - t;
                yield return null;
            }
            if (next != null)
                yield return next;
        }

        private System.Collections.IEnumerator ShowCostAfterMenuExit()
        {
            ShowCost();
            yield break;
        }

        private System.Collections.IEnumerator ShowRoomCodeEntryAfterMenuExit(GameMode mode)
        {
            ShowRoomCodeEntry(mode);
            yield break;
        }

        private void ModeActionButton(Transform root, string label, Vector2 position, Color accent, Action action)
        {
            ModeActionButton(root, label, position, new Vector2(560, 82), accent, action);
        }

        private void ModeActionButton(Transform root, string label, Vector2 position, Vector2 size, Color accent, Action action)
        {
            UiBlock(root, position, size, ShogiBeyondTheme.RetroCream, 14);
            UiBlock(root, position, size - new Vector2(24, 24), ShogiBeyondTheme.DeepNavy, 10);
            var button = LocalButton(root, label, position, size, WithAlpha(ShogiBeyondTheme.DeepNavy, 0.01f), action);
            var text = button.GetComponentInChildren<Text>();
            text.color = ShogiBeyondTheme.RetroCream;
            text.fontStyle = FontStyle.Bold;
            text.fontSize = 25;
            UiBlock(root, position + new Vector2(-size.x * 0.5f + 24, 0), new Vector2(12, size.y - 42), accent, 4);
        }

        private ShogiState InitialStateForModeAction(GameMode mode)
        {
            if (mode == GameMode.Gacha)
                return ShogiState.CreateGacha(_gachaWeights);
            if (mode == GameMode.Cost)
                return ShogiState.CreateCost(_costSetup);
            return null;
        }

        private Color ModeAccent(GameMode mode)
        {
            switch (mode)
            {
                case GameMode.Cost: return ShogiBeyondTheme.RetroOrange;
                case GameMode.Merge: return ShogiBeyondTheme.PanelBlue;
                case GameMode.Gacha: return ShogiBeyondTheme.Mint;
                default: return ShogiBeyondTheme.AlertRed;
            }
        }

        private void DrawDebugChromeToggle(RectTransform root)
        {
            var label = _modeDebugHideChrome ? "SHOW UI" : "GRID ONLY";
            var button = Button(root, label, new Vector2(0.16f, 0.955f), new Vector2(210, 54), WithAlpha(ShogiBeyondTheme.Ink, 0.72f), () =>
            {
                _modeDebugHideChrome = !_modeDebugHideChrome;
                _modeMenuOpen = false;
                _skipNextModeIntro = true;
                ShowMode();
            });
            var text = button.GetComponentInChildren<Text>();
            text.color = ShogiBeyondTheme.RetroCream;
            text.fontSize = 22;
            text.fontStyle = FontStyle.Bold;
        }

        private void DrawAstroBackground(RectTransform root)
        {
            DrawCyberTunnelBackground(root);
        }

        private void DrawRetroFutureGridBackground(RectTransform root)
        {
            var green = new Color32(14, 255, 101, 255);
            DrawFlatGridBackground(root, green);
        }

        private void DrawFlatGridBackground(RectTransform root, Color color)
        {
            const int verticalCount = 18;
            const int horizontalCount = 36;
            for (var i = 0; i <= verticalCount; i++)
            {
                var x = i / (float)verticalCount;
                DrawGridLine(root, new Vector2(x, 0f), new Vector2(x, 1f), color, 0.46f, 2.2f);
            }

            for (var i = 0; i <= horizontalCount; i++)
            {
                var y = i / (float)horizontalCount;
                DrawGridLine(root, new Vector2(0f, y), new Vector2(1f, y), color, 0.38f, 2f);
            }
        }

        private void DrawGridLine(RectTransform root, Vector2 a, Vector2 b, Color color, float alpha)
        {
            DrawGridLine(root, a, b, color, alpha, 3f);
        }

        private void DrawGridLine(RectTransform root, Vector2 a, Vector2 b, Color color, float alpha, float thickness)
        {
            var center = (a + b) * 0.5f;
            var rootSize = root.rect.size;
            var width = Mathf.Max(rootSize.x, 1f);
            var height = Mathf.Max(rootSize.y, 1f);
            var delta = new Vector2((b.x - a.x) * width, (b.y - a.y) * height);
            var length = delta.magnitude;
            var angle = -Mathf.Atan2(delta.x, delta.y) * Mathf.Rad2Deg;
            AstroBlock(root, center, new Vector2(thickness, length), WithAlpha(color, alpha), angle, 0);
            AstroBlock(root, center, new Vector2(thickness + 6f, length), WithAlpha(color, alpha * 0.12f), angle, 0);
        }

        private void ModeButton(Transform root, string label, Vector2 position, Color accent, bool animate, float delay, Action action)
        {
            var holder = new GameObject(label + "Tile").AddComponent<RectTransform>();
            holder.SetParent(root, false);
            holder.anchorMin = holder.anchorMax = new Vector2(0.5f, 0.5f);
            holder.sizeDelta = new Vector2(430, 270);
            holder.anchoredPosition = position;

            var b = AstroModeTile(holder, label, Vector2.zero, new Vector2(390, 230), accent, action);
            b.GetComponentInChildren<Text>().fontSize = 24;
            if (animate) StartCoroutine(AnimateModeTileAppear(holder, delay));
        }

        private void DrawHamburger(RectTransform root, Vector2 anchor)
        {
            var button = Button(root, "", anchor, new Vector2(132, 74), WithAlpha(ShogiBeyondTheme.DeepNavy, 0.01f), () =>
            {
                _modeMenuOpen = !_modeMenuOpen;
                _skipNextModeIntro = true;
                ShowMode();
            });
            button.GetComponent<Image>().raycastTarget = true;
            for (var i = 0; i < 3; i++)
                AstroBlock(root, anchor + new Vector2(0f, 0.014f - i * 0.014f), new Vector2(82, 9), ShogiBeyondTheme.RetroCream, 0f, 5);
        }

        private void DrawModeMenu(RectTransform root)
        {
            var items = new[]
            {
                new MenuAction("USER NAME", ShowName),
                new MenuAction("COST EDIT", ShowCost),
                new MenuAction("STATS", ShowStats),
                new MenuAction("TITLE", ShowTitle)
            };

            const int columns = 2;
            var itemSize = new Vector2(360, 124);
            var closeSize = new Vector2(730, 112);
            const float gap = 10f;
            const float closeGap = 10f;
            const float padding = 28f;
            var rows = Mathf.CeilToInt(items.Length / (float)columns);
            var gridSize = new Vector2(columns * itemSize.x + (columns - 1) * gap, rows * itemSize.y + (rows - 1) * gap);
            var contentSize = new Vector2(Mathf.Max(gridSize.x, closeSize.x), gridSize.y + closeGap + closeSize.y);
            var modalSize = contentSize + new Vector2(padding * 2f, padding * 2f);

            var modal = new GameObject("ModeMenu").AddComponent<RectTransform>();
            modal.SetParent(root, false);
            modal.anchorMin = modal.anchorMax = new Vector2(0.5f, 0.5f);
            modal.sizeDelta = modalSize;
            modal.anchoredPosition = Vector2.zero;

            UiBlock(modal, new Vector2(10, -10), modalSize + new Vector2(18, 18), ShogiBeyondTheme.Ink, 22);
            UiBlock(modal, Vector2.zero, modalSize, ShogiBeyondTheme.RetroCream, 22);

            var contentTop = contentSize.y * 0.5f;
            var gridTop = contentTop - itemSize.y * 0.5f;
            for (var i = 0; i < items.Length; i++)
            {
                var col = i % columns;
                var row = i / columns;
                var x = -gridSize.x * 0.5f + itemSize.x * 0.5f + col * (itemSize.x + gap);
                var y = gridTop - row * (itemSize.y + gap);
                DrawMenuItem(modal, items[i].Label, new Vector2(x, y), itemSize, items[i].Action);
            }

            var closeY = -contentSize.y * 0.5f + closeSize.y * 0.5f;
            DrawMenuCloseButton(modal, new Vector2(0, closeY), closeSize);
        }

        private struct MenuAction
        {
            public readonly string Label;
            public readonly Action Action;

            public MenuAction(string label, Action action)
            {
                Label = label;
                Action = action;
            }
        }

        private void DrawMenuItem(Transform root, string label, Vector2 position, Vector2 size, Action action)
        {
            UiBlock(root, position, size, ShogiBeyondTheme.RetroCream, 14);
            UiBlock(root, position, size - new Vector2(24, 24), ShogiBeyondTheme.SpaceNavy, 10);
            var button = LocalButton(root, label, position, size, WithAlpha(ShogiBeyondTheme.SpaceNavy, 0.01f), () =>
            {
                _modeMenuOpen = false;
                action();
            });
            var image = button.GetComponent<Image>();
            image.raycastTarget = true;
            var text = button.GetComponentInChildren<Text>();
            text.color = ShogiBeyondTheme.RetroCream;
            text.fontStyle = FontStyle.Bold;
            text.fontSize = 29;
        }

        private void DrawMenuCloseButton(Transform root, Vector2 position, Vector2 size)
        {
            UiBlock(root, position, size, ShogiBeyondTheme.RetroCream, 14);
            UiBlock(root, position, size - new Vector2(24, 24), ShogiBeyondTheme.SpaceNavy, 10);
            var button = LocalButton(root, "CLOSE", position, size, WithAlpha(ShogiBeyondTheme.SpaceNavy, 0.01f), () =>
            {
                _modeMenuOpen = false;
                _skipNextModeIntro = true;
                ShowMode();
            });
            var text = button.GetComponentInChildren<Text>();
            text.color = ShogiBeyondTheme.RetroCream;
            text.fontStyle = FontStyle.Bold;
            text.fontSize = 28;
        }

        private void ShowStats()
        {
            var root = Panel("Stats", ShogiBeyondTheme.SpaceNavy);
            DrawAstroBackground(root);
            DrawModeFrame(root, new Vector2(0.5f, 0.55f), new Vector2(940, 900));
            var title = Text(root, "STATS", 56, new Vector2(0.5f, 0.76f), new Vector2(760, 90), ShogiBeyondTheme.RetroCream);
            title.fontStyle = FontStyle.Bold;
            Text(root, StatsText(), 28, new Vector2(0.5f, 0.55f), new Vector2(820, 360), ShogiBeyondTheme.RetroCream);
            AstroButton(root, "BACK", new Vector2(0.5f, 0.26f), new Vector2(360, 76), ShogiBeyondTheme.PanelBlue, ShogiBeyondTheme.RetroCream, ShowMode);
        }

        private void ShowRoomCodeEntry(GameMode mode)
        {
            var root = Panel("RoomCodeEntry", ShogiBeyondTheme.CyberBlack);
            DrawCyberBackground(root);
            CyberPanel(root, "RoomEntryPanel", new Vector2(0.5f, 0.52f), new Vector2(960, 1240));
            Text(root, "\u30eb\u30fc\u30e0\u306b\u5165\u5ba4", 48, new Vector2(0.5f, 0.82f), new Vector2(800, 86), Color.white).fontStyle = FontStyle.Bold;
            DrawDoorIcon(root, new Vector2(0.5f, 0.62f), ShogiBeyondTheme.CyberCyan);
            Text(root, "\u30eb\u30fc\u30e0ID\u3092\u5165\u529b\u3057\u3066\u304f\u3060\u3055\u3044", 28, new Vector2(0.5f, 0.48f), new Vector2(780, 60), Color.white);
            var input = Input(root, _lastRoomCode, new Vector2(0.5f, 0.405f), new Vector2(760, 92));
            Text(root, _supabaseStatus, 22, new Vector2(0.5f, 0.34f), new Vector2(780, 76), WithAlpha(ShogiBeyondTheme.CyberGreen, 0.95f));
            CyberButton(root, "\u5165\u5ba4\u3059\u308b", new Vector2(0.5f, 0.245f), new Vector2(700, 104), ShogiBeyondTheme.CyberViolet, () =>
            {
                _lastRoomCode = NormalizeName(input.text).ToUpperInvariant();
                StartCoroutine(SupabaseJoinRoomByCode(_lastRoomCode));
            });
            CyberButton(root, "\u6700\u8fd1\u306e\u30eb\u30fc\u30e0\u5c65\u6b74", new Vector2(0.5f, 0.145f), new Vector2(700, 78), ShogiBeyondTheme.CyberBlue, () => { });
            CyberButton(root, "BACK", new Vector2(0.5f, 0.065f), new Vector2(360, 64), ShogiBeyondTheme.CyberBlue, ShowMode);
        }

        private void DrawDoorIcon(RectTransform root, Vector2 anchor, Color accent)
        {
            DrawOrbitCluster(root, anchor, 320f, 4, WithAlpha(accent, 0.25f));
            AstroBlock(root, anchor + new Vector2(-0.025f, 0f), new Vector2(120, 230), WithAlpha(accent, 0.95f), 0f, 10);
            AstroBlock(root, anchor + new Vector2(0.015f, 0f), new Vector2(120, 210), WithAlpha(ShogiBeyondTheme.CyberPanel, 0.98f), -6f, 8);
            AstroBlock(root, anchor + new Vector2(0.075f, -0.01f), new Vector2(10, 10), Color.white, 0f, 5);
            AstroBlock(root, anchor + new Vector2(0f, -0.07f), new Vector2(250, 14), WithAlpha(accent, 0.8f), 0f, 7);
        }

        private RectTransform DrawModeFrameLocal(RectTransform root, Vector2 anchor, Vector2 size)
        {
            var frame = new GameObject("ModeFrame").AddComponent<RectTransform>();
            frame.SetParent(root, false);
            frame.anchorMin = frame.anchorMax = anchor;
            frame.sizeDelta = size;
            frame.anchoredPosition = Vector2.zero;

            UiBlock(frame, new Vector2(8, -8), size + new Vector2(20, 20), ShogiBeyondTheme.Ink, 16);
            UiBlock(frame, Vector2.zero, size + new Vector2(26, 26), ShogiBeyondTheme.RetroCream, 16);
            UiBlock(frame, Vector2.zero, size, new Color32(5, 9, 27, 255), 12);
            UiBlock(frame, new Vector2(0, -16), size + new Vector2(26, 26), ShogiBeyondTheme.RetroCream, 16);
            UiBlock(frame, new Vector2(0, 8), new Vector2(size.x, size.y - 20), new Color32(5, 9, 27, 255), 12);
            DrawSlidingSignalStripLocal(frame, size);
            return frame;
        }

        private void DrawSlidingSignalStripLocal(RectTransform frame, Vector2 frameSize)
        {
            var holder = new GameObject("SlidingSignalStrip").AddComponent<RectTransform>();
            holder.SetParent(frame, false);
            holder.anchorMin = holder.anchorMax = new Vector2(0.5f, 0.5f);
            var stripWidth = frameSize.x - 100;
            holder.sizeDelta = new Vector2(stripWidth, 34);
            holder.anchoredPosition = new Vector2(0, frameSize.y * 0.5f - 50);
            holder.gameObject.AddComponent<RectMask2D>();

            var content = new GameObject("SlidingSignalContent").AddComponent<RectTransform>();
            content.SetParent(holder, false);
            content.anchorMin = content.anchorMax = new Vector2(0.5f, 0.5f);
            const float patternWidth = 430f;
            content.sizeDelta = new Vector2(stripWidth + patternWidth * 3f, 34);
            content.anchoredPosition = Vector2.zero;

            for (var i = -2; i <= 4; i++)
                DrawSignalSequence(content, i * patternWidth);

            StartCoroutine(AnimateSignalStrip(content, patternWidth));
        }

        private void DrawModeFrame(RectTransform root, Vector2 anchor, Vector2 size)
        {
            AstroBlock(root, anchor + new Vector2(0.008f, -0.004f), size + new Vector2(22, 22), ShogiBeyondTheme.Ink, 0f, 16);
            AstroBlock(root, anchor, size + new Vector2(20, 20), ShogiBeyondTheme.RetroCream, 0f, 16);
            var innerAnchor = anchor + new Vector2(0f, 0.01f);
            AstroBlock(root, innerAnchor, new Vector2(size.x - 30, size.y - 88), new Color32(5, 9, 27, 255), 0f, 12);
            var bottom = anchor + new Vector2(0f, -size.y / 3840f + 0.018f);
            AstroBlock(root, bottom, new Vector2(size.x - 34, 42), ShogiBeyondTheme.RetroCream, 0f, 10);
            AstroBlock(root, bottom + new Vector2(0f, 0.006f), new Vector2(size.x - 54, 16), new Color32(5, 9, 27, 255), 0f, 8);

            DrawSlidingSignalStrip(root, anchor, size);
        }

        private void DrawSlidingSignalStrip(RectTransform root, Vector2 frameAnchor, Vector2 frameSize)
        {
            var holder = new GameObject("SlidingSignalStrip").AddComponent<RectTransform>();
            holder.SetParent(root, false);
            holder.anchorMin = holder.anchorMax = new Vector2(frameAnchor.x, frameAnchor.y + frameSize.y / 3840f - 0.07f);
            var stripWidth = frameSize.x - 120;
            holder.sizeDelta = new Vector2(stripWidth, 26);
            holder.anchoredPosition = Vector2.zero;
            holder.gameObject.AddComponent<RectMask2D>();

            var content = new GameObject("SlidingSignalContent").AddComponent<RectTransform>();
            content.SetParent(holder, false);
            content.anchorMin = content.anchorMax = new Vector2(0.5f, 0.5f);
            content.sizeDelta = new Vector2(stripWidth * 2f, 26);
            content.anchoredPosition = Vector2.zero;

            DrawSignalSequence(content, -stripWidth * 0.5f);
            DrawSignalSequence(content, stripWidth * 0.5f);
            StartCoroutine(AnimateSignalStrip(content, stripWidth));
        }

        private void DrawSignalSequence(RectTransform root, float startX)
        {
            var x = startX + 18f;
            var y = 0f;
            UiBlock(root, new Vector2(x, y), new Vector2(82, 16), ShogiBeyondTheme.RetroCream, 8);
            UiBlock(root, new Vector2(x + 112, y), new Vector2(68, 16), ShogiBeyondTheme.AlertRed, 8);
            UiBlock(root, new Vector2(x + 194, y), new Vector2(40, 16), ShogiBeyondTheme.Mint, 8);
            UiBlock(root, new Vector2(x + 274, y), new Vector2(120, 16), ShogiBeyondTheme.RetroCream, 8);
        }

        private System.Collections.IEnumerator AnimateSignalStrip(RectTransform content, float width)
        {
            while (content != null)
            {
                var x = Mathf.Repeat(Time.time * 58f, width);
                content.anchoredPosition = new Vector2(x, 0f);
                yield return null;
            }
        }

        private Button AstroModeTile(Transform root, string label, Vector2 position, Vector2 size, Color fill, Action action)
        {
            UiBlock(root, position, size + new Vector2(12, 12), ShogiBeyondTheme.RetroCream, 12);
            UiBlock(root, position, size + new Vector2(2, 2), ShogiBeyondTheme.DeepNavy, 10);
            var contentSize = size - new Vector2(22, 22);
            var button = LocalButton(root, "", position, contentSize, fill, action);
            var image = button.GetComponent<Image>();
            image.color = fill;
            image.sprite = RoundedSprite(8);
            image.type = Image.Type.Sliced;
            var mask = button.gameObject.AddComponent<RectMask2D>();
            mask.padding = Vector4.zero;
            DrawHorizontalHalftone(button.transform, new Vector2(contentSize.x, contentSize.y * 0.47f), ShogiBeyondTheme.RetroCream);

            var text = Text(button.transform, label, 30, new Vector2(0.5f, 0.16f), new Vector2(contentSize.x - 24, 58), ShogiBeyondTheme.RetroCream);
            text.fontStyle = FontStyle.Bold;
            text.raycastTarget = false;
            return button;
        }

        private void DrawHorizontalHalftone(Transform root, Vector2 size, Color color)
        {
            var yBottom = -42f;
            for (var i = 0; i < 10; i++)
            {
                var p = i / 9f;
                var alpha = Mathf.Lerp(0.08f, 0.5f, p);
                var height = Mathf.Lerp(3f, 9f, p);
                var stripe = UiBlock(root, new Vector2(0f, yBottom + i * 11f), new Vector2(size.x + 2f, height), WithAlpha(color, alpha), 0);
                stripe.anchorMin = stripe.anchorMax = new Vector2(0.5f, 0.72f);
            }
        }

        private Button AstroButton(Transform root, string label, Vector2 anchor, Vector2 size, Color fill, Color accent, Action action)
        {
            AstroBlock(root, anchor + new Vector2(0.008f, -0.005f), size + new Vector2(14, 14), ShogiBeyondTheme.Ink, 0f, 12);
            AstroBlock(root, anchor, size + new Vector2(10, 10), ShogiBeyondTheme.RetroCream, 0f, 12);
            AstroBlock(root, anchor, size + new Vector2(2, 2), ShogiBeyondTheme.DeepNavy, 0f, 10);
            var button = Button(root, label, anchor, size - new Vector2(8, 8), fill, action);
            var image = button.GetComponent<Image>();
            image.color = fill;
            image.sprite = RoundedSprite(8);
            image.type = Image.Type.Sliced;
            var text = button.GetComponentInChildren<Text>();
            text.color = ShogiBeyondTheme.RetroCream;
            text.fontStyle = FontStyle.Bold;
            text.fontSize = 28;
            return button;
        }

        private void DrawAstroPanel(RectTransform root, Vector2 anchor, Vector2 size, Color accent)
        {
            AstroBlock(root, anchor + new Vector2(0.008f, -0.004f), size + new Vector2(18, 18), ShogiBeyondTheme.Ink, 0f, 20);
            AstroBlock(root, anchor, size + new Vector2(12, 12), accent, 0f, 20);
            AstroBlock(root, anchor, size, ShogiBeyondTheme.SpaceNavy, 0f, 16);
            AstroBlock(root, anchor, new Vector2(size.x - 36, size.y - 36), WithAlpha(ShogiBeyondTheme.DeepNavy, 0.75f), 0f, 14);
        }

        private void DrawAstroHeader(RectTransform root, string value, Vector2 anchor, Vector2 size)
        {
            DrawAstroLabel(root, value, anchor, size, ShogiBeyondTheme.RetroCream, ShogiBeyondTheme.RetroOrange);
            var shadow = Text(root, value, 40, anchor + new Vector2(0.005f, -0.004f), size, ShogiBeyondTheme.Ink);
            shadow.fontStyle = FontStyle.Bold;
            var text = Text(root, value, 40, anchor, size, ShogiBeyondTheme.RetroCream);
            text.fontStyle = FontStyle.Bold;
        }

        private void DrawAstroLabel(RectTransform root, string value, Vector2 anchor, Vector2 size, Color textColor, Color dotColor)
        {
            AstroBlock(root, anchor + new Vector2(0.006f, -0.004f), size + new Vector2(12, 12), ShogiBeyondTheme.Ink, 0f, 16);
            AstroBlock(root, anchor, size + new Vector2(8, 8), ShogiBeyondTheme.RetroCream, 0f, 16);
            AstroBlock(root, anchor, size, ShogiBeyondTheme.SpaceNavy, 0f, 14);
            AstroDot(root, anchor + new Vector2(-size.x / 2160f + 0.052f, 0f), new Vector2(16, 16), dotColor);
            AstroDot(root, anchor + new Vector2(size.x / 2160f - 0.052f, 0f), new Vector2(16, 16), dotColor);
            var text = Text(root, value, 25, anchor, new Vector2(size.x - 58, size.y - 10), textColor);
            text.alignment = TextAnchor.MiddleCenter;
            text.fontStyle = FontStyle.Bold;
        }

        private void DrawSignalPills(RectTransform root, Vector2 anchor)
        {
            AstroBlock(root, anchor + new Vector2(-0.07f, 0f), new Vector2(82, 16), ShogiBeyondTheme.AlertRed, 0f, 8);
            AstroBlock(root, anchor, new Vector2(58, 16), ShogiBeyondTheme.Mint, 0f, 8);
            AstroBlock(root, anchor + new Vector2(0.062f, 0f), new Vector2(64, 16), ShogiBeyondTheme.RetroCream, 0f, 8);
        }

        private void DrawTinyCornerMarks(RectTransform root, Vector2 anchor, Vector2 size)
        {
            var left = size.x / 2160f;
            var top = size.y / 3840f;
            var points = new[]
            {
                anchor + new Vector2(-left, top),
                anchor + new Vector2(left, top),
                anchor + new Vector2(-left, -top),
                anchor + new Vector2(left, -top)
            };
            foreach (var p in points)
            {
                AstroBlock(root, p, new Vector2(30, 8), WithAlpha(ShogiBeyondTheme.RetroCream, 0.75f), 0f, 4);
                AstroBlock(root, p, new Vector2(8, 30), WithAlpha(ShogiBeyondTheme.RetroCream, 0.75f), 0f, 4);
            }
        }

        private void DrawDotField(Transform root, Vector2 anchor, Vector2 size, Color color)
        {
            for (var y = 0; y < 8; y++)
                for (var x = 0; x < 15; x++)
                {
                    if ((x + y) % 2 == 1) continue;
                    var px = anchor.x + (x - 7f) * (size.x / 14f) / 1080f;
                    var py = anchor.y + (y - 3.5f) * (size.y / 7f) / 1920f;
                    AstroBlock(root, new Vector2(px, py), new Vector2(5, 5), color, 0f, 2);
                }
        }

        private void DrawOrbitCluster(Transform root, Vector2 anchor, float diameter, int rings, Color color)
        {
            for (var i = 0; i < rings; i++)
            {
                var size = diameter - i * 52f;
                if (size <= 16f) break;
                var ring = AstroCircle(root, anchor, new Vector2(size, size), color);
                ring.localRotation = Quaternion.Euler(0f, 0f, i % 2 == 0 ? 18f : -22f);
            }

            AstroLine(root, anchor, new Vector2(diameter * 0.95f, 2), color, 23f);
            AstroLine(root, anchor, new Vector2(diameter * 0.72f, 2), color, -19f);
        }

        private RectTransform AstroCircle(Transform root, Vector2 anchor, Vector2 size, Color color)
        {
            var rt = AstroBlock(root, anchor, size, color, 0f, 0);
            var image = rt.GetComponent<Image>();
            image.sprite = CircleSprite();
            image.type = Image.Type.Simple;
            return rt;
        }

        private RectTransform AstroDot(Transform root, Vector2 anchor, Vector2 size, Color color)
        {
            var rt = AstroBlock(root, anchor, size, color, 0f, 0);
            var image = rt.GetComponent<Image>();
            image.sprite = FilledCircleSprite();
            image.type = Image.Type.Simple;
            return rt;
        }

        private RectTransform AstroLine(Transform root, Vector2 anchor, Vector2 size, Color color, float angle)
        {
            return AstroBlock(root, anchor, size, color, angle, 0);
        }

        private RectTransform UiBlock(Transform root, Vector2 position, Vector2 size, Color color, int radius)
        {
            var go = new GameObject("UiBlock");
            go.transform.SetParent(root, false);
            var image = go.AddComponent<Image>();
            image.color = color;
            image.raycastTarget = false;
            if (radius > 0)
            {
                image.sprite = RoundedSprite(radius);
                image.type = Image.Type.Sliced;
            }
            var rt = go.GetComponent<RectTransform>();
            rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f);
            rt.sizeDelta = size;
            rt.anchoredPosition = position;
            return rt;
        }

        private RectTransform AstroBlock(Transform root, Vector2 anchor, Vector2 size, Color color, float angle, int radius)
        {
            var go = new GameObject("AstroBlock");
            go.transform.SetParent(root, false);
            var image = go.AddComponent<Image>();
            image.color = color;
            image.raycastTarget = false;
            if (radius > 0)
            {
                image.sprite = RoundedSprite(radius);
                image.type = Image.Type.Sliced;
            }
            var rt = go.GetComponent<RectTransform>();
            rt.anchorMin = rt.anchorMax = anchor;
            rt.sizeDelta = size;
            rt.anchoredPosition = Vector2.zero;
            rt.localRotation = Quaternion.Euler(0f, 0f, angle);
            return rt;
        }

        private static readonly Dictionary<int, Sprite> RoundedSprites = new Dictionary<int, Sprite>();
        private static Sprite _circle;
        private static Sprite _filledCircle;

        private static Sprite RoundedSprite(int radius)
        {
            if (RoundedSprites.TryGetValue(radius, out var cached)) return cached;

            var texture = new Texture2D(64, 64, TextureFormat.RGBA32, false);
            texture.wrapMode = TextureWrapMode.Clamp;
            var r = Mathf.Clamp(radius, 1, 28);
            for (var y = 0; y < 64; y++)
                for (var x = 0; x < 64; x++)
                {
                    var dx = x < r ? r - x : x >= 64 - r ? x - (64 - r - 1) : 0;
                    var dy = y < r ? r - y : y >= 64 - r ? y - (64 - r - 1) : 0;
                    var alpha = dx * dx + dy * dy <= r * r ? 255 : 0;
                    texture.SetPixel(x, y, new Color32(255, 255, 255, (byte)alpha));
                }
            texture.Apply();
            var sprite = Sprite.Create(texture, new Rect(0, 0, 64, 64), new Vector2(0.5f, 0.5f), 100f, 0, SpriteMeshType.FullRect, new Vector4(radius, radius, radius, radius));
            RoundedSprites[radius] = sprite;
            return sprite;
        }

        private static Sprite CircleSprite()
        {
            if (_circle != null) return _circle;
            var texture = new Texture2D(96, 96, TextureFormat.RGBA32, false);
            texture.wrapMode = TextureWrapMode.Clamp;
            var center = new Vector2(47.5f, 47.5f);
            for (var y = 0; y < 96; y++)
                for (var x = 0; x < 96; x++)
                {
                    var d = Vector2.Distance(new Vector2(x, y), center);
                    var alpha = d <= 47f && d >= 43f ? 255 : 0;
                    texture.SetPixel(x, y, new Color32(255, 255, 255, (byte)alpha));
                }
            texture.Apply();
            _circle = Sprite.Create(texture, new Rect(0, 0, 96, 96), new Vector2(0.5f, 0.5f), 100f);
            return _circle;
        }

        private static Sprite FilledCircleSprite()
        {
            if (_filledCircle != null) return _filledCircle;
            var texture = new Texture2D(64, 64, TextureFormat.RGBA32, false);
            texture.wrapMode = TextureWrapMode.Clamp;
            var center = new Vector2(31.5f, 31.5f);
            for (var y = 0; y < 64; y++)
                for (var x = 0; x < 64; x++)
                {
                    var d = Vector2.Distance(new Vector2(x, y), center);
                    texture.SetPixel(x, y, new Color32(255, 255, 255, (byte)(d <= 30f ? 255 : 0)));
                }
            texture.Apply();
            _filledCircle = Sprite.Create(texture, new Rect(0, 0, 64, 64), new Vector2(0.5f, 0.5f), 100f);
            return _filledCircle;
        }

        private static Color WithAlpha(Color color, float alpha)
        {
            color.a = alpha;
            return color;
        }

        private void ShowGacha()
        {
            _selectedMode = GameMode.Gacha;
            var preview = ShogiState.CreateGacha(_gachaWeights);
            var root = Panel("Gacha", ShogiBeyondTheme.SpaceNavy);
            DrawAstroBackground(root);
            DrawAstroPanel(root, new Vector2(0.5f, 0.57f), new Vector2(960, 1120), ShogiBeyondTheme.RetroCream);
            DrawAstroHeader(root, "GACHA RESULT", new Vector2(0.5f, 0.9f), new Vector2(760, 88));
            DrawMiniBoard(root, preview, new Vector2(0.5f, 0.56f), 760);
            AstroButton(root, "REROLL", new Vector2(0.32f, 0.16f), new Vector2(300, 78), ShogiBeyondTheme.PanelBlue, ShogiBeyondTheme.Mint, ShowGacha);
            AstroButton(root, "START", new Vector2(0.68f, 0.16f), new Vector2(300, 78), ShogiBeyondTheme.AlertRed, ShogiBeyondTheme.RetroCream, () =>
            {
                StartCoroutine(StartOnlineMode(GameMode.Gacha, preview));
            });
            Back(root);
        }

        private void ShowCost()
        {
            _selectedMode = GameMode.Cost;
            var root = Panel("Cost", ShogiBeyondTheme.CyberBlack);
            DrawCyberBackground(root);
            CyberPanel(root, "CostPanel", new Vector2(0.5f, 0.53f), new Vector2(1010, 1450));
            var cost = CostTotal();
            Text(root, "COST", 24, new Vector2(0.115f, 0.88f), new Vector2(160, 36), ShogiBeyondTheme.CyberCyan).alignment = TextAnchor.MiddleLeft;
            Text(root, cost + " / 39", 54, new Vector2(0.13f, 0.845f), new Vector2(220, 70), cost <= 39 ? Color.white : ShogiBeyondTheme.Coral).fontStyle = FontStyle.Bold;
            Text(root, "\u914d\u7f6e\u3059\u308b\u99d2\u3092\u9078\u3093\u3067\u304f\u3060\u3055\u3044", 25, new Vector2(0.55f, 0.875f), new Vector2(590, 50), Color.white);
            CyberButton(root, "\u30ea\u30bb\u30c3\u30c8", new Vector2(0.86f, 0.88f), new Vector2(170, 58), ShogiBeyondTheme.CyberBlue, () => { Array.Clear(_costSetup, 0, _costSetup.Length); ShowCost(); });
            DrawCostEditor(root);
            CyberButton(root, "\u30e9\u30f3\u30c0\u30e0\u914d\u7f6e", new Vector2(0.28f, 0.13f), new Vector2(310, 82), ShogiBeyondTheme.CyberBlue, () => { });
            CyberButton(root, "\u6c7a\u5b9a", new Vector2(0.68f, 0.13f), new Vector2(500, 92), cost <= 39 ? ShogiBeyondTheme.CyberCyan : ShogiBeyondTheme.PanelBlue, () =>
            {
                if (CostTotal() <= 39)
                {
                    StartCoroutine(StartOnlineMode(GameMode.Cost, ShogiState.CreateCost(_costSetup)));
                }
            });
            CyberButton(root, "BACK", new Vector2(0.16f, 0.055f), new Vector2(260, 64), ShogiBeyondTheme.CyberBlue, ShowMode);
        }

        private void DrawCostEditor(RectTransform root)
        {
            var pieces = new[] { PieceKind.Pawn, PieceKind.Lance, PieceKind.Knight, PieceKind.Silver, PieceKind.Gold, PieceKind.Bishop, PieceKind.Rook };
            for (var i = 0; i < pieces.Length; i++)
            {
                var kind = pieces[i];
                var y = 0.77f - i * 0.067f;
                DrawCyberMiniPiece(root, new Vector2(0.12f, y), new Vector2(58, 70), ShogiBeyondTheme.CyberCyan, PieceLabel(kind));
                Text(root, _costs[kind].ToString(), 28, new Vector2(0.205f, y), new Vector2(70, 50), Color.white).fontStyle = FontStyle.Bold;
                Button(root, "", new Vector2(0.155f, y), new Vector2(180, 66), WithAlpha(Color.clear, 0.01f), () =>
                {
                    PlayerPrefs.SetString("cost_selected_piece", kind.ToString());
                });
            }

            DrawCyberSetupBoard(root, new Vector2(0.62f, 0.55f), 660f);
            var size = 62f;
            for (var row = 0; row < 3; row++)
            {
                for (var x = 0; x < 9; x++)
                {
                    var cx = 0.315f + x * 0.068f;
                    var cy = 0.315f + row * 0.067f;
                    var px = x;
                    var py = row;
                    var fixedKing = px == 4 && py == 2;
                    var label = fixedKing ? "王将" : (_costSetup[px, py].HasValue ? PieceLabel(_costSetup[px, py].Value) : "");
                    if (!string.IsNullOrEmpty(label))
                        DrawCyberMiniPiece(root, new Vector2(cx, cy), new Vector2(size, size + 12), fixedKing ? ShogiBeyondTheme.CyberPink : ShogiBeyondTheme.CyberCyan, label);
                    Button(root, "", new Vector2(cx, cy), new Vector2(size, size), WithAlpha(Color.clear, 0.01f), () =>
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

        private void DrawCyberSetupBoard(RectTransform root, Vector2 anchor, float boardSize)
        {
            AstroBlock(root, anchor, new Vector2(boardSize + 28, boardSize + 28), WithAlpha(ShogiBeyondTheme.CyberCyan, 0.3f), 0f, 18);
            AstroBlock(root, anchor, new Vector2(boardSize, boardSize), WithAlpha(ShogiBeyondTheme.CyberPanel, 0.92f), 0f, 12);
            var left = anchor.x - boardSize / 2160f;
            var right = anchor.x + boardSize / 2160f;
            var bottom = anchor.y - boardSize / 3840f;
            var top = anchor.y + boardSize / 3840f;
            for (var i = 0; i <= 9; i++)
            {
                var p = i / 9f;
                DrawGridLine(root, new Vector2(Mathf.Lerp(left, right, p), bottom), new Vector2(Mathf.Lerp(left, right, p), top), ShogiBeyondTheme.CyberCyan, 0.65f, 2f);
                DrawGridLine(root, new Vector2(left, Mathf.Lerp(bottom, top, p)), new Vector2(right, Mathf.Lerp(bottom, top, p)), ShogiBeyondTheme.CyberCyan, 0.65f, 2f);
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
            if (!_cleanupRequestedThisSession && _supabaseSession != null && !string.IsNullOrEmpty(_supabaseSession.access_token))
            {
                _cleanupRequestedThisSession = true;
                StartCoroutine(SupabaseCleanupOrphanRooms());
            }

            var root = Panel("Online", ShogiBeyondTheme.SpaceNavy);
            DrawAstroBackground(root);
            Text(root, AppBuild, 16, new Vector2(0.5f, 0.955f), new Vector2(850, 36), WithAlpha(ShogiBeyondTheme.RetroCream, 0.8f));
            DrawAstroPanel(root, new Vector2(0.5f, 0.68f), new Vector2(960, 620), ShogiBeyondTheme.RetroCream);
            DrawAstroHeader(root, "ONLINE LOBBY", new Vector2(0.5f, 0.86f), new Vector2(780, 86));
            var playerId = _supabaseSession == null ? "not signed in" : _supabaseSession.user.id;
            Text(root, "Player ID: " + playerId, 20, new Vector2(0.5f, 0.8f), new Vector2(900, 52), ShogiBeyondTheme.RetroCream);
            Text(root, _supabaseStatus, 22, new Vector2(0.5f, 0.742f), new Vector2(860, 92), WithAlpha(ShogiBeyondTheme.Mint, 0.95f));
            AstroButton(root, "1. ANONYMOUS LOGIN", new Vector2(0.5f, 0.655f), new Vector2(740, 68), ShogiBeyondTheme.AlertRed, ShogiBeyondTheme.RetroCream, () => StartCoroutine(SupabaseAnonymousLogin()));
            AstroButton(root, "2. CREATE TEST MATCH", new Vector2(0.5f, 0.575f), new Vector2(740, 68), ShogiBeyondTheme.PanelBlue, ShogiBeyondTheme.Sun, () => StartCoroutine(SupabaseCreateTestMatch()));
            AstroButton(root, "3. SUBMIT FIRST MOVE", new Vector2(0.5f, 0.495f), new Vector2(740, 68), ShogiBeyondTheme.PanelBlue, ShogiBeyondTheme.Mint, () => StartCoroutine(SupabaseSubmitFirstMove()));

            DrawAstroPanel(root, new Vector2(0.5f, 0.302f), new Vector2(960, 430), ShogiBeyondTheme.Mint);
            DrawAstroLabel(root, "ROOM CODE", new Vector2(0.32f, 0.392f), new Vector2(390, 58), ShogiBeyondTheme.RetroCream, ShogiBeyondTheme.RetroOrange);
            var roomCodeInput = Input(root, _lastRoomCode, new Vector2(0.34f, 0.335f), new Vector2(380, 58));
            AstroButton(root, "JOIN", new Vector2(0.72f, 0.335f), new Vector2(300, 58), ShogiBeyondTheme.AlertRed, ShogiBeyondTheme.RetroCream, () =>
            {
                _lastRoomCode = NormalizeName(roomCodeInput.text).ToUpperInvariant();
                StartCoroutine(SupabaseJoinRoomByCode(_lastRoomCode));
            });
            AstroButton(root, "RANDOM NORMAL", new Vector2(0.31f, 0.255f), new Vector2(390, 56), ShogiBeyondTheme.PanelBlue, ShogiBeyondTheme.Mint, () => StartCoroutine(SupabaseRandomMatch(GameMode.Normal)));
            AstroButton(root, "RANDOM MERGE", new Vector2(0.69f, 0.255f), new Vector2(390, 56), ShogiBeyondTheme.PanelBlue, ShogiBeyondTheme.Coral, () => StartCoroutine(SupabaseRandomMatch(GameMode.Merge)));
            AstroButton(root, "RANDOM GACHA", new Vector2(0.31f, 0.185f), new Vector2(390, 56), ShogiBeyondTheme.PanelBlue, ShogiBeyondTheme.HotPink, () => StartCoroutine(SupabaseRandomMatch(GameMode.Gacha)));
            AstroButton(root, "RANDOM COST", new Vector2(0.69f, 0.185f), new Vector2(390, 56), ShogiBeyondTheme.PanelBlue, ShogiBeyondTheme.Sun, () => StartCoroutine(SupabaseRandomMatch(GameMode.Cost)));

            var inviteInput = Input(root, _invitePlayerId, new Vector2(0.38f, 0.09f), new Vector2(500, 52));
            AstroButton(root, "INVITE", new Vector2(0.72f, 0.09f), new Vector2(180, 52), ShogiBeyondTheme.PanelBlue, ShogiBeyondTheme.RetroOrange, () =>
            {
                _invitePlayerId = NormalizeName(inviteInput.text);
                StartCoroutine(SupabaseInvitePlayer(_invitePlayerId));
            });
            AstroButton(root, "INBOX", new Vector2(0.89f, 0.09f), new Vector2(150, 52), ShogiBeyondTheme.PanelBlue, ShogiBeyondTheme.RetroCream, () => StartCoroutine(SupabaseLoadInviteInbox()));
            Back(root);
        }

        private void ShowWaitingRoom()
        {
            var root = Panel("WaitingRoom", ShogiBeyondTheme.SpaceNavy);
            DrawAstroBackground(root);
            Text(root, AppBuild, 16, new Vector2(0.5f, 0.955f), new Vector2(850, 36), WithAlpha(ShogiBeyondTheme.RetroCream, 0.8f));
            DrawAstroPanel(root, new Vector2(0.5f, 0.56f), new Vector2(960, 820), ShogiBeyondTheme.RetroCream);
            DrawOrbitCluster(root, new Vector2(0.5f, 0.62f), 400f, 6, WithAlpha(ShogiBeyondTheme.RetroCream, 0.22f));
            DrawAstroHeader(root, "WAITING ROOM", new Vector2(0.5f, 0.79f), new Vector2(760, 86));
            DrawAstroLabel(root, "ROOM CODE", new Vector2(0.5f, 0.665f), new Vector2(560, 62), ShogiBeyondTheme.RetroCream, ShogiBeyondTheme.RetroOrange);
            Text(root, string.IsNullOrEmpty(_lastRoomCode) ? "------" : _lastRoomCode, 82, new Vector2(0.5f, 0.58f), new Vector2(760, 120), ShogiBeyondTheme.RetroCream).fontStyle = FontStyle.Bold;
            Text(root, _supabaseStatus, 23, new Vector2(0.5f, 0.46f), new Vector2(880, 130), WithAlpha(ShogiBeyondTheme.Mint, 0.95f));
            AstroButton(root, "REFRESH", new Vector2(0.5f, 0.34f), new Vector2(420, 70), ShogiBeyondTheme.PanelBlue, ShogiBeyondTheme.Mint, () => StartCoroutine(SupabaseRefreshWaitingMatch()));
            AstroButton(root, "CANCEL", new Vector2(0.5f, 0.245f), new Vector2(420, 70), ShogiBeyondTheme.AlertRed, ShogiBeyondTheme.RetroCream, () => StartCoroutine(SupabaseCancelWaitingRoom()));
            Back(root);
        }

        private static string RandomCode()
        {
            const string chars = "ABCDEFGHJKLMNPQRSTUVWXYZ23456789";
            return new string(Enumerable.Range(0, 6).Select(_ => chars[UnityEngine.Random.Range(0, chars.Length)]).ToArray());
        }

        private SupabaseConfig LoadSupabaseConfig()
        {
            var asset = Resources.Load<TextAsset>("SupabaseConfig");
            if (asset == null)
                return new SupabaseConfig();
            return JsonUtility.FromJson<SupabaseConfig>(asset.text);
        }

        private System.Collections.IEnumerator SupabaseAnonymousLogin()
        {
            if (!HasSupabaseConfig())
            {
                _supabaseStatus = "SupabaseConfig.json is missing projectUrl or anonPublicKey.";
                ShowOnline();
                yield break;
            }

            _supabaseStatus = "Signing in anonymously...";
            ShowOnline();

            var url = TrimSlash(_supabaseConfig.projectUrl) + "/auth/v1/signup";
            using (var request = JsonRequest(url, "POST", "{}", null))
            {
                yield return request.SendWebRequest();
                if (!IsSuccess(request))
                {
                    _supabaseStatus = "Anonymous login failed: " + ResponseSummary(request);
                    ShowOnline();
                    yield break;
                }

                _supabaseSession = JsonUtility.FromJson<SupabaseSession>(request.downloadHandler.text);
                if (_supabaseSession == null || string.IsNullOrEmpty(_supabaseSession.access_token) || _supabaseSession.user == null)
                {
                    _supabaseStatus = "Anonymous login response was missing token/user.";
                    ShowOnline();
                    yield break;
                }

                _supabaseStatus = "Signed in. User: " + _supabaseSession.user.id;
                ShowOnline();
            }
        }

        private System.Collections.IEnumerator SupabaseEnsureSignedIn()
        {
            if (_supabaseSession != null && !string.IsNullOrEmpty(_supabaseSession.access_token))
                yield break;

            if (!HasSupabaseConfig())
            {
                _supabaseStatus = "SupabaseConfig.json is missing projectUrl or anonPublicKey.";
                yield break;
            }

            var url = TrimSlash(_supabaseConfig.projectUrl) + "/auth/v1/signup";
            using (var request = JsonRequest(url, "POST", "{}", null))
            {
                yield return request.SendWebRequest();
                if (!IsSuccess(request))
                {
                    _supabaseStatus = "Anonymous login failed: " + ResponseSummary(request);
                    yield break;
                }

                _supabaseSession = JsonUtility.FromJson<SupabaseSession>(request.downloadHandler.text);
                if (_supabaseSession == null || string.IsNullOrEmpty(_supabaseSession.access_token) || _supabaseSession.user == null)
                    _supabaseStatus = "Anonymous login response was missing token/user.";
                else
                    _supabaseStatus = "Signed in. User: " + _supabaseSession.user.id;
            }
        }

        private System.Collections.IEnumerator SupabaseSaveProfileThenShowMode()
        {
            _supabaseStatus = "Saving profile...";
            ShowMode();
            yield return SupabaseEnsureSignedIn();

            if (_supabaseSession != null && !string.IsNullOrEmpty(_supabaseSession.access_token))
                yield return SupabaseUpsertProfile();

            ShowMode();
        }

        private System.Collections.IEnumerator SupabaseUpsertProfile()
        {
            var now = DateTime.UtcNow.ToString("o");
            var json = "{"
                + JsonPair("id", _supabaseSession.user.id) + ","
                + JsonPair("display_name", _playerName) + ","
                + JsonPair("updated_at", now)
                + "}";

            using (var request = JsonRequest(RestUrl("profiles"), "POST", json, _supabaseSession.access_token))
            {
                request.SetRequestHeader("Prefer", "resolution=merge-duplicates,return=minimal");
                yield return request.SendWebRequest();
                _supabaseStatus = IsSuccess(request)
                    ? "Profile saved to Supabase. User: " + _supabaseSession.user.id
                    : "Profile save failed: " + ResponseSummary(request);
            }
        }

        private System.Collections.IEnumerator SupabaseCreateTestMatch()
        {
            if (!EnsureSignedIn()) yield break;
            yield return SupabaseCreateOnlineMatch(GameMode.Normal);
            ShowOnline();
        }

        private System.Collections.IEnumerator SupabaseCreateOnlineMatch(GameMode mode, string status = "started", ShogiState initialState = null, string matchType = "private")
        {
            _supabaseStatus = "Creating room...";

            var roomId = Guid.NewGuid().ToString();
            var matchId = Guid.NewGuid().ToString();
            var now = DateTime.UtcNow.ToString("o");
            var code = RandomCode();
            var modeName = ModeName(mode);
            var roomJson = "{"
                + JsonPair("id", roomId) + ","
                + JsonPair("code", code) + ","
                + JsonPair("mode", modeName) + ","
                + JsonPair("match_type", matchType) + ","
                + JsonPair("status", status) + ","
                + JsonPair("host_player_id", _supabaseSession.user.id) + ","
                + JsonPair("created_at", now) + ","
                + JsonPair("updated_at", now)
                + "}";

            using (var roomRequest = JsonRequest(RestUrl("rooms"), "POST", roomJson, _supabaseSession.access_token))
            {
                roomRequest.SetRequestHeader("Prefer", "return=minimal");
                yield return roomRequest.SendWebRequest();
                if (!IsSuccess(roomRequest))
                {
                    _supabaseStatus = "Create room failed: " + ResponseSummary(roomRequest);
                    yield break;
                }
            }

            _supabaseStatus = "Creating match...";

            var initialStateJson = InitialServerStateJson(mode, initialState);
            var matchJson = "{"
                + JsonPair("id", matchId) + ","
                + JsonPair("room_id", roomId) + ","
                + JsonPair("mode", modeName) + ","
                + JsonPair("status", status) + ","
                + JsonPair("current_turn", "sente") + ","
                + "\"move_number\":0,"
                + "\"initial_state\":" + initialStateJson + ","
                + "\"authoritative_state\":" + initialStateJson + ","
                + "\"winner\":null,"
                + "\"result_reason\":null,"
                + JsonPair("created_at", now) + ","
                + JsonPair("updated_at", now) + ","
                + "\"completed_at\":null"
                + "}";

            using (var matchRequest = JsonRequest(RestUrl("matches"), "POST", matchJson, _supabaseSession.access_token))
            {
                matchRequest.SetRequestHeader("Prefer", "return=minimal");
                yield return matchRequest.SendWebRequest();
                if (!IsSuccess(matchRequest))
                {
                    _supabaseStatus = "Create match failed: " + ResponseSummary(matchRequest);
                    yield break;
                }
            }

            var playerJson = "{"
                + JsonPair("match_id", matchId) + ","
                + JsonPair("player_id", _supabaseSession.user.id) + ","
                + JsonPair("seat", "sente") + ","
                + JsonPair("joined_at", now)
                + "}";

            using (var playerRequest = JsonRequest(RestUrl("match_players"), "POST", playerJson, _supabaseSession.access_token))
            {
                playerRequest.SetRequestHeader("Prefer", "return=minimal");
                yield return playerRequest.SendWebRequest();
                if (!IsSuccess(playerRequest))
                {
                    _supabaseStatus = "Create match player failed: " + ResponseSummary(playerRequest);
                    yield break;
                }
            }

            _supabaseLastMatchId = matchId;
            _supabaseLastRoomId = roomId;
            _supabaseMoveNumber = 0;
            _lastRoomCode = code;
            _supabaseStatus = "Created " + modeName + " room. Code: " + code + "\nMatch: " + matchId;
        }

        private System.Collections.IEnumerator StartOnlineMode(GameMode mode, ShogiState initialState = null, bool suppressModeRedraw = false)
        {
            _supabaseStatus = "Preparing online " + ModeName(mode) + "...";
            if (!suppressModeRedraw)
                ShowMode();

            yield return SupabaseEnsureSignedIn();
            if (_supabaseSession == null || string.IsNullOrEmpty(_supabaseSession.access_token))
            {
                ShowMode();
                yield break;
            }

            if (!string.IsNullOrWhiteSpace(_playerName))
                yield return SupabaseUpsertProfile();

            yield return SupabaseCreateOnlineMatch(mode, "waiting", initialState, "private");

            if (_supabaseStatus.StartsWith("Created", StringComparison.Ordinal))
            {
                _waitingForOpponent = true;
                _supabaseStatus = "Waiting for opponent. Share room code: " + _lastRoomCode;
                StartRealtimeSubscription(_supabaseLastMatchId);
                ShowWaitingRoom();
            }
            else
            {
                ShowMode();
            }
        }

        private System.Collections.IEnumerator StartRoomCreateImmediate(GameMode mode, ShogiState initialState = null)
        {
            _selectedMode = mode;
            _waitingForOpponent = true;
            _waitingInRandomMatch = false;
            _randomMatchActionMenu = null;
            _supabaseLastRoomId = "";
            _supabaseLastMatchId = "";
            _lastRoomCode = "";
            _supabaseMoveNumber = 0;
            _supabaseStatus = "Creating " + ModeName(mode) + " room...";
            ShowWaitingRoom();
            FadeInCurrentScreenFromBlack();

            yield return SupabaseEnsureSignedIn();
            if (_supabaseSession == null || string.IsNullOrEmpty(_supabaseSession.access_token))
            {
                _waitingForOpponent = false;
                _supabaseStatus = "Sign in failed. Please try again.";
                ShowWaitingRoom();
                yield break;
            }

            if (!string.IsNullOrWhiteSpace(_playerName))
            {
                _supabaseStatus = "Saving profile...";
                ShowWaitingRoom();
                yield return SupabaseUpsertProfile();
            }

            _supabaseStatus = "Creating room...";
            ShowWaitingRoom();
            yield return SupabaseCreateOnlineMatch(mode, "waiting", initialState, "private");

            if (_supabaseStatus.StartsWith("Created", StringComparison.Ordinal))
            {
                _waitingForOpponent = true;
                _supabaseStatus = "Waiting for opponent. Share room code: " + _lastRoomCode;
                StartRealtimeSubscription(_supabaseLastMatchId);
            }
            else
            {
                _waitingForOpponent = false;
            }
            ShowWaitingRoom();
        }

        private string RandomMatchRoomsUrl(string modeName)
        {
            return RestUrl("rooms")
                + "?status=eq.waiting"
                + "&match_type=eq.random"
                + "&mode=eq." + UnityWebRequest.EscapeURL(modeName)
                + "&select=*"
                + "&order=created_at.asc"
                + "&limit=1";
        }

        private System.Collections.IEnumerator LoadDisplayName(string playerId, Action<string> onLoaded)
        {
            if (string.IsNullOrWhiteSpace(playerId) || _supabaseSession == null || string.IsNullOrEmpty(_supabaseSession.access_token))
            {
                onLoaded?.Invoke("");
                yield break;
            }

            using (var request = JsonRequest(RestUrl("profiles") + "?id=eq." + UnityWebRequest.EscapeURL(playerId) + "&select=display_name&limit=1", "GET", "", _supabaseSession.access_token))
            {
                yield return request.SendWebRequest();
                if (!IsSuccess(request))
                {
                    onLoaded?.Invoke("");
                    yield break;
                }

                var rows = MiniJson.Deserialize(request.downloadHandler.text) as List<object>;
                var row = rows != null && rows.Count > 0 ? rows[0] as Dictionary<string, object> : null;
                onLoaded?.Invoke(ValueString(row, "display_name"));
            }
        }

        private System.Collections.IEnumerator StartRandomMatchImmediate(GameMode mode, ShogiState fallbackInitialState = null)
        {
            _selectedMode = mode;
            _waitingForOpponent = true;
            _waitingInRandomMatch = true;
            _supabaseLastRoomId = "";
            _supabaseLastMatchId = "";
            _lastRoomCode = "";
            _supabaseMoveNumber = 0;
            _supabaseStatus = "Searching " + ModeName(mode) + " match...";
            ShowWaitingRoom();
            FadeInCurrentScreenFromBlack();

            yield return SupabaseEnsureSignedIn();
            if (_supabaseSession == null || string.IsNullOrEmpty(_supabaseSession.access_token))
            {
                _waitingForOpponent = false;
                _supabaseStatus = "Sign in failed. Please try again.";
                ShowWaitingRoom();
                yield break;
            }

            var modeName = ModeName(mode);
            using (var request = JsonRequest(RandomMatchRoomsUrl(modeName), "GET", "", _supabaseSession.access_token))
            {
                yield return request.SendWebRequest();
                if (IsSuccess(request))
                {
                    var rooms = MiniJson.Deserialize(request.downloadHandler.text) as List<object>;
                    if (rooms != null && rooms.Count > 0)
                    {
                        var room = rooms[0] as Dictionary<string, object>;
                        _lastRoomCode = ValueString(room, "code");
                        var opponentName = "\u5bfe\u6226\u76f8\u624b";
                        yield return LoadDisplayName(ValueString(room, "host_player_id"), value =>
                        {
                            if (!string.IsNullOrWhiteSpace(value))
                                opponentName = value;
                        });
                        _supabaseStatus = opponentName + "\u3068\u30de\u30c3\u30c1\u30f3\u30b0\u3057\u307e\u3057\u305f";
                        ShowWaitingRoom();
                        yield return new WaitForSeconds(0.85f);
                        yield return SupabaseJoinRoomByCode(_lastRoomCode);
                        yield break;
                    }
                }
            }

            _supabaseStatus = "No waiting room found. Creating room...";
            ShowWaitingRoom();
            yield return SupabaseCreateOnlineMatch(mode, "waiting", fallbackInitialState, "random");
            if (_supabaseStatus.StartsWith("Created", StringComparison.Ordinal))
            {
                _waitingForOpponent = true;
                _supabaseStatus = "Waiting for opponent. Share room code: " + _lastRoomCode;
                StartRealtimeSubscription(_supabaseLastMatchId);
            }
            else
            {
                _waitingForOpponent = false;
            }
            ShowWaitingRoom();
        }

        private System.Collections.IEnumerator SupabaseSubmitFirstMove()
        {
            if (!EnsureSignedIn()) yield break;
            if (string.IsNullOrEmpty(_supabaseLastMatchId))
            {
                _supabaseStatus = "Create a test match first.";
                ShowOnline();
                yield break;
            }

            _supabaseStatus = "Submitting first move...";
            ShowOnline();

            var moveJson = "{"
                + JsonPair("matchId", _supabaseLastMatchId) + ","
                + "\"clientMoveNumber\":" + _supabaseMoveNumber + ","
                + "\"from\":{\"x\":4,\"y\":6},"
                + "\"to\":{\"x\":4,\"y\":5},"
                + "\"promote\":false"
                + "}";

            using (var request = JsonRequest(_supabaseConfig.submitOnlineMoveUrl, "POST", moveJson, _supabaseSession.access_token))
            {
                yield return request.SendWebRequest();
                if (!IsSuccess(request))
                {
                    _supabaseStatus = "Submit move failed: " + ResponseSummary(request);
                    ShowOnline();
                    yield break;
                }

                var appliedServerState = TryApplyAuthoritativeStateFromResponse(request.downloadHandler.text);
                _supabaseStatus = "Move accepted. Check matches.authoritative_state and moves.move_payload.\n" + Shorten(request.downloadHandler.text, 220);
                if (!appliedServerState) _supabaseMoveNumber++;
                ShowOnline();
            }
        }

        private System.Collections.IEnumerator SupabaseSubmitMove(MoveOption move, bool promote)
        {
            if (string.IsNullOrEmpty(_supabaseLastMatchId) || _supabaseSession == null)
            {
                ApplyAcceptedLocalMove(move, promote);
                yield break;
            }

            _gameStatus = "Submitting move to Supabase...";
            ShowGame();

            var moveJson = "{"
                + JsonPair("matchId", _supabaseLastMatchId) + ","
                + "\"clientMoveNumber\":" + _supabaseMoveNumber + ",";
            if (move.DropKind.HasValue)
                moveJson += JsonPair("dropPiece", PieceKindKey(move.DropKind.Value)) + ",";
            else
                moveJson += "\"from\":{\"x\":" + move.From.X + ",\"y\":" + move.From.Y + "},";
            moveJson += "\"to\":{\"x\":" + move.To.X + ",\"y\":" + move.To.Y + "},"
                + "\"promote\":" + (promote || move.MustPromote ? "true" : "false")
                + "}";

            using (var request = JsonRequest(_supabaseConfig.submitOnlineMoveUrl, "POST", moveJson, _supabaseSession.access_token))
            {
                yield return request.SendWebRequest();
                if (!IsSuccess(request))
                {
                    var responseSummary = ResponseSummary(request);
                    if (request.responseCode == 403 && responseSummary.Contains("This user is not a player in the match"))
                    {
                        StopRealtimeSubscription();
                        _supabaseLastRoomId = "";
                        _supabaseLastMatchId = "";
                        _supabaseMoveNumber = 0;
                        _waitingInRandomMatch = false;
                        _waitingForOpponent = false;
                        _randomMatchActionMenu = null;
                        ApplyAcceptedLocalMove(move, promote);
                        _gameStatus = "Stale online match cleared. Move accepted locally. Turn: " + _game.Turn;
                        ShowGame();
                        yield break;
                    }

                    _gameStatus = "Server rejected move: " + responseSummary;
                    ShowGame();
                    yield break;
                }

                if (TryApplyAuthoritativeStateFromResponse(request.downloadHandler.text))
                {
                    _supabaseStatus = "Move accepted by Supabase. Move #" + _supabaseMoveNumber;
                    _selectedBoard = null;
                    _selectedHand = null;
                    _activeMoves.Clear();
                    _gameStatus = _game.GameOver ? "Game over." : "Server accepted. Turn: " + _game.Turn;
                    ShowGame();
                }
                else
                {
                    _supabaseMoveNumber++;
                    _supabaseStatus = "Move accepted by Supabase. Move #" + _supabaseMoveNumber;
                    ApplyAcceptedLocalMove(move, promote);
                }
            }
        }

        private System.Collections.IEnumerator SupabaseJoinRoomByCode(string code, bool suppressOnlineUi = false)
        {
            if (string.IsNullOrWhiteSpace(code))
            {
                _supabaseStatus = "Enter a room code.";
                if (!suppressOnlineUi) ShowOnline();
                yield break;
            }

            yield return SupabaseEnsureSignedIn();
            if (_supabaseSession == null || string.IsNullOrEmpty(_supabaseSession.access_token))
            {
                if (!suppressOnlineUi) ShowOnline();
                yield break;
            }

            _supabaseStatus = "Joining room " + code + "...";
            if (!suppressOnlineUi) ShowOnline();

            using (var roomRequest = JsonRequest(RestUrl("rooms") + "?code=eq." + UnityWebRequest.EscapeURL(code) + "&select=*&limit=1", "GET", "", _supabaseSession.access_token))
            {
                yield return roomRequest.SendWebRequest();
                if (!IsSuccess(roomRequest))
                {
                    _supabaseStatus = "Find room failed: " + ResponseSummary(roomRequest);
                    if (!suppressOnlineUi) ShowOnline();
                    yield break;
                }

                var rooms = MiniJson.Deserialize(roomRequest.downloadHandler.text) as List<object>;
                if (rooms == null || rooms.Count == 0)
                {
                    _supabaseStatus = "Room not found: " + code;
                    if (!suppressOnlineUi) ShowOnline();
                    yield break;
                }

                var room = rooms[0] as Dictionary<string, object>;
                var roomId = ValueString(room, "id");
                var mode = ParseMode(ValueString(room, "mode"));

                using (var matchRequest = JsonRequest(RestUrl("matches") + "?room_id=eq." + UnityWebRequest.EscapeURL(roomId) + "&select=*&limit=1", "GET", "", _supabaseSession.access_token))
                {
                    yield return matchRequest.SendWebRequest();
                    if (!IsSuccess(matchRequest))
                    {
                        _supabaseStatus = "Find match failed: " + ResponseSummary(matchRequest);
                        if (!suppressOnlineUi) ShowOnline();
                        yield break;
                    }

                    var matches = MiniJson.Deserialize(matchRequest.downloadHandler.text) as List<object>;
                    if (matches == null || matches.Count == 0)
                    {
                        _supabaseStatus = "Room has no match yet.";
                        if (!suppressOnlineUi) ShowOnline();
                        yield break;
                    }

                    var match = matches[0] as Dictionary<string, object>;
                    var matchId = ValueString(match, "id");
                    var now = DateTime.UtcNow.ToString("o");
                    var playerJson = "{"
                        + JsonPair("match_id", matchId) + ","
                        + JsonPair("player_id", _supabaseSession.user.id) + ","
                        + JsonPair("seat", "gote") + ","
                        + JsonPair("joined_at", now)
                        + "}";

                    using (var playerRequest = JsonRequest(RestUrl("match_players"), "POST", playerJson, _supabaseSession.access_token))
                    {
                        playerRequest.SetRequestHeader("Prefer", "return=minimal");
                        yield return playerRequest.SendWebRequest();
                        if (!IsSuccess(playerRequest) && !ResponseSummary(playerRequest).Contains("duplicate"))
                        {
                            _supabaseStatus = "Join match failed: " + ResponseSummary(playerRequest);
                            if (!suppressOnlineUi) ShowOnline();
                            yield break;
                        }
                    }

                    yield return PatchTable("rooms", roomId, "{\"status\":\"ready\"}");
                    yield return PatchTable("matches", matchId, "{\"status\":\"started\"}");

                    _selectedMode = mode;
                    _waitingForOpponent = false;
                    _supabaseLastRoomId = roomId;
                    _supabaseLastMatchId = matchId;
                    _supabaseMoveNumber = Convert.ToInt32(ValueNumber(match, "move_number", 0));
                    _supabaseStatus = "Joined room " + code + " as gote. Match: " + matchId;
                    StartGame(mode, true);
                    TryApplyAuthoritativeState(match.ContainsKey("authoritative_state") ? match["authoritative_state"] as Dictionary<string, object> : null);
                    StartRealtimeSubscription(matchId);
                }
            }
        }

        private System.Collections.IEnumerator SupabaseRandomMatch(GameMode mode)
        {
            yield return SupabaseEnsureSignedIn();
            if (_supabaseSession == null || string.IsNullOrEmpty(_supabaseSession.access_token))
            {
                ShowOnline();
                yield break;
            }

            var modeName = ModeName(mode);
            _supabaseStatus = "Searching waiting " + modeName + " room...";
            ShowOnline();

            using (var request = JsonRequest(RandomMatchRoomsUrl(modeName), "GET", "", _supabaseSession.access_token))
            {
                yield return request.SendWebRequest();
                if (IsSuccess(request))
                {
                    var rooms = MiniJson.Deserialize(request.downloadHandler.text) as List<object>;
                    if (rooms != null && rooms.Count > 0)
                    {
                        var room = rooms[0] as Dictionary<string, object>;
                        _lastRoomCode = ValueString(room, "code");
                        yield return SupabaseJoinRoomByCode(_lastRoomCode);
                        yield break;
                    }
                }
            }

            if (mode == GameMode.Cost)
            {
                _supabaseStatus = "No waiting cost room found. Create a cost setup first.";
                ShowCost();
                yield break;
            }

            yield return SupabaseCreateOnlineMatch(mode, "waiting", null, "random");
            if (_supabaseStatus.StartsWith("Created", StringComparison.Ordinal))
            {
                _waitingForOpponent = true;
                _supabaseStatus = "No waiting room found. Created room: " + _lastRoomCode;
                StartRealtimeSubscription(_supabaseLastMatchId);
                ShowWaitingRoom();
            }
            else
            {
                ShowOnline();
            }
        }

        private System.Collections.IEnumerator SupabaseRefreshWaitingMatch()
        {
            if (string.IsNullOrEmpty(_supabaseLastMatchId) || _supabaseSession == null)
            {
                ShowOnline();
                yield break;
            }

            var url = RestUrl("matches")
                + "?id=eq." + UnityWebRequest.EscapeURL(_supabaseLastMatchId)
                + "&select=*&limit=1";

            using (var request = JsonRequest(url, "GET", "", _supabaseSession.access_token))
            {
                yield return request.SendWebRequest();
                if (!IsSuccess(request))
                {
                    _supabaseStatus = "Refresh failed: " + ResponseSummary(request);
                    ShowWaitingRoom();
                    yield break;
                }

                var rows = MiniJson.Deserialize(request.downloadHandler.text) as List<object>;
                var row = rows != null && rows.Count > 0 ? rows[0] as Dictionary<string, object> : null;
                if (row == null)
                {
                    _supabaseStatus = "Waiting match not found.";
                    ShowWaitingRoom();
                    yield break;
                }

                HandleMatchRecordFromRealtimeOrRefresh(_supabaseLastMatchId, row);
                if (_waitingForOpponent) ShowWaitingRoom();
            }
        }

        private System.Collections.IEnumerator SupabaseCancelWaitingRoom()
        {
            _waitingForOpponent = false;
            StopRealtimeSubscription();

            if (!string.IsNullOrEmpty(_supabaseLastRoomId) && _supabaseSession != null)
                yield return PatchTable("rooms", _supabaseLastRoomId, "{\"status\":\"canceled\"}");

            if (!string.IsNullOrEmpty(_supabaseLastMatchId) && _supabaseSession != null)
                yield return PatchTable("matches", _supabaseLastMatchId, "{\"status\":\"canceled\"}");

            _supabaseStatus = "Waiting room canceled.";
            _supabaseLastRoomId = "";
            _supabaseLastMatchId = "";
            _lastRoomCode = "";
            ShowOnline();
        }

        private System.Collections.IEnumerator SupabaseInvitePlayer(string playerId)
        {
            if (string.IsNullOrWhiteSpace(playerId))
            {
                _supabaseStatus = "Enter target user ID.";
                ShowOnline();
                yield break;
            }

            yield return SupabaseEnsureSignedIn();
            if (_supabaseSession == null || string.IsNullOrEmpty(_supabaseSession.access_token))
            {
                ShowOnline();
                yield break;
            }

            if (string.IsNullOrEmpty(_supabaseLastRoomId) || string.IsNullOrEmpty(_supabaseLastMatchId))
            {
                yield return SupabaseCreateOnlineMatch(GameMode.Normal, "waiting");
                if (!_supabaseStatus.StartsWith("Created", StringComparison.Ordinal))
                {
                    ShowOnline();
                    yield break;
                }
            }

            var now = DateTime.UtcNow.ToString("o");
            var json = "{"
                + JsonPair("room_id", _supabaseLastRoomId) + ","
                + JsonPair("match_id", _supabaseLastMatchId) + ","
                + JsonPair("from_player_id", _supabaseSession.user.id) + ","
                + JsonPair("to_player_id", playerId) + ","
                + JsonPair("status", "pending") + ","
                + JsonPair("created_at", now) + ","
                + JsonPair("updated_at", now)
                + "}";

            using (var request = JsonRequest(RestUrl("friend_invites"), "POST", json, _supabaseSession.access_token))
            {
                request.SetRequestHeader("Prefer", "return=minimal");
                yield return request.SendWebRequest();
                _supabaseStatus = IsSuccess(request)
                    ? "Invite sent. Room code: " + _lastRoomCode
                    : "Invite failed: " + ResponseSummary(request);
                ShowOnline();
            }
        }

        private System.Collections.IEnumerator SupabaseLoadInviteInbox()
        {
            _supabaseStatus = "Loading invites...";
            ShowInviteInbox(null);
            yield return SupabaseEnsureSignedIn();
            if (_supabaseSession == null || string.IsNullOrEmpty(_supabaseSession.access_token))
            {
                _supabaseStatus = "Sign in failed.";
                ShowInviteInbox(null);
                yield break;
            }

            var url = RestUrl("friend_invites")
                + "?to_player_id=eq." + UnityWebRequest.EscapeURL(_supabaseSession.user.id)
                + "&status=eq.pending&select=*&order=created_at.desc&limit=5";

            using (var request = JsonRequest(url, "GET", "", _supabaseSession.access_token))
            {
                yield return request.SendWebRequest();
                if (!IsSuccess(request))
                {
                    _supabaseStatus = "Inbox load failed: " + ResponseSummary(request);
                    ShowInviteInbox(null);
                    yield break;
                }

                var rows = MiniJson.Deserialize(request.downloadHandler.text) as List<object>;
                if (rows == null || rows.Count == 0)
                {
                    _supabaseStatus = "招待がありません";
                    ShowInviteInbox(new List<Dictionary<string, object>>());
                    yield break;
                }

                var invites = rows.Select(row => row as Dictionary<string, object>).Where(row => row != null).ToList();
                _supabaseStatus = "Select an invite.";
                ShowInviteInbox(invites);
            }
        }

        private void ShowInviteInbox(List<Dictionary<string, object>> invites)
        {
            var root = Panel("InviteInbox", ShogiBeyondTheme.SpaceNavy);
            DrawRetroFutureGridBackground(root);
            Text(root, AppBuild, 14, new Vector2(0.5f, 0.985f), new Vector2(900, 28), WithAlpha(ShogiBeyondTheme.RetroCream, 0.75f));
            DrawAstroPanel(root, new Vector2(0.5f, 0.55f), new Vector2(940, 920), ShogiBeyondTheme.RetroCream);
            DrawAstroHeader(root, "FRIEND INVITES", new Vector2(0.5f, 0.77f), new Vector2(760, 86));
            Text(root, _supabaseStatus, 24, new Vector2(0.5f, 0.69f), new Vector2(820, 80), WithAlpha(ShogiBeyondTheme.Mint, 0.95f));

            if (invites == null)
            {
                Text(root, "LOADING", 38, new Vector2(0.5f, 0.55f), new Vector2(760, 90), ShogiBeyondTheme.RetroCream).fontStyle = FontStyle.Bold;
            }
            else if (invites.Count == 0)
            {
                Text(root, "招待がありません", 34, new Vector2(0.5f, 0.55f), new Vector2(760, 90), ShogiBeyondTheme.RetroCream).fontStyle = FontStyle.Bold;
            }
            else
            {
                const float rowHeight = 92f;
                const float gap = 12f;
                var total = invites.Count * rowHeight + (invites.Count - 1) * gap;
                var topY = total * 0.5f - rowHeight * 0.5f;
                for (var i = 0; i < invites.Count; i++)
                {
                    var invite = invites[i];
                    var y = topY - i * (rowHeight + gap);
                    var roomId = ValueString(invite, "room_id");
                    var from = Shorten(ValueString(invite, "from_player_id"), 12);
                    UiBlock(root, new Vector2(0, y), new Vector2(760, rowHeight), ShogiBeyondTheme.RetroCream, 12);
                    UiBlock(root, new Vector2(-80, y), new Vector2(560, rowHeight - 24), ShogiBeyondTheme.DeepNavy, 8);
                    Text(root, "FROM " + from, 22, new Vector2(0.5f, 0.5f), new Vector2(500, rowHeight - 24), ShogiBeyondTheme.RetroCream).GetComponent<RectTransform>().anchoredPosition = new Vector2(-110, y);
                    var capturedRoomId = roomId;
                    AstroButton(root, "JOIN", new Vector2(0.68f, 0.5f + y / 1920f), new Vector2(210, 58), ShogiBeyondTheme.AlertRed, ShogiBeyondTheme.RetroCream, () => StartCoroutine(SupabaseJoinInviteRoom(capturedRoomId)));
                }
            }

            AstroButton(root, "BACK", new Vector2(0.5f, 0.23f), new Vector2(360, 70), ShogiBeyondTheme.PanelBlue, ShogiBeyondTheme.RetroCream, ShowMode);
        }

        private System.Collections.IEnumerator SupabaseJoinInviteRoom(string roomId)
        {
            if (string.IsNullOrWhiteSpace(roomId))
            {
                _supabaseStatus = "Invite room is missing.";
                ShowInviteInbox(new List<Dictionary<string, object>>());
                yield break;
            }

            using (var roomRequest = JsonRequest(RestUrl("rooms") + "?id=eq." + UnityWebRequest.EscapeURL(roomId) + "&select=code&limit=1", "GET", "", _supabaseSession.access_token))
            {
                yield return roomRequest.SendWebRequest();
                if (!IsSuccess(roomRequest))
                {
                    _supabaseStatus = "Invite room load failed: " + ResponseSummary(roomRequest);
                    ShowInviteInbox(new List<Dictionary<string, object>>());
                    yield break;
                }

                var rooms = MiniJson.Deserialize(roomRequest.downloadHandler.text) as List<object>;
                var room = rooms != null && rooms.Count > 0 ? rooms[0] as Dictionary<string, object> : null;
                var code = ValueString(room, "code");
                if (string.IsNullOrEmpty(code))
                {
                    _supabaseStatus = "Invite room not found.";
                    ShowInviteInbox(new List<Dictionary<string, object>>());
                    yield break;
                }

                _lastRoomCode = code;
                _supabaseStatus = "Joining room " + code + "...";
                yield return SupabaseJoinRoomByCode(code);
            }
        }

        private System.Collections.IEnumerator SupabaseCleanupOrphanRooms()
        {
            if (_supabaseSession == null || string.IsNullOrEmpty(_supabaseSession.access_token)) yield break;
            using (var request = JsonRequest(RestUrl("rpc/cleanup_orphan_online_rooms"), "POST", "{}", _supabaseSession.access_token))
            {
                request.SetRequestHeader("Prefer", "return=minimal");
                yield return request.SendWebRequest();
            }
        }

        private System.Collections.IEnumerator PatchTable(string table, string id, string json)
        {
            using (var request = JsonRequest(RestUrl(table) + "?id=eq." + UnityWebRequest.EscapeURL(id), "PATCH", json, _supabaseSession.access_token))
            {
                request.SetRequestHeader("Prefer", "return=minimal");
                yield return request.SendWebRequest();
                if (!IsSuccess(request))
                    _supabaseStatus = "Patch " + table + " failed: " + ResponseSummary(request);
            }
        }

        private void StartMatchPolling(string matchId)
        {
            if (string.IsNullOrEmpty(matchId)) return;
            _pollingMatchId = matchId;
            StartCoroutine(SupabasePollMatchState(matchId));
        }

        private void StartRealtimeSubscription(string matchId)
        {
            if (string.IsNullOrEmpty(matchId)) return;
            StopRealtimeSubscription();
            _pollingMatchId = "";
            _realtimeMatchId = matchId;
            _realtimeCts = new CancellationTokenSource();
            _supabaseStatus = "Connecting Realtime for match: " + Shorten(matchId, 8);
            _ = RunRealtimeSubscription(matchId, _realtimeCts.Token);
        }

        private void StopRealtimeSubscription()
        {
            _pollingMatchId = "";
            _realtimeMatchId = "";
            try { _realtimeCts?.Cancel(); } catch { }
            try { _realtimeSocket?.Abort(); } catch { }
            try { _realtimeSocket?.Dispose(); } catch { }
            _realtimeSocket = null;
            _realtimeCts = null;
        }

        private async Task RunRealtimeSubscription(string matchId, CancellationToken token)
        {
            try
            {
                var socket = new ClientWebSocket();
                _realtimeSocket = socket;
                var url = RealtimeWebSocketUrl();
                await socket.ConnectAsync(new Uri(url), token);

                var topic = "realtime:match-" + matchId;
                var joinRef = NextRealtimeRef();
                var joinMessage = "{"
                    + JsonPair("topic", topic) + ","
                    + JsonPair("event", "phx_join") + ","
                    + "\"payload\":{"
                        + "\"config\":{"
                            + "\"broadcast\":{\"ack\":false,\"self\":false},"
                            + "\"presence\":{\"enabled\":false},"
                            + "\"postgres_changes\":[{\"event\":\"UPDATE\",\"schema\":\"public\",\"table\":\"matches\",\"filter\":\"id=eq." + EscapeJson(matchId) + "\"}],"
                            + "\"private\":false"
                        + "},"
                        + JsonPair("access_token", _supabaseSession.access_token)
                    + "},"
                    + JsonPair("ref", joinRef) + ","
                    + JsonPair("join_ref", joinRef)
                    + "}";

                await SendRealtime(socket, joinMessage, token);
                EnqueueMainThread(() => _supabaseStatus = "Realtime connecting...");

                var heartbeatTask = RunRealtimeHeartbeat(socket, token);
                await RunRealtimeReceiveLoop(socket, matchId, token);
                await heartbeatTask;
            }
            catch (OperationCanceledException)
            {
            }
            catch (Exception ex)
            {
                EnqueueMainThread(() =>
                {
                    if (_realtimeMatchId != matchId) return;
                    _supabaseStatus = "Realtime failed. Polling fallback: " + Shorten(ex.Message, 120);
                    StartMatchPolling(matchId);
                });
            }
        }

        private async Task RunRealtimeHeartbeat(ClientWebSocket socket, CancellationToken token)
        {
            while (!token.IsCancellationRequested && socket.State == WebSocketState.Open)
            {
                await Task.Delay(TimeSpan.FromSeconds(20), token);
                var message = "{"
                    + JsonPair("topic", "phoenix") + ","
                    + JsonPair("event", "heartbeat") + ","
                    + "\"payload\":{},"
                    + JsonPair("ref", NextRealtimeRef()) + ","
                    + "\"join_ref\":null"
                    + "}";
                await SendRealtime(socket, message, token);
            }
        }

        private async Task RunRealtimeReceiveLoop(ClientWebSocket socket, string matchId, CancellationToken token)
        {
            var buffer = new byte[8192];
            while (!token.IsCancellationRequested && socket.State == WebSocketState.Open)
            {
                var text = new System.Text.StringBuilder();
                WebSocketReceiveResult result;
                do
                {
                    result = await socket.ReceiveAsync(new ArraySegment<byte>(buffer), token);
                    if (result.MessageType == WebSocketMessageType.Close) return;
                    text.Append(System.Text.Encoding.UTF8.GetString(buffer, 0, result.Count));
                } while (!result.EndOfMessage);

                HandleRealtimeMessage(matchId, text.ToString());
            }
        }

        private async Task SendRealtime(ClientWebSocket socket, string message, CancellationToken token)
        {
            var bytes = System.Text.Encoding.UTF8.GetBytes(message);
            await socket.SendAsync(new ArraySegment<byte>(bytes), WebSocketMessageType.Text, true, token);
        }

        private void HandleRealtimeMessage(string matchId, string json)
        {
            var root = MiniJson.Deserialize(json) as Dictionary<string, object>;
            if (root == null) return;

            var eventName = ValueString(root, "event");
            var payload = root.ContainsKey("payload") ? root["payload"] as Dictionary<string, object> : null;

            if (eventName == "phx_reply")
            {
                var status = ValueString(payload, "status");
                EnqueueMainThread(() =>
                {
                    if (_realtimeMatchId != matchId) return;
                    _supabaseStatus = status == "ok" ? "Realtime joined." : "Realtime join failed: " + json;
                });
                return;
            }

            if (eventName == "system")
            {
                var status = ValueString(payload, "status");
                var message = ValueString(payload, "message");
                EnqueueMainThread(() =>
                {
                    if (_realtimeMatchId != matchId) return;
                    _supabaseStatus = status == "ok" ? "Realtime live." : "Realtime system: " + Shorten(message, 120);
                });
                return;
            }

            if (eventName != "postgres_changes" || payload == null) return;

            var data = payload.ContainsKey("data") ? payload["data"] as Dictionary<string, object> : null;
            var record = data != null && data.ContainsKey("record") ? data["record"] as Dictionary<string, object> : null;
            if (record == null) return;

            EnqueueMainThread(() =>
            {
                HandleMatchRecordFromRealtimeOrRefresh(matchId, record);
            });
        }

        private void HandleMatchRecordFromRealtimeOrRefresh(string matchId, Dictionary<string, object> record)
        {
            if (_realtimeMatchId != matchId && _supabaseLastMatchId != matchId) return;

            var status = ValueString(record, "status");
            var mode = ParseMode(ValueString(record, "mode", ModeName(_selectedMode)));
            var serverMoveNumber = Convert.ToInt32(ValueNumber(record, "move_number", _supabaseMoveNumber));

            if (_waitingForOpponent)
            {
                if (status == "started" || status == "ready")
                {
                    var state = record.ContainsKey("authoritative_state") ? record["authoritative_state"] as Dictionary<string, object> : null;
                    StartCoroutine(ShowMatchedThenOpenGame(matchId, mode, serverMoveNumber, state));
                }
                else
                {
                    _supabaseStatus = "Waiting for opponent. Share room code: " + _lastRoomCode;
                }
                return;
            }

            if (serverMoveNumber < _supabaseMoveNumber) return;
            var authoritativeState = record.ContainsKey("authoritative_state") ? record["authoritative_state"] as Dictionary<string, object> : null;
            if (!TryApplyAuthoritativeState(authoritativeState)) return;
            _supabaseMoveNumber = serverMoveNumber;
            _gameStatus = _game.GameOver ? "Game over." : "Realtime synced. Turn: " + _game.Turn;
            ShowGame();
        }

        private System.Collections.IEnumerator ShowMatchedThenOpenGame(string matchId, GameMode mode, int serverMoveNumber, Dictionary<string, object> authoritativeState)
        {
            _waitingForOpponent = false;
            _selectedMode = mode;
            _supabaseMoveNumber = serverMoveNumber;

            var opponentName = "\u5bfe\u6226\u76f8\u624b";
            if (_supabaseSession != null && !string.IsNullOrEmpty(_supabaseSession.access_token))
            {
                using (var playersRequest = JsonRequest(RestUrl("match_players") + "?match_id=eq." + UnityWebRequest.EscapeURL(matchId) + "&seat=eq.gote&select=player_id&limit=1", "GET", "", _supabaseSession.access_token))
                {
                    yield return playersRequest.SendWebRequest();
                    if (IsSuccess(playersRequest))
                    {
                        var rows = MiniJson.Deserialize(playersRequest.downloadHandler.text) as List<object>;
                        var row = rows != null && rows.Count > 0 ? rows[0] as Dictionary<string, object> : null;
                        yield return LoadDisplayName(ValueString(row, "player_id"), value =>
                        {
                            if (!string.IsNullOrWhiteSpace(value))
                                opponentName = value;
                        });
                    }
                }
            }

            _supabaseStatus = opponentName + "\u3068\u30de\u30c3\u30c1\u30f3\u30b0\u3057\u307e\u3057\u305f";
            if (_waitingInRandomMatch && _randomMatchActionMenu != null)
            {
                DrawMatchingStatus(_randomMatchActionMenu, _supabaseStatus);
                yield return new WaitForSeconds(0.85f);
                _waitingInRandomMatch = false;
                _randomMatchActionMenu = null;
                yield return AnimateCurrentModeSelectionTransition(OpenGameAfterMatched(mode, authoritativeState));
                yield break;
            }

            ShowWaitingRoom();
            yield return new WaitForSeconds(0.85f);
            _waitingInRandomMatch = false;
            _randomMatchActionMenu = null;
            yield return OpenGameAfterMatched(mode, authoritativeState);
        }

        private System.Collections.IEnumerator OpenGameAfterMatched(GameMode mode, Dictionary<string, object> authoritativeState)
        {
            StartGame(mode, true);
            _gameStatus = "Opponent joined. Turn: " + _game.Turn;
            TryApplyAuthoritativeState(authoritativeState);
            ShowGame();
            FadeInCurrentScreenFromBlack();
            yield break;
        }

        private string RealtimeWebSocketUrl()
        {
            var uri = new Uri(TrimSlash(_supabaseConfig.projectUrl));
            return "wss://" + uri.Host + "/realtime/v1/websocket?apikey=" + Uri.EscapeDataString(_supabaseConfig.anonPublicKey) + "&vsn=1.0.0";
        }

        private string NextRealtimeRef()
        {
            _realtimeRef++;
            return _realtimeRef.ToString();
        }

        private void EnqueueMainThread(Action action)
        {
            lock (_mainThreadActions)
            {
                _mainThreadActions.Enqueue(action);
            }
        }

        private System.Collections.IEnumerator SupabasePollMatchState(string matchId)
        {
            while (_pollingMatchId == matchId && !string.IsNullOrEmpty(_supabaseLastMatchId))
            {
                yield return new WaitForSeconds(2f);
                if (_supabaseSession == null || string.IsNullOrEmpty(_supabaseSession.access_token)) continue;

                var url = RestUrl("matches")
                    + "?id=eq." + UnityWebRequest.EscapeURL(matchId)
                    + "&select=authoritative_state,move_number,current_turn,status&limit=1";

                using (var request = JsonRequest(url, "GET", "", _supabaseSession.access_token))
                {
                    yield return request.SendWebRequest();
                    if (!IsSuccess(request)) continue;

                    var rows = MiniJson.Deserialize(request.downloadHandler.text) as List<object>;
                    if (rows == null || rows.Count == 0) continue;

                    var row = rows[0] as Dictionary<string, object>;
                    if (row == null) continue;

                    var serverMoveNumber = Convert.ToInt32(ValueNumber(row, "move_number", _supabaseMoveNumber));
                    if (serverMoveNumber < _supabaseMoveNumber) continue;

                    var state = row.ContainsKey("authoritative_state") ? row["authoritative_state"] as Dictionary<string, object> : null;
                    if (TryApplyAuthoritativeState(state))
                    {
                        _supabaseMoveNumber = serverMoveNumber;
                        _gameStatus = _game.GameOver ? "Game over." : "Synced from Supabase. Turn: " + _game.Turn;
                        ShowGame();
                    }
                }
            }
        }

        private void ApplyAcceptedLocalMove(MoveOption move, bool promote)
        {
            _game.Apply(move, promote);
            _selectedBoard = null;
            _selectedHand = null;
            _activeMoves.Clear();
            _gameStatus = _game.GameOver ? "Game over." : "Move accepted. Turn: " + _game.Turn;
            if (_game.GameOver) FinishGame();
            else ShowGame();
        }

        private bool TryApplyAuthoritativeStateFromResponse(string json)
        {
            var root = MiniJson.Deserialize(json) as Dictionary<string, object>;
            if (root == null) return false;

            var state = root.ContainsKey("state")
                ? root["state"] as Dictionary<string, object>
                : root.ContainsKey("state_after")
                    ? root["state_after"] as Dictionary<string, object>
                    : null;

            return TryApplyAuthoritativeState(state);
        }

        private bool TryApplyAuthoritativeState(Dictionary<string, object> state)
        {
            if (state == null) return false;
            var board = state.ContainsKey("board") ? state["board"] as List<object> : null;
            if (board == null || board.Count != 9) return false;

            var next = new ShogiState { Mode = ParseMode(ValueString(state, "mode")) };
            for (var y = 0; y < 9; y++)
            {
                var row = board[y] as List<object>;
                if (row == null || row.Count != 9) return false;
                for (var x = 0; x < 9; x++)
                {
                    var cell = row[x] as Dictionary<string, object>;
                    if (cell == null)
                    {
                        next.Board[x, y] = null;
                        continue;
                    }

                    var materials = ParseMaterials(cell);
                    next.Board[x, y] = new Piece(ParsePieceKind(ValueString(cell, "kind")), ParseSide(ValueString(cell, "owner")), materials);
                }
            }

            next.Turn = ParseSide(ValueString(state, "turn"));
            next.GameOver = ValueString(state, "status") == "completed";
            next.ResultReason = ValueString(state, "resultReason");
            var winner = ValueString(state, "winner");
            next.Winner = string.IsNullOrEmpty(winner) ? (PlayerSide?)null : ParseSide(winner);

            var hands = state.ContainsKey("hands") ? state["hands"] as Dictionary<string, object> : null;
            if (hands != null)
            {
                ApplyHand(next, hands, "sente", PlayerSide.Sente);
                ApplyHand(next, hands, "gote", PlayerSide.Gote);
            }

            var lastMove = state.ContainsKey("lastMove") ? state["lastMove"] as Dictionary<string, object> : null;
            if (lastMove != null)
            {
                next.LastFrom = ParseNullablePos(lastMove.ContainsKey("from") ? lastMove["from"] : null);
                next.LastTo = ParseNullablePos(lastMove.ContainsKey("to") ? lastMove["to"] : null);
            }

            _game = next;
            _supabaseMoveNumber = Convert.ToInt32(ValueNumber(state, "moveNumber", _supabaseMoveNumber));
            return true;
        }

        private static void ApplyHand(ShogiState state, Dictionary<string, object> hands, string key, PlayerSide side)
        {
            var hand = hands.ContainsKey(key) ? hands[key] as Dictionary<string, object> : null;
            if (hand == null) return;
            foreach (var piece in new[] { PieceKind.Pawn, PieceKind.Lance, PieceKind.Knight, PieceKind.Silver, PieceKind.Gold, PieceKind.Bishop, PieceKind.Rook })
                state.Hands[side][piece] = Convert.ToInt32(ValueNumber(hand, PieceKindKey(piece), 0));
        }

        private static BoardPos? ParseNullablePos(object value)
        {
            var dict = value as Dictionary<string, object>;
            if (dict == null) return null;
            return new BoardPos(Convert.ToInt32(ValueNumber(dict, "x", 0)), Convert.ToInt32(ValueNumber(dict, "y", 0)));
        }

        private static PieceKind[] ParseMaterials(Dictionary<string, object> cell)
        {
            var values = cell.ContainsKey("materials") ? cell["materials"] as List<object> : null;
            if (values == null || values.Count == 0) return null;
            return values.Select(value => ParsePieceKind(Convert.ToString(value))).ToArray();
        }

        private static string ValueString(Dictionary<string, object> dict, string key, string fallback = "")
        {
            if (dict == null || !dict.ContainsKey(key) || dict[key] == null) return fallback;
            return Convert.ToString(dict[key]);
        }

        private static double ValueNumber(Dictionary<string, object> dict, string key, double fallback = 0)
        {
            if (dict == null || !dict.ContainsKey(key) || dict[key] == null) return fallback;
            try { return Convert.ToDouble(dict[key]); }
            catch { return fallback; }
        }

        private static GameMode ParseMode(string value)
        {
            switch ((value ?? "").ToLowerInvariant())
            {
                case "gacha": return GameMode.Gacha;
                case "cost": return GameMode.Cost;
                case "merge": return GameMode.Merge;
                default: return GameMode.Normal;
            }
        }

        private static PlayerSide ParseSide(string value)
        {
            return string.Equals(value, "gote", StringComparison.OrdinalIgnoreCase) ? PlayerSide.Gote : PlayerSide.Sente;
        }

        private static PieceKind ParsePieceKind(string value)
        {
            switch ((value ?? "").ToLowerInvariant())
            {
                case "king": return PieceKind.King;
                case "pawn": return PieceKind.Pawn;
                case "lance": return PieceKind.Lance;
                case "knight": return PieceKind.Knight;
                case "silver": return PieceKind.Silver;
                case "gold": return PieceKind.Gold;
                case "bishop": return PieceKind.Bishop;
                case "rook": return PieceKind.Rook;
                case "pro_pawn": return PieceKind.ProPawn;
                case "pro_lance": return PieceKind.ProLance;
                case "pro_knight": return PieceKind.ProKnight;
                case "pro_silver": return PieceKind.ProSilver;
                case "horse": return PieceKind.Horse;
                case "dragon": return PieceKind.Dragon;
                case "merged": return PieceKind.Merged;
                default: return PieceKind.Pawn;
            }
        }

        private static string PieceKindKey(PieceKind kind)
        {
            switch (kind)
            {
                case PieceKind.Pawn: return "pawn";
                case PieceKind.Lance: return "lance";
                case PieceKind.Knight: return "knight";
                case PieceKind.Silver: return "silver";
                case PieceKind.Gold: return "gold";
                case PieceKind.Bishop: return "bishop";
                case PieceKind.Rook: return "rook";
                case PieceKind.ProPawn: return "pro_pawn";
                case PieceKind.ProLance: return "pro_lance";
                case PieceKind.ProKnight: return "pro_knight";
                case PieceKind.ProSilver: return "pro_silver";
                case PieceKind.Horse: return "horse";
                case PieceKind.Dragon: return "dragon";
                case PieceKind.Merged: return "merged";
                case PieceKind.King: return "king";
                default: return "pawn";
            }
        }

        private bool HasSupabaseConfig()
        {
            return _supabaseConfig != null &&
                   !string.IsNullOrWhiteSpace(_supabaseConfig.projectUrl) &&
                   !string.IsNullOrWhiteSpace(_supabaseConfig.anonPublicKey);
        }

        private bool EnsureSignedIn()
        {
            if (HasSupabaseConfig() && _supabaseSession != null && !string.IsNullOrEmpty(_supabaseSession.access_token))
                return true;

            _supabaseStatus = "Please run Anonymous Login first.";
            ShowOnline();
            return false;
        }

        private UnityWebRequest JsonRequest(string url, string method, string body, string accessToken)
        {
            var request = new UnityWebRequest(url, method);
            var bytes = System.Text.Encoding.UTF8.GetBytes(body);
            request.uploadHandler = new UploadHandlerRaw(bytes);
            request.downloadHandler = new DownloadHandlerBuffer();
            request.SetRequestHeader("Content-Type", "application/json");
            request.SetRequestHeader("apikey", _supabaseConfig.anonPublicKey);
            request.SetRequestHeader("Authorization", "Bearer " + (string.IsNullOrEmpty(accessToken) ? _supabaseConfig.anonPublicKey : accessToken));
            return request;
        }

        private string RestUrl(string table)
        {
            return TrimSlash(_supabaseConfig.projectUrl) + "/rest/v1/" + table;
        }

        private static bool IsSuccess(UnityWebRequest request)
        {
            return request.responseCode >= 200 && request.responseCode < 300;
        }

        private static string ResponseSummary(UnityWebRequest request)
        {
            var body = string.IsNullOrEmpty(request.downloadHandler.text) ? request.error : request.downloadHandler.text;
            return request.responseCode + " " + Shorten(body, 260);
        }

        private static string TrimSlash(string value)
        {
            return (value ?? "").TrimEnd('/');
        }

        private static string JsonPair(string key, string value)
        {
            return "\"" + EscapeJson(key) + "\":\"" + EscapeJson(value) + "\"";
        }

        private string InitialServerStateJson(GameMode mode, ShogiState initialState = null)
        {
            var state = initialState;
            if (state == null)
            {
                if (mode == GameMode.Gacha)
                    state = ShogiState.CreateGacha(_gachaWeights);
                else if (mode == GameMode.Cost)
                    state = ShogiState.CreateCost(_costSetup);
                else
                    state = ShogiState.CreateStandard(mode);
            }

            return SerializeStateJson(state, "started");
        }

        private static string SerializeStateJson(ShogiState state, string status)
        {
            return "{"
                + JsonPair("mode", ModeName(state.Mode)) + ","
                + "\"board\":" + SerializeBoardJson(state) + ","
                + "\"hands\":" + SerializeHandsJson(state) + ","
                + JsonPair("turn", SideKey(state.Turn)) + ","
                + "\"moveNumber\":0,"
                + JsonPair("status", status) + ","
                + "\"winner\":null,"
                + "\"resultReason\":null,"
                + "\"lastMove\":null,"
                + "\"positionHistory\":[]"
                + "}";
        }

        private static string SerializeBoardJson(ShogiState state)
        {
            var rows = new List<string>();
            for (var y = 0; y < 9; y++)
            {
                var cells = new List<string>();
                for (var x = 0; x < 9; x++)
                {
                    var piece = state.Board[x, y];
                    cells.Add(piece == null
                        ? "null"
                        : SerializePieceJson(piece));
                }
                rows.Add("[" + string.Join(",", cells) + "]");
            }
            return "[" + string.Join(",", rows) + "]";
        }

        private static string SerializePieceJson(Piece piece)
        {
            var json = "{" + JsonPair("kind", PieceKindKey(piece.Kind)) + "," + JsonPair("owner", SideKey(piece.Owner));
            if (piece.Materials != null && piece.Materials.Length > 0)
                json += ",\"materials\":[" + string.Join(",", piece.Materials.Select(kind => "\"" + PieceKindKey(kind) + "\"")) + "]";
            return json + "}";
        }

        private static string SerializeHandsJson(ShogiState state)
        {
            return "{"
                + JsonPair("sente", "placeholder").Replace("\"placeholder\"", SerializeHandJson(state, PlayerSide.Sente)) + ","
                + JsonPair("gote", "placeholder").Replace("\"placeholder\"", SerializeHandJson(state, PlayerSide.Gote))
                + "}";
        }

        private static string SerializeHandJson(ShogiState state, PlayerSide side)
        {
            var parts = new List<string>();
            foreach (var kind in new[] { PieceKind.Pawn, PieceKind.Lance, PieceKind.Knight, PieceKind.Silver, PieceKind.Gold, PieceKind.Bishop, PieceKind.Rook })
                parts.Add("\"" + PieceKindKey(kind) + "\":" + state.Hands[side][kind]);
            return "{" + string.Join(",", parts) + "}";
        }

        private static string SideKey(PlayerSide side)
        {
            return side == PlayerSide.Sente ? "sente" : "gote";
        }

        private static string EscapeJson(string value)
        {
            return (value ?? "")
                .Replace("\\", "\\\\")
                .Replace("\"", "\\\"")
                .Replace("\n", "\\n")
                .Replace("\r", "\\r");
        }

        private static string Shorten(string value, int max)
        {
            if (string.IsNullOrEmpty(value) || value.Length <= max) return value;
            return value.Substring(0, max) + "...";
        }

        private static string ModeName(GameMode mode)
        {
            switch (mode)
            {
                case GameMode.Normal: return "normal";
                case GameMode.Gacha: return "gacha";
                case GameMode.Cost: return "cost";
                case GameMode.Merge: return "merge";
                default: return "normal";
            }
        }

        private void ShowGuard(bool banned)
        {
            var root = Panel("Guard", ShogiBeyondTheme.SpaceNavy);
            DrawAstroBackground(root);
            DrawAstroPanel(root, new Vector2(0.5f, 0.54f), new Vector2(930, 470), banned ? ShogiBeyondTheme.Coral : ShogiBeyondTheme.RetroCream);
            DrawAstroHeader(root, banned ? "ACCESS LIMITED" : "MAINTENANCE", new Vector2(0.5f, 0.62f), new Vector2(820, 92));
            Text(root, banned ? "This account cannot play right now." : "Service is temporarily unavailable.", 29, new Vector2(0.5f, 0.52f), new Vector2(820, 90), ShogiBeyondTheme.RetroCream);
            AstroButton(root, "RETRY", new Vector2(0.5f, 0.4f), new Vector2(440, 78), ShogiBeyondTheme.AlertRed, ShogiBeyondTheme.RetroCream, ShowTitle);
        }

        private void StartGame(GameMode mode, bool onlineMatch = false)
        {
            if (mode == GameMode.CpuBattle)
            {
                ShowMode();
                return;
            }

            if (!onlineMatch)
            {
                StopRealtimeSubscription();
                _supabaseLastRoomId = "";
                _supabaseLastMatchId = "";
                _supabaseMoveNumber = 0;
                _waitingInRandomMatch = false;
                _waitingForOpponent = false;
                _randomMatchActionMenu = null;
            }

            _selectedMode = mode;
            _game = ShogiState.CreateStandard(mode);
            _selectedBoard = null;
            _selectedHand = null;
            _activeMoves.Clear();
            _gameStatus = "Tap one of your pieces. Sente pieces are at the bottom.";
            ShowGame();
        }

        private void ShowGame()
        {
            var root = Panel("Game", ShogiBeyondTheme.CyberBlack);
            DrawCyberBackground(root);
            DrawGameHeader(root);
            DrawCapturedUnitsShelf(root, PlayerSide.Gote, new Vector2(0.5f, 0.82f), ShogiBeyondTheme.CyberPink, "\u76f8\u624b\u306e\u6301\u3061\u99d2", "CAPTURED UNITS");
            if (_game.IsInCheck(_game.Turn) && !_game.GameOver)
                Text(root, "CHECK", 30, new Vector2(0.5f, 0.855f), new Vector2(300, 50), ShogiBeyondTheme.Coral);
            var boardLayout = CalculateBoard3DLayout();
            DrawDuelBoardFrame(root, boardLayout);
            DrawBoard3D(root, boardLayout);
            DrawBoardCoordinates(root, boardLayout);
            DrawBoardInputOverlay(root, boardLayout);
            DrawGameFooter(root);
            DrawCapturedUnitsShelf(root, PlayerSide.Sente, new Vector2(0.5f, 0.105f), ShogiBeyondTheme.CyberCyan, "\u81ea\u5206\u306e\u6301\u3061\u99d2", "CAPTURED UNITS", true);
            Text(root, _gameStatus, 18, new Vector2(0.5f, 0.016f), new Vector2(900, 34), WithAlpha(Color.white, 0.78f));

            if (_game.GameOver)
            {
                var result = _game.Winner.HasValue ? (_game.Winner == PlayerSide.Sente ? "\u5148\u624b \u52dd\u5229" : "\u5f8c\u624b \u52dd\u5229") : "\u5f15\u304d\u5206\u3051";
                DrawAstroPanel(root, new Vector2(0.5f, 0.5f), new Vector2(850, 270), ShogiBeyondTheme.RetroCream);
                Text(root, result + "\n" + _game.ResultReason, 58, new Vector2(0.5f, 0.5f), new Vector2(820, 220), ShogiBeyondTheme.RetroCream);
                AstroButton(root, "\u30b3\u30b9\u30c8\u7de8\u6210\u3092\u4fdd\u5b58", new Vector2(0.5f, 0.28f), new Vector2(520, 72), _game.Mode == GameMode.Cost ? ShogiBeyondTheme.AlertRed : ShogiBeyondTheme.PanelBlue, ShogiBeyondTheme.RetroCream, () => { if (_game.Mode == GameMode.Cost) SaveCostFavorite(); });
            }
        }

        private void DrawGameHeader(RectTransform root)
        {
            DrawDuelPlayerCard(root, new Vector2(0.18f, 0.943f), "Rival_07", "RANK 5", ShogiBeyondTheme.CyberPink);
            DrawDuelTimer(root, new Vector2(0.5f, 0.943f), "09:40", ShogiBeyondTheme.CyberPink);
            DrawDuelMenuButton(root, new Vector2(0.84f, 0.943f));
        }

        private void DrawGameFooter(RectTransform root)
        {
            var name = string.IsNullOrWhiteSpace(_playerName) ? "Player_0824" : _playerName;
            DrawDuelPlayerCard(root, new Vector2(0.19f, 0.235f), name, "RANK 1", ShogiBeyondTheme.CyberCyan);
            DrawDuelTimer(root, new Vector2(0.5f, 0.235f), "09:52", ShogiBeyondTheme.CyberCyan);
            DrawDuelResignAndTurn(root, new Vector2(0.82f, 0.235f));
        }

        private void DrawDuelPlayerCard(RectTransform root, Vector2 anchor, string name, string rank, Color accent)
        {
            var size = new Vector2(330f, 110f);
            AstroBlock(root, anchor + new Vector2(0.006f, -0.004f), size + new Vector2(22f, 18f), WithAlpha(accent, 0.22f), 0f, 24);
            AstroBlock(root, anchor, size + new Vector2(10f, 10f), WithAlpha(accent, 0.86f), 0f, 22);
            AstroBlock(root, anchor, size, WithAlpha(ShogiBeyondTheme.CyberBlack, 0.82f), 0f, 18);
            DrawCyberAvatar(root, anchor + new Vector2(-0.115f, 0f), 78f, accent);
            var displayName = Text(root, string.IsNullOrWhiteSpace(name) ? "Player_0824" : name, 30, anchor + new Vector2(0.025f, 0.018f), new Vector2(210f, 42f), Color.white);
            displayName.alignment = TextAnchor.MiddleLeft;
            displayName.fontStyle = FontStyle.Bold;
            var rankText = Text(root, rank, 22, anchor + new Vector2(0.025f, -0.017f), new Vector2(210f, 34f), WithAlpha(Color.white, 0.82f));
            rankText.alignment = TextAnchor.MiddleLeft;
            AstroBlock(root, anchor + new Vector2(0.04f, -0.043f), new Vector2(190f, 8f), WithAlpha(accent, 0.94f), 0f, 5);
            AstroBlock(root, anchor + new Vector2(0.11f, -0.043f), new Vector2(95f, 4f), WithAlpha(Color.white, 0.3f), 0f, 4);
        }

        private void DrawDuelTimer(RectTransform root, Vector2 anchor, string value, Color accent)
        {
            var size = new Vector2(260f, 96f);
            AstroBlock(root, anchor + new Vector2(0.006f, -0.004f), size + new Vector2(22f, 18f), WithAlpha(accent, 0.24f), 0f, 20);
            AstroBlock(root, anchor, size + new Vector2(8f, 8f), WithAlpha(accent, 0.9f), 0f, 18);
            AstroBlock(root, anchor, size, WithAlpha(ShogiBeyondTheme.CyberBlack, 0.86f), 0f, 14);
            var label = Text(root, "\u6b8b\u308a\u6642\u9593", 18, anchor + new Vector2(0f, 0.026f), new Vector2(220f, 30f), WithAlpha(Color.white, 0.74f));
            label.alignment = TextAnchor.MiddleCenter;
            var timer = Text(root, value, 52, anchor + new Vector2(0f, -0.012f), new Vector2(230f, 62f), accent);
            timer.fontStyle = FontStyle.Bold;
            timer.alignment = TextAnchor.MiddleCenter;
            var glow = timer.gameObject.AddComponent<Outline>();
            glow.effectColor = WithAlpha(accent, 0.55f);
            glow.effectDistance = new Vector2(2f, -2f);
        }

        private void DrawDuelMenuButton(RectTransform root, Vector2 anchor)
        {
            var size = new Vector2(220f, 88f);
            AstroBlock(root, anchor + new Vector2(0.006f, -0.004f), size + new Vector2(20f, 16f), WithAlpha(Color.black, 0.62f), 0f, 18);
            AstroBlock(root, anchor, size + new Vector2(8f, 8f), WithAlpha(Color.white, 0.28f), 0f, 16);
            var button = Button(root, "\u30e1\u30cb\u30e5\u30fc", anchor, size, WithAlpha(ShogiBeyondTheme.CyberBlack, 0.88f), ShowMode);
            var text = button.GetComponentInChildren<Text>();
            text.fontSize = 28;
            text.fontStyle = FontStyle.Bold;
            text.color = Color.white;
            DrawHamburger(root, anchor + new Vector2(0.078f, 0f));
        }

        private void DrawDuelResignAndTurn(RectTransform root, Vector2 anchor)
        {
            var turnLabel = _game.Turn == PlayerSide.Sente ? "\u81ea\u5206\u306e\u30bf\u30fc\u30f3" : "\u76f8\u624b\u306e\u30bf\u30fc\u30f3";
            var panel = CyberPanel(root, "TurnPanel", anchor + new Vector2(0.03f, 0.03f), new Vector2(280f, 86f));
            Text(panel, "\u30bf\u30fc\u30f3 " + Mathf.Max(1, _supabaseMoveNumber + 1), 26, new Vector2(0.5f, 0.62f), new Vector2(250f, 34f), ShogiBeyondTheme.CyberPink).fontStyle = FontStyle.Bold;
            Text(panel, turnLabel, 22, new Vector2(0.5f, 0.28f), new Vector2(250f, 30f), WithAlpha(Color.white, 0.86f));
            CyberButton(root, "\u2691  \u6295\u4e86", anchor + new Vector2(-0.12f, -0.035f), new Vector2(210f, 70f), ShogiBeyondTheme.CyberPink, () =>
            {
                _game.GameOver = true;
                _game.Winner = ShogiState.Opponent(_game.Turn);
                _game.ResultReason = "\u6295\u4e86";
                FinishGame();
            });
        }

        private void DrawCapturedUnitsShelf(RectTransform root, PlayerSide side, Vector2 anchor, Color accent, string title, string subtitle, bool showInfo = false)
        {
            var size = new Vector2(1010f, 170f);
            AstroBlock(root, anchor + new Vector2(0.008f, -0.006f), size + new Vector2(20f, 20f), WithAlpha(accent, 0.18f), 0f, 24);
            AstroBlock(root, anchor, size + new Vector2(12f, 12f), WithAlpha(accent, 0.78f), 0f, 22);
            AstroBlock(root, anchor, size, WithAlpha(ShogiBeyondTheme.CyberBlack, 0.72f), 0f, 18);
            AstroBlock(root, anchor + new Vector2(0f, 0.079f), new Vector2(330f, 5f), WithAlpha(accent, 0.9f), 0f, 3);
            var titleText = Text(root, title, 25, anchor + new Vector2(0f, 0.052f), new Vector2(360f, 32f), accent);
            titleText.fontStyle = FontStyle.Bold;
            Text(root, subtitle, 17, anchor + new Vector2(0f, 0.031f), new Vector2(360f, 28f), WithAlpha(Color.white, 0.76f));

            var kinds = new[] { PieceKind.Pawn, PieceKind.Lance, PieceKind.Knight, PieceKind.Silver, PieceKind.Gold, PieceKind.Bishop, PieceKind.Rook };
            var startX = -0.36f;
            for (var i = 0; i < kinds.Length; i++)
            {
                var kind = kinds[i];
                var count = _game.Hands[side][kind];
                DrawCapturedPieceCard(root, anchor + new Vector2(startX + i * 0.12f, -0.015f), accent, ShortPieceLabel(kind), count);
            }

            Text(root, "\u2039", 70, anchor + new Vector2(-0.45f, -0.01f), new Vector2(60f, 90f), accent).fontStyle = FontStyle.Bold;
            Text(root, "\u203a", 70, anchor + new Vector2(0.45f, -0.01f), new Vector2(60f, 90f), accent).fontStyle = FontStyle.Bold;
            DrawCarouselDots(root, anchor + new Vector2(0f, -0.078f), accent);
            if (showInfo)
                DrawInfoButton(root, anchor + new Vector2(0.445f, 0.057f), accent);
        }

        private void DrawCapturedPieceCard(RectTransform root, Vector2 anchor, Color accent, string label, int count)
        {
            var size = new Vector2(88f, 106f);
            AstroBlock(root, anchor + new Vector2(0.004f, -0.004f), size + new Vector2(18f, 18f), WithAlpha(accent, 0.18f), 0f, 16);
            AstroBlock(root, anchor, size + new Vector2(8f, 8f), WithAlpha(accent, 0.84f), 0f, 14);
            AstroBlock(root, anchor, size, WithAlpha(ShogiBeyondTheme.CyberBlack, 0.88f), 0f, 12);
            var piece = Text(root, label, 38, anchor + new Vector2(0f, 0.014f), new Vector2(70f, 58f), accent);
            piece.fontStyle = FontStyle.Bold;
            var outline = piece.gameObject.AddComponent<Outline>();
            outline.effectColor = WithAlpha(Color.white, 0.48f);
            outline.effectDistance = new Vector2(1.4f, -1.4f);
            var countText = Text(root, "\u00d7" + Mathf.Max(0, count), 25, anchor + new Vector2(0f, -0.034f), new Vector2(74f, 32f), Color.white);
            countText.fontStyle = FontStyle.Bold;
        }

        private void DrawCarouselDots(RectTransform root, Vector2 anchor, Color accent)
        {
            for (var i = 0; i < 12; i++)
            {
                var w = i == 3 ? 58f : 9f;
                var color = i == 3 ? accent : WithAlpha(Color.white, 0.36f);
                AstroBlock(root, anchor + new Vector2((i - 5.5f) * 0.018f, 0f), new Vector2(w, 9f), color, 0f, 5);
            }
        }

        private void DrawInfoButton(RectTransform root, Vector2 anchor, Color accent)
        {
            var button = Button(root, "i", anchor, new Vector2(52f, 52f), WithAlpha(ShogiBeyondTheme.CyberBlack, 0.7f), () =>
            {
                _gameStatus = "\u99d2\u306e\u52d5\u304d\u65b9\u8aac\u660e\u306f\u5f8c\u7d9a\u3067\u8ffd\u52a0\u3057\u307e\u3059\u3002";
                ShowGame();
            });
            var image = button.GetComponent<Image>();
            image.sprite = RoundedSprite(26);
            image.type = Image.Type.Sliced;
            image.color = WithAlpha(accent, 0.8f);
            var text = button.GetComponentInChildren<Text>();
            text.fontSize = 30;
            text.fontStyle = FontStyle.Bold;
            text.color = ShogiBeyondTheme.CyberBlack;
        }

        private void DrawDuelBoardFrame(RectTransform root, Board3DLayout layout)
        {
            var size = new Vector2(layout.Size + 58f, layout.Size + 58f);
            var anchor = new Vector2(0.5f, 0.5f);
            var position = layout.Center;
            AstroBlock(root, anchor, size + new Vector2(26f, 26f), WithAlpha(ShogiBeyondTheme.CyberPink, 0.16f), 0f, 20).anchoredPosition = position + new Vector2(0f, -16f);
            AstroBlock(root, anchor, size + new Vector2(14f, 14f), WithAlpha(ShogiBeyondTheme.CyberCyan, 0.66f), 0f, 18).anchoredPosition = position;
            AstroBlock(root, anchor, size, WithAlpha(ShogiBeyondTheme.CyberBlack, 0.5f), 0f, 14).anchoredPosition = position;
        }

        private void DrawBoardCoordinates(RectTransform root, Board3DLayout layout)
        {
            var cell = layout.Size / 9f;
            var topY = layout.Center.y + layout.Size * 0.5f + 35f;
            var rightX = layout.Center.x + layout.Size * 0.5f + 34f;
            for (var i = 0; i < 9; i++)
            {
                var x = layout.Center.x - layout.Size * 0.5f + cell * (i + 0.5f);
                var num = (9 - i).ToString();
                var top = Text(root, num, 28, new Vector2(0.5f, 0.5f), new Vector2(44f, 34f), ShogiBeyondTheme.CyberCyan);
                top.GetComponent<RectTransform>().anchoredPosition = new Vector2(x, topY);
                top.fontStyle = FontStyle.Bold;

                var y = layout.Center.y + layout.Size * 0.5f - cell * (i + 0.5f);
                var rank = Text(root, JapaneseRank(i), 25, new Vector2(0.5f, 0.5f), new Vector2(44f, 34f), ShogiBeyondTheme.CyberCyan);
                rank.GetComponent<RectTransform>().anchoredPosition = new Vector2(rightX, y);
                rank.fontStyle = FontStyle.Bold;
            }
        }

        private static string JapaneseRank(int index)
        {
            switch (index)
            {
                case 0: return "\u4e00";
                case 1: return "\u4e8c";
                case 2: return "\u4e09";
                case 3: return "\u56db";
                case 4: return "\u4e94";
                case 5: return "\u516d";
                case 6: return "\u4e03";
                case 7: return "\u516b";
                default: return "\u4e5d";
            }
        }

        private static string ShortPieceLabel(PieceKind kind)
        {
            switch (kind)
            {
                case PieceKind.Pawn: return "\u6b69";
                case PieceKind.Lance: return "\u9999";
                case PieceKind.Knight: return "\u6842";
                case PieceKind.Silver: return "\u9280";
                case PieceKind.Gold: return "\u91d1";
                case PieceKind.Bishop: return "\u89d2";
                case PieceKind.Rook: return "\u98db";
                case PieceKind.Dragon: return "\u9f8d";
                default: return "\u99d2";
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
            var layout = CalculateBoard3DLayout();
            var boardSize = layout.Size;
            var cell = boardSize / 9f;
            var board = new GameObject("Board").AddComponent<RectTransform>();
            board.SetParent(root, false);
            board.anchorMin = board.anchorMax = new Vector2(0.5f, 0.5f);
            board.sizeDelta = new Vector2(boardSize, boardSize);
            board.anchoredPosition = layout.Center;
            var bg = board.gameObject.AddComponent<Image>();
            bg.color = WithAlpha(ShogiBeyondTheme.CyberPanel, 0.78f);

            UiBlock(board, new Vector2(0, -18), new Vector2(boardSize + 38, boardSize + 38), WithAlpha(ShogiBeyondTheme.CyberViolet, 0.22f), 12);
            UiBlock(board, Vector2.zero, new Vector2(boardSize + 18, boardSize + 18), WithAlpha(ShogiBeyondTheme.CyberCyan, 0.72f), 10);
            UiBlock(board, Vector2.zero, new Vector2(boardSize, boardSize), WithAlpha(ShogiBeyondTheme.CyberPanel, 0.95f), 8);

            for (var y = 0; y < 9; y++)
            {
                for (var x = 0; x < 9; x++)
                {
                    var pos = new BoardPos(x, y);
                    var piece = _game.Board[x, y];
                    var highlight = _activeMoves.Any(m => m.To.Equals(pos));
                    var cellAnchor = new Vector2((x + 0.5f) / 9f, 1f - (y + 0.5f) / 9f);
                    var cellPos = new Vector2((x - 4) * cell, (4 - y) * cell);
                    var selected = _selectedBoard.HasValue && _selectedBoard.Value.Equals(pos);
                    UiBlock(board, cellPos, new Vector2(cell - 3, cell - 3), selected ? WithAlpha(ShogiBeyondTheme.Sun, 0.34f) : highlight ? WithAlpha(ShogiBeyondTheme.CyberGreen, 0.28f) : WithAlpha(ShogiBeyondTheme.CyberBlack, 0.2f), 0);
                    if (piece != null)
                    {
                        var glow = piece.Owner == PlayerSide.Sente ? ShogiBeyondTheme.CyberCyan : ShogiBeyondTheme.CyberPink;
                        DrawCyberMiniPiece(board, cellAnchor, new Vector2(cell - 18, cell - 8), glow, PieceLabel(piece.Kind));
                    }
                    var b = Button(board, "", cellAnchor, new Vector2(cell - 4, cell - 4), WithAlpha(Color.clear, 0.01f), () => OnBoardTap(pos));
                    b.transform.SetAsLastSibling();
                }
            }
        }

        private void DrawBoard3D(RectTransform root, Board3DLayout layout)
        {
            EnsureBoard3DView();
            if (_board3DView == null || !_board3DView.IsReady)
            {
                DrawBoard(root);
                return;
            }

            var raw = new GameObject("Board3DView").AddComponent<RawImage>();
            raw.transform.SetParent(root, false);
            var rt = raw.GetComponent<RectTransform>();
            rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f);
            rt.sizeDelta = new Vector2(layout.Size, layout.Size);
            rt.anchoredPosition = layout.Center;

            var texture = EnsureBoard3DRenderTexture();
            raw.texture = texture;
            _board3DView.Sync(_game);
            _board3DView.SetHighlights(_activeMoves.Select(move => move.To), _selectedBoard);

            if (_board3DCamera != null)
            {
                ConfigureBoard3DCamera();
                _board3DCamera.targetTexture = texture;
            }
        }

        private void DrawBoardInputOverlay(RectTransform root, Board3DLayout layout)
        {
            var board = new GameObject("BoardInputOverlay").AddComponent<RectTransform>();
            board.SetParent(root, false);
            board.anchorMin = board.anchorMax = new Vector2(0.5f, 0.5f);
            board.sizeDelta = new Vector2(layout.Size, layout.Size);
            board.anchoredPosition = layout.Center;
            var image = board.gameObject.AddComponent<Image>();
            image.color = WithAlpha(Color.clear, 0.01f);
            board.gameObject.AddComponent<Board3DInputSurface>().Initialize(_board3DCamera, OnBoardTap);
        }

        private Board3DLayout CalculateBoard3DLayout()
        {
            var canvasSize = CalculateCanvasReferenceSize();
            var horizontalPadding = Mathf.Lerp(18f, 36f, Mathf.InverseLerp(1080f, 1600f, canvasSize.x));
            var topReserved = 465f;
            var bottomReserved = 590f;
            var availableHeight = Mathf.Max(620f, canvasSize.y - topReserved - bottomReserved);
            var availableWidth = Mathf.Max(620f, canvasSize.x - horizontalPadding * 2f);
            var size = Mathf.Min(availableWidth, availableHeight);
            size = Mathf.Clamp(size, 680f, 1060f);

            var topY = canvasSize.y * 0.5f - topReserved;
            var bottomY = -canvasSize.y * 0.5f + bottomReserved;
            var centerY = (topY + bottomY) * 0.5f;
            return new Board3DLayout(new Vector2(0f, centerY), size);
        }

        private Vector2 CalculateCanvasReferenceSize()
        {
            if (Screen.width <= 0 || Screen.height <= 0)
                return new Vector2(1080f, 1920f);

            var scaler = _canvas != null ? _canvas.GetComponent<CanvasScaler>() : null;
            var reference = scaler != null ? scaler.referenceResolution : new Vector2(1080f, 1920f);
            var match = scaler != null ? scaler.matchWidthOrHeight : 0f;
            var widthScale = Screen.width / reference.x;
            var heightScale = Screen.height / reference.y;
            var logWidth = Mathf.Log(widthScale, 2f);
            var logHeight = Mathf.Log(heightScale, 2f);
            var scale = Mathf.Pow(2f, Mathf.Lerp(logWidth, logHeight, match));
            if (scale <= 0.0001f)
                return reference;

            return new Vector2(Screen.width / scale, Screen.height / scale);
        }

        private RenderTexture EnsureBoard3DRenderTexture()
        {
            if (_board3DTexture != null && _board3DTexture.IsCreated())
                return _board3DTexture;

            _board3DTexture = new RenderTexture(1024, 1024, 24, RenderTextureFormat.ARGB32)
            {
                name = "ShogiBoard3DTexture",
                antiAliasing = 4
            };
            _board3DTexture.Create();
            return _board3DTexture;
        }

        private Texture2D EnsureCyberTunnelBackgroundTexture()
        {
            if (_cyberTunnelBackgroundTexture == null)
                _cyberTunnelBackgroundTexture = Resources.Load<Texture2D>("Backgrounds/cyber_tunnel_background");
            return _cyberTunnelBackgroundTexture;
        }

        private Texture2D EnsureTitleLogoTexture()
        {
            if (_titleLogoTexture == null)
                _titleLogoTexture = Resources.Load<Texture2D>("Logos/shogi_beyond_logo");
            return _titleLogoTexture;
        }

        private void EnsureBoard3DView()
        {
            if (_board3DView == null)
            {
                var rig = new GameObject("Shogi Board 3D Rig");
                DontDestroyOnLoad(rig);
                rig.transform.position = new Vector3(1000f, 0f, 0f);
                _board3DView = rig.AddComponent<ShogiBoard3DView>();
                _board3DView.Initialize();
            }

            if (_board3DCamera == null)
            {
                var cameraGo = new GameObject("Shogi Board 3D Camera");
                DontDestroyOnLoad(cameraGo);
                _board3DCamera = cameraGo.AddComponent<Camera>();
                _board3DCamera.clearFlags = CameraClearFlags.SolidColor;
                _board3DCamera.backgroundColor = ShogiBeyondTheme.CyberBlack;
                _board3DCamera.nearClipPlane = 0.1f;
                _board3DCamera.farClipPlane = 80f;
                ConfigureBoard3DCamera();

                var lightGo = new GameObject("Shogi Board 3D Light");
                DontDestroyOnLoad(lightGo);
                lightGo.transform.position = new Vector3(1000f, 7f, -5f);
                lightGo.transform.rotation = Quaternion.Euler(55f, 0f, 0f);
                var light = lightGo.AddComponent<Light>();
                light.type = LightType.Directional;
                light.intensity = 1.15f;
                light.color = Color.white;

                var cyanLightGo = new GameObject("Shogi Board 3D Cyan Rim");
                DontDestroyOnLoad(cyanLightGo);
                cyanLightGo.transform.position = new Vector3(996f, 3.6f, -3f);
                var cyanLight = cyanLightGo.AddComponent<Light>();
                cyanLight.type = LightType.Point;
                cyanLight.range = 9f;
                cyanLight.intensity = 1.3f;
                cyanLight.color = ShogiBeyondTheme.CyberCyan;

                var pinkLightGo = new GameObject("Shogi Board 3D Pink Rim");
                DontDestroyOnLoad(pinkLightGo);
                pinkLightGo.transform.position = new Vector3(1004f, 3.6f, 3f);
                var pinkLight = pinkLightGo.AddComponent<Light>();
                pinkLight.type = LightType.Point;
                pinkLight.range = 9f;
                pinkLight.intensity = 1.2f;
                pinkLight.color = ShogiBeyondTheme.CyberPink;
            }
        }

        private void ConfigureBoard3DCamera()
        {
            if (_board3DCamera == null)
                return;

            _board3DCamera.aspect = 1f;
            _board3DCamera.transform.position = new Vector3(1000f, 16.4f, -4.15f);
            _board3DCamera.transform.LookAt(new Vector3(1000f, 0f, 0.1f));
            FitBoard3DCameraToFrontEdge(0.996f);
        }

        private void FitBoard3DCameraToFrontEdge(float viewportFill)
        {
            if (_board3DCamera == null)
                return;

            viewportFill = Mathf.Clamp(viewportFill, 0.9f, 0.998f);
            const float boardHalf = 4.58f;
            var centerX = 1000f;
            var points = new[]
            {
                new Vector3(centerX - boardHalf, 0.00f, -boardHalf),
                new Vector3(centerX + boardHalf, 0.00f, -boardHalf),
                new Vector3(centerX - boardHalf, 0.64f, -boardHalf),
                new Vector3(centerX + boardHalf, 0.64f, -boardHalf),
            };

            var maxHorizontalTan = 0f;
            foreach (var point in points)
            {
                var cameraSpace = _board3DCamera.transform.InverseTransformPoint(point);
                if (cameraSpace.z <= 0.0001f)
                    continue;

                maxHorizontalTan = Mathf.Max(maxHorizontalTan, Mathf.Abs(cameraSpace.x) / cameraSpace.z);
            }

            var requiredTan = maxHorizontalTan / Mathf.Max(0.0001f, _board3DCamera.aspect) / viewportFill;
            _board3DCamera.fieldOfView = Mathf.Clamp(Mathf.Atan(requiredTan) * Mathf.Rad2Deg * 2f, 18f, 45f);
        }

        private void DrawHands(RectTransform root, PlayerSide side, float y)
        {
            return;
        }

        private void DrawHandPieceScroller(RectTransform root, PlayerSide side, Vector2 anchor, Vector2 size)
        {
            var viewport = new GameObject(side + "HandViewport").AddComponent<RectTransform>();
            viewport.SetParent(root, false);
            viewport.anchorMin = viewport.anchorMax = anchor;
            viewport.sizeDelta = size;
            viewport.anchoredPosition = Vector2.zero;
            var viewportImage = viewport.gameObject.AddComponent<Image>();
            viewportImage.color = WithAlpha(ShogiBeyondTheme.CyberBlack, 0.34f);
            viewportImage.sprite = RoundedSprite(10);
            viewportImage.type = Image.Type.Sliced;
            viewport.gameObject.AddComponent<RectMask2D>();

            var content = new GameObject("HandContent").AddComponent<RectTransform>();
            content.SetParent(viewport, false);
            content.anchorMin = new Vector2(0f, 0.5f);
            content.anchorMax = new Vector2(0f, 0.5f);
            content.pivot = new Vector2(0f, 0.5f);
            content.anchoredPosition = new Vector2(8f, 0f);
            content.sizeDelta = new Vector2(0f, size.y);

            var layout = content.gameObject.AddComponent<HorizontalLayoutGroup>();
            layout.childAlignment = TextAnchor.MiddleLeft;
            layout.spacing = 8f;
            layout.padding = new RectOffset(8, 8, 0, 0);
            layout.childControlWidth = false;
            layout.childControlHeight = false;
            layout.childForceExpandWidth = false;
            layout.childForceExpandHeight = false;
            var fitter = content.gameObject.AddComponent<ContentSizeFitter>();
            fitter.horizontalFit = ContentSizeFitter.FitMode.PreferredSize;
            fitter.verticalFit = ContentSizeFitter.FitMode.Unconstrained;

            var pieces = new[] { PieceKind.Pawn, PieceKind.Lance, PieceKind.Knight, PieceKind.Silver, PieceKind.Gold, PieceKind.Bishop, PieceKind.Rook };
            var hasAny = false;
            for (var i = 0; i < pieces.Length; i++)
            {
                var kind = pieces[i];
                var count = _game.Hands[side][kind];
                if (count <= 0)
                    continue;

                hasAny = true;
                DrawHandPieceButton(content, side, kind, count);
            }

            if (!hasAny)
                DrawEmptyHandLabel(content);

            var scroll = viewport.gameObject.AddComponent<ScrollRect>();
            scroll.content = content;
            scroll.viewport = viewport;
            scroll.horizontal = true;
            scroll.vertical = false;
            scroll.movementType = ScrollRect.MovementType.Clamped;
            scroll.inertia = true;
            scroll.scrollSensitivity = 24f;
        }

        private void DrawHandPieceButton(RectTransform content, PlayerSide side, PieceKind kind, int count)
        {
            var tile = new GameObject("HandPiece_" + kind).AddComponent<RectTransform>();
            tile.SetParent(content, false);
            tile.sizeDelta = new Vector2(86f, 66f);
            tile.gameObject.AddComponent<LayoutElement>().preferredWidth = 86f;
            var button = tile.gameObject.AddComponent<Button>();
            button.interactable = side == _game.Turn && count > 0;
            button.onClick.AddListener(() =>
            {
                if (side != _game.Turn || count <= 0) return;
                _selectedBoard = null;
                _selectedHand = kind;
                _activeMoves = _game.LegalDrops(kind, _game.Mode == GameMode.Merge);
                _gameStatus = "持ち駒の" + PieceLabel(kind) + "を選択中。打てる場所: " + _activeMoves.Count;
                ShowGame();
            });

            var accent = side == PlayerSide.Sente ? ShogiBeyondTheme.CyberCyan : ShogiBeyondTheme.CyberPink;
            if (side != _game.Turn)
                accent = WithAlpha(accent, 0.72f);
            if (_selectedHand.HasValue && _selectedHand.Value == kind && side == _game.Turn)
                UiBlock(tile, Vector2.zero, new Vector2(82f, 64f), WithAlpha(ShogiBeyondTheme.Sun, 0.18f), 10);

            var shapeObject = new GameObject("PieceShape", typeof(RectTransform), typeof(CanvasRenderer));
            shapeObject.transform.SetParent(tile, false);
            var shape = shapeObject.AddComponent<ShogiHandPieceGraphic>();
            shape.color = accent;
            shape.BodyColor = WithAlpha(ShogiBeyondTheme.CyberBlack, 0.96f);
            shape.EdgeColor = accent;
            var shapeRt = shape.GetComponent<RectTransform>();
            shapeRt.anchorMin = shapeRt.anchorMax = new Vector2(0.5f, 0.5f);
            shapeRt.sizeDelta = new Vector2(56f, 60f);
            shapeRt.anchoredPosition = new Vector2(-8f, 0f);

            var text = Text(tile, PieceLabel(kind), 24, new Vector2(0.42f, 0.5f), new Vector2(46f, 54f), accent);
            text.fontStyle = FontStyle.Bold;
            text.raycastTarget = false;
            var outline = text.gameObject.AddComponent<Outline>();
            outline.effectColor = WithAlpha(accent, 0.55f);
            outline.effectDistance = new Vector2(1f, -1f);

            if (count > 1)
            {
                var countText = Text(tile, "\u00d7" + count, 21, new Vector2(0.79f, 0.28f), new Vector2(40f, 28f), ShogiBeyondTheme.RetroCream);
                countText.fontStyle = FontStyle.Bold;
                countText.raycastTarget = false;
            }
        }

        private void DrawEmptyHandLabel(RectTransform content)
        {
            var holder = new GameObject("EmptyHand").AddComponent<RectTransform>();
            holder.SetParent(content, false);
            holder.sizeDelta = new Vector2(210f, 64f);
            holder.gameObject.AddComponent<LayoutElement>().preferredWidth = 210f;
            var text = Text(holder, "持ち駒なし", 22, new Vector2(0.5f, 0.5f), new Vector2(200f, 56f), WithAlpha(Color.white, 0.5f));
            text.raycastTarget = false;
        }

        private void ShowPromotionChoice(MoveOption move)
        {
            ShowGame();
            var root = _canvas.transform.childCount > 0 ? _canvas.transform.GetChild(_canvas.transform.childCount - 1) as RectTransform : null;
            if (root == null)
                return;
            var useNeonPromotionModal = true;
            if (useNeonPromotionModal)
            {
                DrawPromotionChoiceModal(root, move);
                return;
            }

            var overlay = new GameObject("PromotionChoiceOverlay").AddComponent<RectTransform>();
            overlay.SetParent(root, false);
            overlay.anchorMin = Vector2.zero;
            overlay.anchorMax = Vector2.one;
            overlay.offsetMin = Vector2.zero;
            overlay.offsetMax = Vector2.zero;
            var blocker = overlay.gameObject.AddComponent<Image>();
            blocker.color = WithAlpha(ShogiBeyondTheme.CyberBlack, 0.56f);

            CyberPanel(overlay, "PromotionChoicePanel", new Vector2(0.5f, 0.52f), new Vector2(760f, 360f));
            Text(overlay, "成りますか？", 44, new Vector2(0.5f, 0.58f), new Vector2(690f, 70f), ShogiBeyondTheme.RetroCream).fontStyle = FontStyle.Bold;
            Text(overlay, PieceLabel(_game.Board[move.From.X, move.From.Y]?.Kind ?? PieceKind.Pawn) + " を成ることができます", 26, new Vector2(0.5f, 0.525f), new Vector2(690f, 58f), WithAlpha(Color.white, 0.78f));
            CyberButton(overlay, "成る", new Vector2(0.36f, 0.45f), new Vector2(260f, 78f), ShogiBeyondTheme.CyberCyan, () =>
            {
                StartCoroutine(SupabaseSubmitMove(move, true));
            });
            CyberButton(overlay, "成らない", new Vector2(0.64f, 0.45f), new Vector2(260f, 78f), ShogiBeyondTheme.CyberViolet, () =>
            {
                StartCoroutine(SupabaseSubmitMove(move, false));
            });
        }

        private void DrawPromotionChoiceModal(RectTransform root, MoveOption move)
        {
            var overlay = new GameObject("PromotionChoiceOverlay").AddComponent<RectTransform>();
            overlay.SetParent(root, false);
            overlay.anchorMin = Vector2.zero;
            overlay.anchorMax = Vector2.one;
            overlay.offsetMin = Vector2.zero;
            overlay.offsetMax = Vector2.zero;
            overlay.gameObject.AddComponent<Image>().color = WithAlpha(ShogiBeyondTheme.CyberBlack, 0.62f);

            var panelSize = new Vector2(760f, 430f);
            var panel = new GameObject("PromotionChoicePanel").AddComponent<RectTransform>();
            panel.SetParent(overlay, false);
            panel.anchorMin = panel.anchorMax = new Vector2(0.5f, 0.52f);
            panel.sizeDelta = panelSize;
            panel.anchoredPosition = Vector2.zero;

            UiBlock(panel, new Vector2(12f, -12f), panelSize + new Vector2(14f, 14f), WithAlpha(ShogiBeyondTheme.CyberViolet, 0.22f), 22);
            UiBlock(panel, Vector2.zero, panelSize, WithAlpha(ShogiBeyondTheme.CyberCyan, 0.9f), 20);
            UiBlock(panel, Vector2.zero, panelSize - new Vector2(7f, 7f), WithAlpha(ShogiBeyondTheme.CyberBlack, 0.98f), 18);
            UiBlock(panel, new Vector2(-250f, 166f), new Vector2(72f, 7f), ShogiBeyondTheme.CyberPink, 4);
            UiBlock(panel, new Vector2(-170f, 166f), new Vector2(38f, 7f), ShogiBeyondTheme.Mint, 4);
            UiBlock(panel, new Vector2(-100f, 166f), new Vector2(92f, 7f), ShogiBeyondTheme.RetroCream, 4);

            var title = Text(panel, "PROMOTION", 42, new Vector2(0.5f, 0.66f), new Vector2(680f, 70f), ShogiBeyondTheme.RetroCream);
            title.fontStyle = FontStyle.Bold;
            var pieceName = PieceLabel(_game.Board[move.From.X, move.From.Y]?.Kind ?? PieceKind.Pawn);
            Text(panel, pieceName + " can promote.", 25, new Vector2(0.5f, 0.52f), new Vector2(650f, 56f), WithAlpha(Color.white, 0.78f));

            CyberButton(panel, "PROMOTE", new Vector2(0.34f, 0.27f), new Vector2(250f, 82f), ShogiBeyondTheme.CyberCyan, () =>
            {
                StartCoroutine(SupabaseSubmitMove(move, true));
            });
            CyberButton(panel, "KEEP", new Vector2(0.66f, 0.27f), new Vector2(250f, 82f), ShogiBeyondTheme.CyberViolet, () =>
            {
                StartCoroutine(SupabaseSubmitMove(move, false));
            });
        }

        private void OnBoardTap(BoardPos pos)
        {
            if (_game.GameOver) return;
            if (_selectedBoard.HasValue && _selectedBoard.Value.Equals(pos))
            {
                StartCoroutine(ClearBoardSelectionWithHighlightFade());
                return;
            }

            var selectedMove = _activeMoves.FirstOrDefault(m => m.To.Equals(pos));
            if (selectedMove != null)
            {
                if (selectedMove.CanPromote && !selectedMove.MustPromote)
                {
                    ShowPromotionChoice(selectedMove);
                    return;
                }

                StartCoroutine(SupabaseSubmitMove(selectedMove, selectedMove.MustPromote));
                return;
            }

            var piece = _game.Board[pos.X, pos.Y];
            if (piece != null && piece.Owner == _game.Turn)
            {
                _selectedHand = null;
                _selectedBoard = pos;
                _activeMoves = _game.LegalMovesFrom(pos);
                _gameStatus = PieceLabel(piece.Kind) + "を選択中。移動候補: " + _activeMoves.Count;
                ShowGame();
                return;
            }

            _selectedBoard = null;
            _selectedHand = null;
            _activeMoves.Clear();
            _gameStatus = piece == null ? "先に自分の駒を選択してください。" : "現在の手番の駒ではありません。";
            ShowGame();
        }

        private IEnumerator ClearBoardSelectionWithHighlightFade()
        {
            _board3DView?.FadeOutHighlights(0.22f);
            _selectedBoard = null;
            _selectedHand = null;
            _activeMoves.Clear();
            _gameStatus = "Selection cleared.";
            yield return new WaitForSeconds(0.22f);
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

        private Button LocalButton(Transform root, string label, Vector2 position, Vector2 size, Color color, Action action)
        {
            var go = new GameObject("Button");
            go.transform.SetParent(root, false);
            var image = go.AddComponent<Image>();
            image.color = color;
            var button = go.AddComponent<Button>();
            button.onClick.AddListener(() => action());
            var rt = go.GetComponent<RectTransform>();
            rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f);
            rt.sizeDelta = size;
            rt.anchoredPosition = position;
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
            AstroBlock(root, anchor + new Vector2(0.008f, -0.005f), size + new Vector2(14, 14), ShogiBeyondTheme.Ink, 0f, 20);
            AstroBlock(root, anchor, size + new Vector2(10, 10), ShogiBeyondTheme.RetroCream, 0f, 20);
            var go = new GameObject("Input");
            go.transform.SetParent(root, false);
            var image = go.AddComponent<Image>();
            image.color = ShogiBeyondTheme.DeepNavy;
            image.sprite = RoundedSprite(18);
            image.type = Image.Type.Sliced;
            var input = go.AddComponent<InputField>();
            var text = Text(go.transform, value, 34, new Vector2(0.5f, 0.5f), new Vector2(size.x - 40, size.y - 20), ShogiBeyondTheme.RetroCream);
            text.alignment = TextAnchor.MiddleLeft;
            input.textComponent = text;
            input.text = value;
            var placeholder = Text(go.transform, "name", 30, new Vector2(0.5f, 0.5f), new Vector2(size.x - 40, size.y - 20), WithAlpha(ShogiBeyondTheme.Mint, 0.55f));
            placeholder.alignment = TextAnchor.MiddleLeft;
            input.placeholder = placeholder;
            var rt = go.GetComponent<RectTransform>();
            rt.anchorMin = rt.anchorMax = anchor;
            rt.sizeDelta = size;
            return input;
        }

        private void Back(RectTransform root)
        {
            AstroButton(root, "BACK", new Vector2(0.16f, 0.055f), new Vector2(260, 64), ShogiBeyondTheme.PanelBlue, ShogiBeyondTheme.RetroCream, ShowMode);
        }

        private void Toast(RectTransform root, string message)
        {
            Text(root, message, 28, new Vector2(0.5f, 0.2f), new Vector2(850, 80), new Color(1f, 0.95f, 0.15f));
        }

        private static Color Lime() => ShogiBeyondTheme.Lime;

        private static string PieceLabel(PieceKind kind)
        {
            switch (kind)
            {
                case PieceKind.King: return "王将";
                case PieceKind.Pawn: return "歩兵";
                case PieceKind.Lance: return "香車";
                case PieceKind.Knight: return "桂馬";
                case PieceKind.Silver: return "銀将";
                case PieceKind.Gold: return "金将";
                case PieceKind.Bishop: return "角行";
                case PieceKind.Rook: return "飛車";
                case PieceKind.ProPawn: return "と金";
                case PieceKind.ProLance: return "成香";
                case PieceKind.ProKnight: return "成桂";
                case PieceKind.ProSilver: return "成銀";
                case PieceKind.Horse: return "龍馬";
                case PieceKind.Dragon: return "龍王";
                case PieceKind.Merged: return "合体";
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

    public static class MiniJson
    {
        public static object Deserialize(string json)
        {
            if (string.IsNullOrEmpty(json)) return null;
            return Parser.Parse(json);
        }

        private sealed class Parser
        {
            private readonly string _json;
            private int _index;

            private Parser(string json)
            {
                _json = json;
            }

            public static object Parse(string json)
            {
                return new Parser(json).ParseValue();
            }

            private object ParseValue()
            {
                SkipWhitespace();
                if (_index >= _json.Length) return null;

                var c = _json[_index];
                if (c == '{') return ParseObject();
                if (c == '[') return ParseArray();
                if (c == '"') return ParseString();
                if (c == '-' || char.IsDigit(c)) return ParseNumber();
                if (Match("true")) return true;
                if (Match("false")) return false;
                if (Match("null")) return null;
                return null;
            }

            private Dictionary<string, object> ParseObject()
            {
                var table = new Dictionary<string, object>();
                _index++;

                while (true)
                {
                    SkipWhitespace();
                    if (_index >= _json.Length) return table;
                    if (_json[_index] == '}')
                    {
                        _index++;
                        return table;
                    }

                    var key = ParseString();
                    SkipWhitespace();
                    if (_index < _json.Length && _json[_index] == ':') _index++;
                    table[key] = ParseValue();

                    SkipWhitespace();
                    if (_index < _json.Length && _json[_index] == ',')
                    {
                        _index++;
                        continue;
                    }
                    if (_index < _json.Length && _json[_index] == '}')
                    {
                        _index++;
                        return table;
                    }
                }
            }

            private List<object> ParseArray()
            {
                var array = new List<object>();
                _index++;

                while (true)
                {
                    SkipWhitespace();
                    if (_index >= _json.Length) return array;
                    if (_json[_index] == ']')
                    {
                        _index++;
                        return array;
                    }

                    array.Add(ParseValue());
                    SkipWhitespace();
                    if (_index < _json.Length && _json[_index] == ',')
                    {
                        _index++;
                        continue;
                    }
                    if (_index < _json.Length && _json[_index] == ']')
                    {
                        _index++;
                        return array;
                    }
                }
            }

            private string ParseString()
            {
                if (_index >= _json.Length || _json[_index] != '"') return "";
                _index++;
                var builder = new System.Text.StringBuilder();

                while (_index < _json.Length)
                {
                    var c = _json[_index++];
                    if (c == '"') break;
                    if (c != '\\')
                    {
                        builder.Append(c);
                        continue;
                    }

                    if (_index >= _json.Length) break;
                    var escaped = _json[_index++];
                    switch (escaped)
                    {
                        case '"': builder.Append('"'); break;
                        case '\\': builder.Append('\\'); break;
                        case '/': builder.Append('/'); break;
                        case 'b': builder.Append('\b'); break;
                        case 'f': builder.Append('\f'); break;
                        case 'n': builder.Append('\n'); break;
                        case 'r': builder.Append('\r'); break;
                        case 't': builder.Append('\t'); break;
                        case 'u':
                            if (_index + 4 <= _json.Length)
                            {
                                var hex = _json.Substring(_index, 4);
                                if (ushort.TryParse(hex, System.Globalization.NumberStyles.HexNumber, null, out var code))
                                    builder.Append((char)code);
                                _index += 4;
                            }
                            break;
                        default:
                            builder.Append(escaped);
                            break;
                    }
                }

                return builder.ToString();
            }

            private object ParseNumber()
            {
                var start = _index;
                if (_json[_index] == '-') _index++;
                while (_index < _json.Length && char.IsDigit(_json[_index])) _index++;
                if (_index < _json.Length && _json[_index] == '.')
                {
                    _index++;
                    while (_index < _json.Length && char.IsDigit(_json[_index])) _index++;
                }
                if (_index < _json.Length && (_json[_index] == 'e' || _json[_index] == 'E'))
                {
                    _index++;
                    if (_index < _json.Length && (_json[_index] == '+' || _json[_index] == '-')) _index++;
                    while (_index < _json.Length && char.IsDigit(_json[_index])) _index++;
                }

                var value = _json.Substring(start, _index - start);
                if (value.IndexOf('.') >= 0 || value.IndexOf('e') >= 0 || value.IndexOf('E') >= 0)
                {
                    if (double.TryParse(value, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var dbl))
                        return dbl;
                    return 0d;
                }

                if (long.TryParse(value, System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out var lng))
                    return lng;
                return 0L;
            }

            private bool Match(string value)
            {
                if (_index + value.Length > _json.Length) return false;
                if (string.Compare(_json, _index, value, 0, value.Length, StringComparison.Ordinal) != 0) return false;
                _index += value.Length;
                return true;
            }

            private void SkipWhitespace()
            {
                while (_index < _json.Length && char.IsWhiteSpace(_json[_index])) _index++;
            }
        }
    }

    public sealed class Board3DInputSurface : MonoBehaviour, IPointerClickHandler
    {
        private Camera _boardCamera;
        private Action<BoardPos> _onBoardTap;

        public void Initialize(Camera boardCamera, Action<BoardPos> onBoardTap)
        {
            _boardCamera = boardCamera;
            _onBoardTap = onBoardTap;
        }

        public void OnPointerClick(PointerEventData eventData)
        {
            if (_boardCamera == null || _onBoardTap == null)
                return;

            var rectTransform = transform as RectTransform;
            if (rectTransform == null)
                return;

            if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(rectTransform, eventData.position, null, out var localPoint))
                return;

            var rect = rectTransform.rect;
            if (rect.width <= 0.0001f || rect.height <= 0.0001f)
                return;

            var viewport = new Vector3(
                Mathf.InverseLerp(rect.xMin, rect.xMax, localPoint.x),
                Mathf.InverseLerp(rect.yMin, rect.yMax, localPoint.y),
                0f);

            var ray = _boardCamera.ViewportPointToRay(viewport);
            if (Mathf.Abs(ray.direction.y) <= 0.0001f)
                return;

            var t = -ray.origin.y / ray.direction.y;
            if (t < 0f)
                return;

            var hit = ray.origin + ray.direction * t;
            var localX = hit.x - 1000f;
            var localZ = hit.z;
            var boardX = Mathf.FloorToInt(localX + 4.5f);
            var boardY = Mathf.FloorToInt(4.5f - localZ);
            if (boardX < 0 || boardX > 8 || boardY < 0 || boardY > 8)
                return;

            _onBoardTap(new BoardPos(boardX, boardY));
        }
    }

    [RequireComponent(typeof(CanvasRenderer))]
    public sealed class ShogiHandPieceGraphic : MaskableGraphic
    {
        public Color BodyColor = new Color(0.01f, 0.04f, 0.08f, 0.98f);
        public Color EdgeColor = Color.cyan;

        protected override void OnPopulateMesh(VertexHelper vh)
        {
            vh.Clear();
            var rect = rectTransform.rect;
            var body = new[]
            {
                new Vector2(rect.xMin + rect.width * 0.17f, rect.yMin + rect.height * 0.08f),
                new Vector2(rect.xMax - rect.width * 0.17f, rect.yMin + rect.height * 0.08f),
                new Vector2(rect.xMax - rect.width * 0.10f, rect.yMax - rect.height * 0.34f),
                new Vector2(rect.center.x, rect.yMax - rect.height * 0.06f),
                new Vector2(rect.xMin + rect.width * 0.10f, rect.yMax - rect.height * 0.34f),
            };

            AddPolygon(vh, body, BodyColor);
            AddLine(vh, body[0], body[1], 3.5f, EdgeColor);
            AddLine(vh, body[1], body[2], 3.5f, EdgeColor);
            AddLine(vh, body[2], body[3], 3.5f, EdgeColor);
            AddLine(vh, body[3], body[4], 3.5f, EdgeColor);
            AddLine(vh, body[4], body[0], 3.5f, EdgeColor);
            AddLine(vh, Vector2.Lerp(body[0], body[1], 0.08f), Vector2.Lerp(body[0], body[1], 0.92f), 2.2f, new Color(EdgeColor.r, EdgeColor.g, EdgeColor.b, 0.5f));
        }

        private static void AddPolygon(VertexHelper vh, Vector2[] points, Color color)
        {
            var start = vh.currentVertCount;
            foreach (var point in points)
                vh.AddVert(point, color, Vector2.zero);

            vh.AddTriangle(start, start + 1, start + 2);
            vh.AddTriangle(start, start + 2, start + 3);
            vh.AddTriangle(start, start + 3, start + 4);
        }

        private static void AddLine(VertexHelper vh, Vector2 a, Vector2 b, float thickness, Color color)
        {
            var direction = (b - a).normalized;
            var normal = new Vector2(-direction.y, direction.x) * (thickness * 0.5f);
            var start = vh.currentVertCount;
            vh.AddVert(a - normal, color, Vector2.zero);
            vh.AddVert(a + normal, color, Vector2.zero);
            vh.AddVert(b + normal, color, Vector2.zero);
            vh.AddVert(b - normal, color, Vector2.zero);
            vh.AddTriangle(start, start + 1, start + 2);
            vh.AddTriangle(start, start + 2, start + 3);
        }
    }

    [Serializable]
    public sealed class SupabaseConfig
    {
        public string projectUrl;
        public string anonPublicKey;
        public string submitOnlineMoveUrl;
    }

    [Serializable]
    public sealed class SupabaseSession
    {
        public string access_token;
        public SupabaseUser user;
    }

    [Serializable]
    public sealed class SupabaseUser
    {
        public string id;
    }
}
