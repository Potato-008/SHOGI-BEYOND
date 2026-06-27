# Supabase Realtime 設定メモ

## 追加したこと

Unity側で、Supabase Realtime の WebSocket に直接接続する処理を追加しました。

対象は `matches` テーブルの `UPDATE` です。

購読条件は、現在の対局IDだけです。

```text
table: public.matches
event: UPDATE
filter: id=eq.<現在の match_id>
```

通知を受け取ると、`matches.authoritative_state` を読み、Unityの盤面をサーバー状態に同期します。

## Supabase 側で必要なSQL

Realtimeで `matches` の変更通知を受け取るには、Supabase側で `matches` テーブルを `supabase_realtime` publication に追加する必要があります。

追加したマイグレーション:

```text
supabase/migrations/202606260006_enable_realtime_matches.sql
supabase/migrations/202606260007_allow_match_status_updates.sql
```

Supabase SQL Editor で手動実行する場合は、下記です。

```sql
do $$
begin
  alter publication supabase_realtime add table public.matches;
exception
  when duplicate_object then null;
end $$;
```

待機部屋の `waiting` から `started` への更新には、`rooms` と `matches` の update 権限も必要です。

```sql
do $$
begin
  if not exists (
    select 1 from pg_policies
    where schemaname = 'public'
      and tablename = 'rooms'
      and policyname = 'rooms_update_host_or_player'
  ) then
    create policy rooms_update_host_or_player
      on public.rooms
      for update
      to authenticated
      using (
        host_player_id = auth.uid()
        or exists (
          select 1
          from public.matches
          join public.match_players
            on match_players.match_id = matches.id
          where matches.room_id = rooms.id
            and match_players.player_id = auth.uid()
        )
      )
      with check (
        host_player_id = auth.uid()
        or exists (
          select 1
          from public.matches
          join public.match_players
            on match_players.match_id = matches.id
          where matches.room_id = rooms.id
            and match_players.player_id = auth.uid()
        )
      );
  end if;
end $$;

do $$
begin
  if not exists (
    select 1 from pg_policies
    where schemaname = 'public'
      and tablename = 'matches'
      and policyname = 'matches_update_host_or_player'
  ) then
    create policy matches_update_host_or_player
      on public.matches
      for update
      to authenticated
      using (
        exists (
          select 1
          from public.rooms
          where rooms.id = matches.room_id
            and rooms.host_player_id = auth.uid()
        )
        or exists (
          select 1
          from public.match_players
          where match_players.match_id = matches.id
            and match_players.player_id = auth.uid()
        )
      )
      with check (
        exists (
          select 1
          from public.rooms
          where rooms.id = matches.room_id
            and rooms.host_player_id = auth.uid()
        )
        or exists (
          select 1
          from public.match_players
          where match_players.match_id = matches.id
            and match_players.player_id = auth.uid()
        )
      );
  end if;
end $$;
```

## Unityで確認すること

1. Unityでスクリプトのコンパイル完了を待ちます。
2. Mode画面かOnline画面に下記が表示されることを確認します。

```text
Unity Supabase build 2026-06-26-07
```

3. `Normal Shogi` を押します。
4. すぐ対局画面には入らず、`WAITING ROOM` 画面が表示されます。
5. 画面中央にルームコードが表示されます。
6. 2クライアント目でそのルームコードを入力して参加すると、ホスト側も自動で対局画面へ進みます。
7. もし `Realtime failed. Polling fallback` と表示された場合、WebSocket接続に失敗しています。その場合でも保険としてポーリング同期に戻ります。

## 注意

Realtimeの本番確認は2クライアントが必要です。

1クライアントだけでも接続表示は確認できますが、相手の着手が即時反映されるかは、後手クライアントを用意して確認してください。
