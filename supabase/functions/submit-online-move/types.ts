export type PlayerSide = "sente" | "gote";

export type PieceKind =
  | "king"
  | "pawn"
  | "lance"
  | "knight"
  | "silver"
  | "gold"
  | "bishop"
  | "rook"
  | "pro_pawn"
  | "pro_lance"
  | "pro_knight"
  | "pro_silver"
  | "horse"
  | "dragon"
  | "merged";

export type MatchMode = "normal" | "gacha" | "cost" | "merge";

export type MatchStatus = "waiting" | "ready" | "started" | "completed" | "expired" | "canceled";

export interface BoardPos {
  x: number;
  y: number;
}

export interface Piece {
  kind: PieceKind;
  owner: PlayerSide;
  materials?: PieceKind[];
}

export type BoardCell = Piece | null;
export type Board = BoardCell[][];

export type Hands = Record<PlayerSide, Partial<Record<PieceKind, number>>>;

export interface MatchState {
  mode: MatchMode;
  board: Board;
  hands: Hands;
  turn: PlayerSide;
  moveNumber: number;
  status: MatchStatus;
  winner?: PlayerSide | null;
  resultReason?: string | null;
  lastMove?: AcceptedMove | null;
  positionHistory?: string[];
}

export interface SubmitMoveRequest {
  matchId: string;
  clientMoveNumber: number;
  from?: BoardPos | null;
  to: BoardPos;
  dropPiece?: PieceKind | null;
  promote?: boolean;
}

export interface AcceptedMove {
  matchId: string;
  moveNumber: number;
  player: PlayerSide;
  from: BoardPos | null;
  to: BoardPos;
  dropPiece: PieceKind | null;
  promote: boolean;
  captured: Piece | null;
  resultingTurn: PlayerSide;
  status: MatchStatus;
  winner?: PlayerSide | null;
  resultReason?: string | null;
  acceptedAt: string;
  isMerge?: boolean;
}

export interface MoveValidationResult {
  ok: boolean;
  error?: string;
  state?: MatchState;
  acceptedMove?: AcceptedMove;
}

export interface MatchPlayerRow {
  match_id: string;
  player_id: string;
  seat: PlayerSide;
}
