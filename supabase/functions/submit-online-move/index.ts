import { createClient } from "https://esm.sh/@supabase/supabase-js@2";
import { createInitialNormalState, validateAndApplyNormalMove } from "./rules/shogi.ts";
import type { MatchPlayerRow, MatchState, PlayerSide, SubmitMoveRequest } from "./types.ts";

const corsHeaders = {
  "Access-Control-Allow-Origin": "*",
  "Access-Control-Allow-Headers": "authorization, x-client-info, apikey, content-type",
  "Access-Control-Allow-Methods": "POST, OPTIONS",
};

Deno.serve(async (request) => {
  if (request.method === "OPTIONS") return new Response("ok", { headers: corsHeaders });
  if (request.method !== "POST") return json({ error: "Method not allowed" }, 405);

  try {
    const supabaseUrl = requiredEnv("SUPABASE_URL");
    const anonKey = requiredEnv("SUPABASE_ANON_KEY");
    const serviceRoleKey = requiredEnv("SUPABASE_SERVICE_ROLE_KEY");
    const authHeader = request.headers.get("Authorization") ?? "";

    if (!authHeader.startsWith("Bearer ")) return json({ error: "Missing Authorization bearer token" }, 401);

    const userClient = createClient(supabaseUrl, anonKey, {
      global: { headers: { Authorization: authHeader } },
    });
    const adminClient = createClient(supabaseUrl, serviceRoleKey);

    const { data: userData, error: userError } = await userClient.auth.getUser();
    if (userError || !userData.user) return json({ error: "Unauthorized" }, 401);

    const payload = await request.json() as SubmitMoveRequest;
    const payloadError = validatePayload(payload);
    if (payloadError) return json({ error: payloadError }, 400);

    const { data: match, error: matchError } = await adminClient
      .from("matches")
      .select("id, mode, status, authoritative_state")
      .eq("id", payload.matchId)
      .maybeSingle();

    if (matchError) return json({ error: "Failed to load match", details: matchError.message }, 500);
    if (!match) return json({ error: "Match not found" }, 404);

    const { data: playerRow, error: playerError } = await adminClient
      .from("match_players")
      .select("match_id, player_id, seat")
      .eq("match_id", payload.matchId)
      .eq("player_id", userData.user.id)
      .maybeSingle();

    if (playerError) return json({ error: "Failed to load match player", details: playerError.message }, 500);
    if (!playerRow) return json({ error: "This user is not a player in the match" }, 403);
    const player = playerRow as MatchPlayerRow;
    if (player.seat !== "sente" && player.seat !== "gote") return json({ error: "Invalid player seat" }, 500);

    const currentState = normalizeMatchState(match.authoritative_state as MatchState | null, match.mode, match.status);
    const result = validateAndApplyNormalMove(currentState, payload, player.seat as PlayerSide);
    if (!result.ok || !result.state || !result.acceptedMove) return json({ error: result.error ?? "Illegal move" }, 409);

    const { error: updateError } = await adminClient
      .from("matches")
      .update({
        authoritative_state: result.state,
        current_turn: result.state.turn,
        move_number: result.state.moveNumber,
        status: result.state.status,
        winner: result.state.winner,
        result_reason: result.state.resultReason,
        completed_at: result.state.status === "completed" ? result.acceptedMove.acceptedAt : null,
        updated_at: new Date().toISOString(),
      })
      .eq("id", payload.matchId);

    if (updateError) return json({ error: "Failed to update match", details: updateError.message }, 500);

    await adminClient.from("moves").delete().eq("match_id", payload.matchId);

    const { error: moveError } = await adminClient
      .from("moves")
      .insert({
        match_id: payload.matchId,
        move_number: result.acceptedMove.moveNumber,
        player_id: userData.user.id,
        seat: player.seat,
        move_payload: result.acceptedMove,
        state_after: result.state,
        created_at: result.acceptedMove.acceptedAt,
      });

    if (moveError) {
      return json({
        error: "Move accepted, but failed to write move fan-out row",
        details: moveError.message,
        state: result.state,
        acceptedMove: result.acceptedMove,
      }, 207);
    }

    if (result.state.status === "completed") {
      await adminClient.from("match_results").insert({
        match_id: payload.matchId,
        mode: result.state.mode,
        winner: result.state.winner,
        reason: result.state.resultReason,
        completed_at: result.acceptedMove.acceptedAt,
      });
    }

    return json({ state: result.state, acceptedMove: result.acceptedMove });
  } catch (error) {
    return json({ error: "Unexpected server error", details: error instanceof Error ? error.message : String(error) }, 500);
  }
});

function normalizeMatchState(state: MatchState | null, mode?: string, status?: string): MatchState {
  if (state) return state;
  const initial = createInitialNormalState();
  initial.mode = mode === "normal" ? "normal" : initial.mode;
  initial.status = status === "ready" || status === "started" ? "started" : initial.status;
  return initial;
}

function validatePayload(payload: SubmitMoveRequest): string | null {
  if (!payload || typeof payload !== "object") return "Request body must be a JSON object";
  if (!payload.matchId || typeof payload.matchId !== "string") return "matchId is required";
  if (!Number.isInteger(payload.clientMoveNumber) || payload.clientMoveNumber < 0) return "clientMoveNumber must be a non-negative integer";
  if (!payload.to || !Number.isInteger(payload.to.x) || !Number.isInteger(payload.to.y)) return "to must contain integer x and y";
  if (payload.from && (!Number.isInteger(payload.from.x) || !Number.isInteger(payload.from.y))) return "from must contain integer x and y";
  if (!payload.from && !payload.dropPiece) return "Either from or dropPiece is required";
  if (payload.from && payload.dropPiece) return "from and dropPiece cannot both be set";
  return null;
}

function requiredEnv(name: string): string {
  const value = Deno.env.get(name);
  if (!value) throw new Error(`Missing ${name}`);
  return value;
}

function json(body: unknown, status = 200): Response {
  return new Response(JSON.stringify(body), {
    status,
    headers: {
      ...corsHeaders,
      "Content-Type": "application/json",
    },
  });
}
