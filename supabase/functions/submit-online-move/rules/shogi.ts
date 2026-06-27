import {
  type AcceptedMove,
  type Board,
  type BoardPos,
  type Hands,
  type MatchState,
  type MoveValidationResult,
  type Piece,
  type PieceKind,
  type PlayerSide,
  type SubmitMoveRequest,
} from "../types.ts";

const BOARD_SIZE = 9;
const HAND_KINDS: PieceKind[] = ["pawn", "lance", "knight", "silver", "gold", "bishop", "rook"];
const PROMOTABLE = new Set<PieceKind>(["pawn", "lance", "knight", "silver", "bishop", "rook"]);

type Vector = { x: number; y: number; slide: boolean };

export function createInitialNormalState(): MatchState {
  const board = emptyBoard();
  const back: PieceKind[] = ["lance", "knight", "silver", "gold", "king", "gold", "silver", "knight", "lance"];

  for (let x = 0; x < BOARD_SIZE; x++) {
    board[8][x] = piece(back[x], "sente");
    board[6][x] = piece("pawn", "sente");
    board[0][x] = piece(back[8 - x], "gote");
    board[2][x] = piece("pawn", "gote");
  }

  board[7][1] = piece("bishop", "sente");
  board[7][7] = piece("rook", "sente");
  board[1][1] = piece("rook", "gote");
  board[1][7] = piece("bishop", "gote");

  const state: MatchState = {
    mode: "normal",
    board,
    hands: emptyHands(),
    turn: "sente",
    moveNumber: 0,
    status: "started",
    winner: null,
    resultReason: null,
    lastMove: null,
    positionHistory: [],
  };
  state.positionHistory = [positionKey(state)];
  return state;
}

export function validateAndApplyNormalMove(
  currentState: MatchState,
  request: SubmitMoveRequest,
  player: PlayerSide,
  nowIso = new Date().toISOString(),
): MoveValidationResult {
  const state = normalizeState(currentState);

  if (!["normal", "gacha", "cost", "merge"].includes(state.mode)) return fail("Unsupported match mode.");
  if (state.status !== "started" && state.status !== "ready") return fail("Match is not active.");
  if (state.winner) return fail("Match is already completed.");
  if (state.turn !== player) return fail("It is not this player's turn.");
  if (request.clientMoveNumber !== state.moveNumber) return fail("Move is stale.");
  if (!inBoard(request.to)) return fail("Destination is outside the board.");

  const legalMoves = request.dropPiece
    ? legalDrops(state, player, request.dropPiece, true, state.mode === "merge")
    : request.from
      ? legalMovesFrom(state, request.from, player)
      : [];

  const selected = legalMoves.find((move) => samePos(move.from ?? null, request.from ?? null) &&
    samePos(move.to, request.to) &&
    (move.dropPiece ?? null) === (request.dropPiece ?? null));

  if (!selected) return fail("Illegal move.");
  if (request.promote && !selected.canPromote) return fail("This piece cannot promote on that move.");

  const next = cloneState(state);
  const captured = applyMoveUnchecked(next, selected, Boolean(request.promote || selected.mustPromote));
  next.moveNumber += 1;

  if (captured?.kind === "king" || captured?.materials?.includes("king")) {
    next.status = "completed";
    next.winner = player;
    next.resultReason = "king_captured";
  } else {
    next.turn = opponent(player);
    const key = positionKey(next);
    next.positionHistory = [...(next.positionHistory ?? []), key];
    if (next.positionHistory.filter((item) => item === key).length >= 4) {
      next.status = "completed";
      next.winner = null;
      next.resultReason = "repetition";
    } else if (isInCheck(next, next.turn) && allLegalMoves(next, next.turn).length === 0) {
      next.status = "completed";
      next.winner = player;
      next.resultReason = "checkmate";
    } else {
      next.status = "started";
      next.winner = null;
      next.resultReason = null;
    }
  }

  const acceptedMove: AcceptedMove = {
    matchId: request.matchId,
    moveNumber: next.moveNumber,
    player,
    from: selected.from ?? null,
    to: selected.to,
    dropPiece: selected.dropPiece ?? null,
    promote: Boolean(request.promote || selected.mustPromote),
    captured,
    resultingTurn: next.turn,
    status: next.status,
    winner: next.winner ?? null,
    resultReason: next.resultReason ?? null,
    acceptedAt: nowIso,
    isMerge: selected.isMerge ?? false,
  };
  next.lastMove = acceptedMove;

  return { ok: true, state: next, acceptedMove };
}

interface LegalMove {
  from?: BoardPos | null;
  to: BoardPos;
  dropPiece?: PieceKind | null;
  canPromote?: boolean;
  mustPromote?: boolean;
  isMerge?: boolean;
}

function legalMovesFrom(state: MatchState, from: BoardPos, player: PlayerSide): LegalMove[] {
  if (!inBoard(from)) return [];
  const source = getCell(state.board, from);
  if (!source || source.owner !== player) return [];

  return pseudoMovesFrom(state, from, source)
    .filter((move) => !leavesOwnKingInCheck(state, move, player));
}

function legalDrops(state: MatchState, player: PlayerSide, dropPiece: PieceKind, enforcePawnDropMate = true, includeMergeTargets = false): LegalMove[] {
  if (!HAND_KINDS.includes(dropPiece)) return [];
  if ((state.hands[player][dropPiece] ?? 0) <= 0) return [];

  const moves: LegalMove[] = [];
  for (let y = 0; y < BOARD_SIZE; y++) {
    for (let x = 0; x < BOARD_SIZE; x++) {
      const to = { x, y };
      const target = getCell(state.board, to);
      if (!target) {
        if (!canDropPiece(state, player, dropPiece, to)) continue;
        const move = { to, dropPiece };
        if (enforcePawnDropMate && dropPiece === "pawn" && isPawnDropMate(state, player, move)) continue;
        if (!leavesOwnKingInCheck(state, move, player)) moves.push(move);
      } else if (includeMergeTargets && target.owner === player && target.kind !== "merged" && canMerge(target.kind, dropPiece)) {
        const move = { to, dropPiece, isMerge: true };
        if (!leavesOwnKingInCheck(state, move, player)) moves.push(move);
      }
    }
  }
  return moves;
}

function allLegalMoves(state: MatchState, player: PlayerSide, enforcePawnDropMate = true): LegalMove[] {
  const moves: LegalMove[] = [];
  for (let y = 0; y < BOARD_SIZE; y++) {
    for (let x = 0; x < BOARD_SIZE; x++) {
      const pos = { x, y };
      const cell = getCell(state.board, pos);
      if (cell?.owner === player) moves.push(...legalMovesFrom(state, pos, player));
    }
  }
  for (const kind of HAND_KINDS) moves.push(...legalDrops(state, player, kind, enforcePawnDropMate, state.mode === "merge"));
  return moves;
}

function pseudoMovesFrom(state: MatchState, from: BoardPos, source: Piece): LegalMove[] {
  const moves: LegalMove[] = [];
  for (const vector of moveVectors(source)) {
    let to = { x: from.x + vector.x, y: from.y + vector.y };
    while (inBoard(to)) {
      const target = getCell(state.board, to);
      if (!target || target.owner !== source.owner) {
        moves.push({
          from,
          to: { ...to },
          canPromote: canPromote(source.kind, source.owner, from.y, to.y),
          mustPromote: mustPromote(source.kind, source.owner, to.y),
        });
      }
      if (target || !vector.slide) break;
      to = { x: to.x + vector.x, y: to.y + vector.y };
    }
  }
  return moves;
}

function moveVectors(piece: Piece): Vector[] {
  const forward = piece.owner === "sente" ? -1 : 1;
  if (piece.kind === "merged" && piece.materials?.length) {
    const seen = new Set<string>();
    const vectors: Vector[] = [];
    for (const material of piece.materials) {
      for (const vector of moveVectors({ kind: material, owner: piece.owner })) {
        const key = `${vector.x},${vector.y},${vector.slide}`;
        if (!seen.has(key)) {
          seen.add(key);
          vectors.push(vector);
        }
      }
    }
    if (piece.materials.filter((kind) => kind === "pawn").length >= 2) vectors.push({ x: 0, y: forward * 2, slide: false });
    if (piece.materials.includes("pawn") && piece.materials.includes("gold")) vectors.push({ x: 0, y: forward * 2, slide: false });
    return vectors;
  }
  const gold: Vector[] = [
    { x: 0, y: forward, slide: false },
    { x: -1, y: forward, slide: false },
    { x: 1, y: forward, slide: false },
    { x: -1, y: 0, slide: false },
    { x: 1, y: 0, slide: false },
    { x: 0, y: -forward, slide: false },
  ];

  switch (piece.kind) {
    case "king":
      return [
        { x: -1, y: -1, slide: false }, { x: 0, y: -1, slide: false }, { x: 1, y: -1, slide: false },
        { x: -1, y: 0, slide: false }, { x: 1, y: 0, slide: false },
        { x: -1, y: 1, slide: false }, { x: 0, y: 1, slide: false }, { x: 1, y: 1, slide: false },
      ];
    case "gold":
    case "pro_pawn":
    case "pro_lance":
    case "pro_knight":
    case "pro_silver":
      return gold;
    case "silver":
      return [
        { x: 0, y: forward, slide: false },
        { x: -1, y: forward, slide: false },
        { x: 1, y: forward, slide: false },
        { x: -1, y: -forward, slide: false },
        { x: 1, y: -forward, slide: false },
      ];
    case "pawn":
      return [{ x: 0, y: forward, slide: false }];
    case "lance":
      return [{ x: 0, y: forward, slide: true }];
    case "knight":
      return [{ x: -1, y: forward * 2, slide: false }, { x: 1, y: forward * 2, slide: false }];
    case "bishop":
      return [{ x: -1, y: -1, slide: true }, { x: 1, y: -1, slide: true }, { x: -1, y: 1, slide: true }, { x: 1, y: 1, slide: true }];
    case "rook":
      return [{ x: 0, y: -1, slide: true }, { x: 0, y: 1, slide: true }, { x: -1, y: 0, slide: true }, { x: 1, y: 0, slide: true }];
    case "horse":
      return [
        { x: -1, y: -1, slide: true }, { x: 1, y: -1, slide: true }, { x: -1, y: 1, slide: true }, { x: 1, y: 1, slide: true },
        { x: 0, y: -1, slide: false }, { x: 0, y: 1, slide: false }, { x: -1, y: 0, slide: false }, { x: 1, y: 0, slide: false },
      ];
    case "dragon":
      return [
        { x: 0, y: -1, slide: true }, { x: 0, y: 1, slide: true }, { x: -1, y: 0, slide: true }, { x: 1, y: 0, slide: true },
        { x: -1, y: -1, slide: false }, { x: 1, y: -1, slide: false }, { x: -1, y: 1, slide: false }, { x: 1, y: 1, slide: false },
      ];
  }
}

function applyMoveUnchecked(state: MatchState, move: LegalMove, promote: boolean): Piece | null {
  const player = state.turn;

  if (move.dropPiece) {
    state.hands[player][move.dropPiece] = (state.hands[player][move.dropPiece] ?? 0) - 1;
    if (move.isMerge) {
      const base = getCell(state.board, move.to);
      if (!base) throw new Error("merge target does not exist");
      setCell(state.board, move.to, { kind: "merged", owner: player, materials: [base.kind, move.dropPiece] });
    } else {
      setCell(state.board, move.to, piece(move.dropPiece, player));
    }
    return null;
  }

  if (!move.from) throw new Error("move.from is required");
  const moving = getCell(state.board, move.from);
  if (!moving) throw new Error("source piece does not exist");
  const captured = getCell(state.board, move.to);

  setCell(state.board, move.from, null);
  if (captured && captured.kind !== "king") {
    if (captured.kind === "merged" && captured.materials?.length) {
      for (const material of captured.materials) {
        const handKind = demote(material);
        if (handKind !== "king") state.hands[player][handKind] = (state.hands[player][handKind] ?? 0) + 1;
      }
    } else {
      const handKind = demote(captured.kind);
      state.hands[player][handKind] = (state.hands[player][handKind] ?? 0) + 1;
    }
  }

  const moved = promote && PROMOTABLE.has(moving.kind) ? piece(promoteKind(moving.kind), player) : moving;
  setCell(state.board, move.to, moved);
  return captured ? { ...captured } : null;
}

function leavesOwnKingInCheck(state: MatchState, move: LegalMove, player: PlayerSide): boolean {
  const next = cloneState(state);
  applyMoveUnchecked(next, move, false);
  return isInCheck(next, player);
}

function isInCheck(state: MatchState, player: PlayerSide): boolean {
  const king = findKing(state, player);
  if (!king) return true;
  const attacker = opponent(player);
  for (let y = 0; y < BOARD_SIZE; y++) {
    for (let x = 0; x < BOARD_SIZE; x++) {
      const pos = { x, y };
      const cell = getCell(state.board, pos);
      if (cell?.owner !== attacker) continue;
      if (pseudoMovesFrom(state, pos, cell).some((move) => samePos(move.to, king))) return true;
    }
  }
  return false;
}

function isPawnDropMate(state: MatchState, player: PlayerSide, move: LegalMove): boolean {
  const next = cloneState(state);
  applyMoveUnchecked(next, move, false);
  next.turn = opponent(player);
  return isInCheck(next, next.turn) && allLegalMoves(next, next.turn, false).length === 0;
}

function canDropPiece(state: MatchState, player: PlayerSide, kind: PieceKind, to: BoardPos): boolean {
  if (kind === "pawn" && hasUnpromotedPawnOnFile(state, player, to.x)) return false;
  if ((kind === "pawn" || kind === "lance") && isFinalRank(player, to.y)) return false;
  if (kind === "knight" && isFinalTwoRanks(player, to.y)) return false;
  return true;
}

function hasUnpromotedPawnOnFile(state: MatchState, player: PlayerSide, x: number): boolean {
  for (let y = 0; y < BOARD_SIZE; y++) {
    const cell = state.board[y][x];
    if (cell?.owner === player && cell.kind === "pawn") return true;
  }
  return false;
}

function findKing(state: MatchState, player: PlayerSide): BoardPos | null {
  for (let y = 0; y < BOARD_SIZE; y++) {
    for (let x = 0; x < BOARD_SIZE; x++) {
      const cell = state.board[y][x];
      if (cell?.owner === player && (cell.kind === "king" || cell.materials?.includes("king"))) return { x, y };
    }
  }
  return null;
}

function canMerge(boardKind: PieceKind, handKind: PieceKind): boolean {
  const a = demote(boardKind);
  const b = demote(handKind);
  if (a === "king" && (b === "pawn" || b === "gold")) return true;
  if (b === "king" && (a === "pawn" || a === "gold")) return true;
  const key = [a, b].sort().join(":");
  return new Set([
    "pawn:pawn",
    "lance:pawn",
    "knight:pawn",
    "pawn:silver",
    "gold:pawn",
    "knight:lance",
    "lance:silver",
    "knight:silver",
    "bishop:pawn",
    "pawn:rook",
  ]).has(key);
}

function normalizeState(state: MatchState): MatchState {
  if (!state || !isValidBoard(state.board)) {
    const initial = createInitialNormalState();
    return {
      ...initial,
      mode: state?.mode ?? "normal",
      turn: state?.turn ?? initial.turn,
      moveNumber: state?.moveNumber ?? initial.moveNumber,
      status: state?.status ?? initial.status,
      winner: state?.winner ?? null,
      resultReason: state?.resultReason ?? null,
      lastMove: state?.lastMove ?? null,
    };
  }

  const normalized = cloneState(state);
  normalized.mode ??= "normal";
  normalized.turn ??= "sente";
  normalized.moveNumber ??= 0;
  normalized.status ??= "started";
  normalized.hands ??= emptyHands();
  normalized.hands.sente = { ...emptyHands().sente, ...(normalized.hands.sente ?? {}) };
  normalized.hands.gote = { ...emptyHands().gote, ...(normalized.hands.gote ?? {}) };
  normalized.positionHistory ??= [positionKey(normalized)];
  return normalized;
}

function isValidBoard(board: unknown): board is Board {
  return Array.isArray(board) &&
    board.length === BOARD_SIZE &&
    board.every((row) => Array.isArray(row) && row.length === BOARD_SIZE);
}

function emptyBoard(): Board {
  return Array.from({ length: BOARD_SIZE }, () => Array.from({ length: BOARD_SIZE }, () => null));
}

function emptyHands(): Hands {
  const hand = () => Object.fromEntries(HAND_KINDS.map((kind) => [kind, 0])) as Partial<Record<PieceKind, number>>;
  return { sente: hand(), gote: hand() };
}

function cloneState(state: MatchState): MatchState {
  return JSON.parse(JSON.stringify(state)) as MatchState;
}

function getCell(board: Board, pos: BoardPos): Piece | null {
  return board[pos.y]?.[pos.x] ?? null;
}

function setCell(board: Board, pos: BoardPos, value: Piece | null): void {
  board[pos.y][pos.x] = value;
}

function piece(kind: PieceKind, owner: PlayerSide): Piece {
  return { kind, owner };
}

function inBoard(pos: BoardPos): boolean {
  return Number.isInteger(pos.x) && Number.isInteger(pos.y) && pos.x >= 0 && pos.x < BOARD_SIZE && pos.y >= 0 && pos.y < BOARD_SIZE;
}

function samePos(a: BoardPos | null, b: BoardPos | null): boolean {
  if (!a || !b) return a === b;
  return a.x === b.x && a.y === b.y;
}

function opponent(player: PlayerSide): PlayerSide {
  return player === "sente" ? "gote" : "sente";
}

function canPromote(kind: PieceKind, owner: PlayerSide, fromY: number, toY: number): boolean {
  return PROMOTABLE.has(kind) && (inPromotionZone(owner, fromY) || inPromotionZone(owner, toY));
}

function mustPromote(kind: PieceKind, owner: PlayerSide, toY: number): boolean {
  return ((kind === "pawn" || kind === "lance") && isFinalRank(owner, toY)) ||
    (kind === "knight" && isFinalTwoRanks(owner, toY));
}

function inPromotionZone(owner: PlayerSide, y: number): boolean {
  return owner === "sente" ? y <= 2 : y >= 6;
}

function isFinalRank(owner: PlayerSide, y: number): boolean {
  return owner === "sente" ? y === 0 : y === 8;
}

function isFinalTwoRanks(owner: PlayerSide, y: number): boolean {
  return owner === "sente" ? y <= 1 : y >= 7;
}

function promoteKind(kind: PieceKind): PieceKind {
  switch (kind) {
    case "pawn":
      return "pro_pawn";
    case "lance":
      return "pro_lance";
    case "knight":
      return "pro_knight";
    case "silver":
      return "pro_silver";
    case "bishop":
      return "horse";
    case "rook":
      return "dragon";
    default:
      return kind;
  }
}

function demote(kind: PieceKind): PieceKind {
  switch (kind) {
    case "pro_pawn":
      return "pawn";
    case "pro_lance":
      return "lance";
    case "pro_knight":
      return "knight";
    case "pro_silver":
      return "silver";
    case "horse":
      return "bishop";
    case "dragon":
      return "rook";
    default:
      return kind;
  }
}

function positionKey(state: MatchState): string {
  const board = state.board
    .map((row) => row.map((cell) => cell ? `${cell.owner}:${cell.kind}` : ".").join(","))
    .join("/");
  const hands = (["sente", "gote"] as PlayerSide[])
    .map((side) => `${side}:${HAND_KINDS.map((kind) => `${kind}${state.hands[side][kind] ?? 0}`).join(",")}`)
    .join("|");
  return `${state.turn}|${board}|${hands}`;
}

function fail(error: string): MoveValidationResult {
  return { ok: false, error };
}
