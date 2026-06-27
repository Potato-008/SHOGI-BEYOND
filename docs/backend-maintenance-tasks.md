# Backend Maintenance Tasks

## Supabase room cleanup cron

Production releaseまでに、Supabase `cleanup_orphan_online_rooms()` を Supabase Cron などのサーバー側定期実行に登録する。

目的:

- `CREATE ROOM` やランダムマッチの待機部屋が作りっぱなしにならないようにする
- `rooms` / `matches` が `waiting` / `ready` のまま残り続けるのを防ぐ

既存のcleanup関数:

- `waiting` / `ready` の `rooms` を `expires_at` または `created_at + 30 minutes` で `expired` にする
- `waiting` / `ready` の `matches` を `created_at + 30 minutes` で `expired` にする
- 対応する `matches` がない孤立 `rooms` を `created_at + 5 minutes` で `expired` にする

注意:

- 現状のアプリ起点cleanupだけでは、本番では不十分
- クライアントが起動しない時間帯でも掃除されるよう、サーバー側の定期実行が必要
