# SHOGI BEYOND 既存設計からの補足技術情報 v1

## 1. 本書の位置づけ

本書は、既存ファイルから、`docs/shogi_beyond_ui_design` のUI設計書群に含まれていない技術情報のみを抽出して整理した補足資料である。

UI・画面構成・ビジュアル・操作仕様について競合がある場合は、`docs/shogi_beyond_ui_design` 配下の設計を優先する。

旧Expo / React Native実装を前提とした画面デザイン、配色、コンポーネント構成、画面遷移は移行対象に含めない。Supabase、DB、Realtime、Edge Function、運用処理、Unity実装状況、3D制作フローなど、現行Unityプロジェクトでも利用できる情報を対象とする。

## 2. Supabase接続情報

### 2.1 プロジェクト

```text
Project Ref:
vtracuvgaxxolbdlroxi

Supabase URL:
https://vtracuvgaxxolbdlroxi.supabase.co
```

### 2.2 クライアント用設定

旧実装では次の環境変数名が使用されていた。

```text
EXPO_PUBLIC_SUPABASE_URL
EXPO_PUBLIC_SUPABASE_PUBLISHABLE_KEY
```

Unityでは名称をそのまま流用せず、Unity向け設定クラスまたは外部設定ファイルへ移行する。

推奨例:

```text
SUPABASE_URL
SUPABASE_PUBLISHABLE_KEY
```

### 2.3 認証情報の扱い

- Unityクライアントに `service_role` キーを含めない。
- Unityに配置してよいのは、公開利用を前提としたPublishable KeyまたはAnon Keyのみ。
- 本番用キーはGit管理対象ファイルへ直接記載しない。
- Edge FunctionではSupabaseが提供する以下の環境変数を利用する。

```text
SUPABASE_URL
SUPABASE_ANON_KEY
SUPABASE_SERVICE_ROLE_KEY
```

## 3. 認証・プロフィール

- Supabase Anonymous Authを使用する。
- ユーザーIDはSupabase AuthのUUIDを使用する。
- 表示名は `profiles` テーブルへ保存する。
- Unityから匿名ユーザー作成とプレイヤー名保存を行う実装が存在する。
- プレイヤー名は前後空白を除去し、連続空白を1つに正規化する。
- 最大16文字、1文字未満は保存不可。
- リモート同期失敗時もローカル保存を維持し、内部向けエラーをユーザーへ直接表示しない。

## 4. Supabaseテーブル

既存資料で使用が確認できるテーブル:

```text
profiles
rooms
matches
match_players
moves
match_results
friend_requests
friend_invites
room_invitations
operations_config
operations_announcements
user_bans
```

`friend_requests`、`friend_invites`、`room_invitations` は資料間で名称と用途に差異があるため、現行マイグレーションと実DBを確認して統一する。

## 5. オンライン対局のデータ構造

### 5.1 matches

```text
id
mode
status
current_turn
move_number
initial_state
authoritative_state
winner
result_reason
created_at
updated_at
completed_at
```

### 5.2 authoritative_state

```text
mode
board
hands
turn
moveNumber
status
winner
resultReason
lastMove
positionHistory
```

Unityはサーバーが返した正本状態を読み込み、盤面を再構築する。

資料間でレスポンス名が `authoritative_state` と `state` に分かれているため、現行Edge Functionのレスポンス仕様に合わせて統一する。

### 5.3 match_players

```text
match_id
player_id
seat
joined_at
```

`seat` は `sente` または `gote`。

### 5.4 moves

```text
match_id
move_number
player_id
seat
move_payload
state_after
created_at
```

既存方針では棋譜全体を保存せず、Realtime配信用として最新の受理済み着手のみを保持する。

### 5.5 match_results

```text
match_id
mode
winner
reason
completed_at
```

完了済み対局は詳細棋譜ではなく結果のみ保存する方針。

## 6. ルーム・マッチング

- ルームコードは6文字の英数字。
- ホストとゲストが参加する。
- 参加者は `match_players` に登録する。
- 既存実装では参加者を `gote` として登録する処理が存在する。

ルーム状態:

```text
waiting
ready
started
expired
canceled
```

ランダムマッチの既存方針:

- 対象モードの `waiting` ルームを検索する。
- 最古の待機ルームへ参加する。
- 待機ルームがなければ新規ルームを作成する。
- コストモードでは、待機ルームがない場合に編成画面へ進む実装が存在する。

オンライン用レコード作成や初期対応が確認できるモード:

```text
normal
gacha
cost
merge
```

## 7. サーバー正当性検証

- クライアントは着手候補のみ送信する。
- 正当性検証はEdge Function側で行う。
- 正当な着手のみ `authoritative_state` に反映する。
- 手番外の着手を拒否する。
- stale moveを拒否する。
- クライアント側の盤面を正本として扱わない。

Edge Function:

```text
Function: submit-online-move
Path: supabase/functions/submit-online-move/index.ts
```

資料内で対応範囲の記述が競合しているため、安全側では次の扱いとする。

- normal: 基本的なオンライン着手検証あり。
- gacha: 初期盤面連携と通常駒移動の一部対応あり。完全検証は要確認。
- cost: 初期盤面連携と通常駒移動の一部対応あり。編成固有検証は要確認。
- merge: 通常駒移動と合体打ちの初期対応あり。完全な合体ルール検証は未完成。
- 本番利用前に現行Edge Functionとテストを基準に再確認する。

## 8. Supabase Realtime

Unityは `matches` の更新を購読する。

```text
schema: public
table: matches
event: UPDATE
filter: id=eq.<current_match_id>
```

通知受信後、`matches.authoritative_state` を取得してUnity盤面を同期する。

- Realtime接続失敗時はポーリングへフォールバックする。
- 初期実装では2秒間隔ポーリングが使用されていた。

`matches` を `supabase_realtime` publicationへ追加する必要がある。

```sql
do $$
begin
  alter publication supabase_realtime add table public.matches;
exception
  when duplicate_object then null;
end $$;
```

関連マイグレーション:

```text
supabase/migrations/202606260006_enable_realtime_matches.sql
supabase/migrations/202606260007_allow_match_status_updates.sql
```

RLSでは少なくとも以下を満たす必要がある。

- `rooms`: ホストまたは該当対局参加者が更新可能。
- `matches`: ルームホストまたは該当対局参加者が更新可能。
- 実際の権限は既存マイグレーションを正とし、クライアントへ過剰な更新権限を与えない。

## 9. Supabaseマイグレーション・SQL

```text
supabase/migrations/202606250001_add_match_results.sql
supabase/migrations/202606250002_allow_authenticated_match_setup.sql
supabase/migrations/202606260001_allow_authenticated_profiles.sql
supabase/migrations/202606260002_profiles_columns.sql
supabase/migrations/202606260003_allow_normal_online_mode.sql
supabase/migrations/202606260004_fix_authoritative_state_column.sql
supabase/migrations/202606260005_allow_online_status_values.sql
supabase/migrations/202606260006_enable_realtime_matches.sql
supabase/migrations/202606260007_allow_match_status_updates.sql
```

検証用SQL:

```text
supabase/sql/create_verification_test_match.sql
```

本番適用前に、検証環境と本番環境へ最新マイグレーションが適用済みか確認する。

## 10. Edge Functionデプロイ

```powershell
npx.cmd supabase login
npx.cmd supabase init
npx.cmd supabase link --project-ref vtracuvgaxxolbdlroxi
npx.cmd supabase functions deploy submit-online-move
```

既に初期化済みの場合は `supabase init` を省略する。

## 11. 運用・メンテナンス機能

既存バックエンドで想定されている機能:

- メンテナンスモード
- ユーザーBAN
- 起動時告知
- コスト上限変更
- 駒ごとのコスト変更
- ガチャ出現重み変更

関連テーブル:

```text
operations_config
operations_announcements
user_bans
```

取得失敗時でも通常プレイ可能なケースではプレイを阻害せず、内部エラーやSQL・接続詳細を一般ユーザーへ表示しない。

## 12. 孤立ルーム・期限切れ対局の処理

cleanup関数:

```text
cleanup_orphan_online_rooms()
```

既存条件:

- `waiting` / `ready` の `rooms`: `expires_at` 経過、または `created_at + 30 minutes`。
- `waiting` / `ready` の `matches`: `created_at + 30 minutes`。
- 対応する `matches` がない孤立 `rooms`: `created_at + 5 minutes`。

クライアント起動時cleanupだけでは不十分なため、Supabase Cronなどのサーバー側定期実行へ登録する。

## 13. フレンド・招待機能

既存バックエンド案:

- ユーザーUUID検索
- フレンド申請
- 承認・拒否
- フレンドへのルーム招待
- 招待の参加・辞退
- Realtimeによる申請・招待更新

現行Unity実装には、直接ユーザーIDを使用する最小限の招待処理が存在する。

注意:

- UI設計は `docs/shogi_beyond_ui_design` を優先する。
- raw UUIDを直接操作させる現行UIは暫定扱い。
- フレンド関連テーブルの役割をDB上で統一する。
- チャット、観戦、メッセージ履歴は既存仕様の対象外。

## 14. Unity実装状況

既存資料上で確認できる内容:

### 14.1 基盤

- 任意Sceneから起動できるuGUIランタイムブートストラップ。
- `ShogiBeyondApp` を起点とする。
- プレイヤー名、コストお気に入り、ローカル戦績を `PlayerPrefs` に保存。
- Supabase REST / Edge Function JSONレスポンス解析。
- 匿名認証。
- プロフィール保存。
- ルーム作成。
- ルームコード参加。
- ランダムマッチ。
- Realtime同期。
- Realtime失敗時のポーリング同期。

### 14.2 対局

- 9x9盤。
- 3D盤表示。
- 手番管理。
- 移動可能マス表示。
- 投了。
- 勝敗結果表示。
- 通常将棋初期配置。
- ガチャ初期配置。
- コスト編成。
- 合体の基本動作。
- 成り選択モーダル。
- 強制成り。
- 二歩。
- 打ち歩詰め。
- 自玉王手となる手の除外。
- 王手詰み。
- 千日手による引き分け。
- 捕獲時の成り解除。

実際の完成度はUnityプロジェクト内のコードとPlay Mode確認を基準に判断する。

### 14.3 既知の制限

- CPU思考ロジックは未実装。
- 広告SDKと広告非表示課金は未実装。
- 日本語フォントの本番アセットが未確定。
- コスト編成お気に入りは最大5件仕様に対して初期Unity実装は1件。
- 派生モードのオンラインサーバー検証は完成度に差がある。
- ルーム参加や合体着手は2クライアント確認が必要。
- フレンド招待UXは暫定実装。

## 15. ローカル保存

旧実装では `AsyncStorage`、Unity実装では `PlayerPrefs` が使用されている。

現行Unityで確認されている保存対象:

- プレイヤー名
- コスト編成お気に入り
- ローカル戦績

既存仕様上の保存候補:

- プレイヤープロフィールキャッシュ
- コスト編成お気に入り
- モード別ローカル戦績
- 対局結果の重複記録防止キー

正式リリース前に、`PlayerPrefs` のままでよいデータと、JSONファイル・暗号化保存・Supabase同期へ移すデータを分ける。

## 16. 3D盤・駒アセット

### 16.1 基本方針

- 盤、駒、対局演出、ガチャ演出、合体演出は3D。
- メニュー、ラベル、入力欄、HUD文字、ルームコード、フレンド一覧は2D uGUI。
- 駒は種類ごとに別メッシュを作らず共通ベースモデルを再利用する。
- 駒種はTextMeshPro、テクスチャ、マテリアル差し替えなどで表現する。
- 先手と後手はマテリアル差分で表現する。

### 16.2 Blender生成スクリプト

```text
tools/create_shogi_piece_model.py
```

出力先:

```text
Assets/Models/ShogiPiece/shogi_piece_base.blend
Assets/Models/ShogiPiece/shogi_piece_base.glb
Assets/Models/ShogiPiece/shogi_piece_base.fbx
```

UnityではFBXを優先する。GLBを使う場合はglTF/GLB Importerが必要。

### 16.3 駒形状

- 五角形の平面形状。
- 根元側を広く厚くする。
- 先端側を狭くする。
- 先端に向かって厚みを減らす。
- 先端厚は根元のおよそ半分。
- 上面の発光・象嵌表現は傾斜面に沿わせる。
- 上面と下面の2D輪郭サイズは同じとし、高さ差で楔形を作る。

### 16.4 モバイル向け制約

- Low Poly。
- 共有マテリアル。
- リアルタイムライトを限定。
- Bloomを過剰使用しない。
- 可能な箇所は疑似発光または焼き込み表現。
- Colliderは単純形状にする。

### 16.5 既存生成アセット

```text
Assets/Materials/Board3D/Piece_Sente_Cyan.mat
Assets/Materials/Board3D/Piece_Gote_Pink.mat
Assets/Materials/Board3D/Piece_Body_Black.mat
Assets/Materials/Board3D/Board_DarkNavy.mat
Assets/Materials/Board3D/Board_Grid_Cyan.mat
Assets/Materials/Board3D/Board_Cell_Highlight.mat
```

```text
Assets/Prefabs/Board3D/Piece3D_fu.prefab
Assets/Prefabs/Board3D/Piece3D_kyosha.prefab
Assets/Prefabs/Board3D/Piece3D_keima.prefab
Assets/Prefabs/Board3D/Piece3D_ginsho.prefab
Assets/Prefabs/Board3D/Piece3D_kinsho.prefab
Assets/Prefabs/Board3D/Piece3D_kakugyo.prefab
Assets/Prefabs/Board3D/Piece3D_hisha.prefab
Assets/Prefabs/Board3D/Piece3D_ousho.prefab
Assets/Prefabs/Board3D/Board3D.prefab
Assets/Prefabs/Board3D/Board3D_StandardSetupPreview.prefab
```

生成メニュー:

```text
SHOGI BEYOND > 3D > Create Board And Piece Prefabs
```

## 17. テスト・確認項目

### 17.1 2クライアント確認

Unity Editor単体では同一プロジェクトを2つ開けないため、次のいずれかを使用する。

- Unity Editor + Windows Build
- 2台のPC
- プロジェクト複製フォルダ

確認内容:

1. ホストが待機ルームを作成。
2. ルームコードを取得。
3. ゲストが匿名ログイン。
4. コードで参加。
5. `match_players` に先手・後手の2件が存在。
6. ホストの着手がゲストへ同期。
7. ゲストの着手がホストへ同期。
8. Realtime失敗時にポーリングで同期される。

### 17.2 本番前確認

- 最新SQLマイグレーション適用。
- Realtime publication設定。
- RLS設定。
- Edge Functionデプロイ。
- Cron登録。
- 本番URL・Publishable Key設定。
- service_roleがクライアントへ含まれていないこと。
- 2クライアント対局確認。
- 派生モードごとの正当性検証。
- 日本語フォント導入。
- 内部エラー非表示。
- ログにトークンや認証情報を出力しない。

## 18. 要確認事項

1. `submit-online-move` が完全対応しているモード範囲。
2. Edge Functionレスポンスのキーが `state` か `authoritative_state` か。
3. フレンド関連テーブルの正式名称。
4. 通常対局をオンライン対象にするか、ローカル専用とするか。
5. `moves` を常に最新1件だけ保存する方針を維持するか。
6. Realtime対象を `matches` のみに限定するか。
7. コストモードで待機ルームがない場合の正式フロー。
8. コスト編成お気に入りを1件から5件へ拡張する時期。
9. 旧Expo環境変数とUnity設定ファイルの移行方法。
10. 本番用Publishable Keyの安全な配布方法。

## 19. 秘密情報管理上の注意

- Supabase URLとPublishable Keyはクライアント利用を前提とする情報だが、RLSが不適切であれば不正アクセスにつながる。
- キーを隠すことではなく、RLS・Edge Function・認可設計によって保護する。
- `SUPABASE_SERVICE_ROLE_KEY` はUnity、配布ビルド、Git管理対象ファイルへ含めない。
- 本番値と検証値を分離する。
- スクリーンショット、ログ、CI出力へ認証情報を残さない。
- 秘密値を含む設定ファイルは `.gitignore` の対象にする。
