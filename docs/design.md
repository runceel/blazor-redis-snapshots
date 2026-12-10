# Blazor Redis Snapshots 設計

## 目的と非目的

.NET 10 / Blazor Interactive Server で `DynamicComponent` を使い、異なる構造の複数の編集画面を共通ホストに表示します。安定したコンポーネント名と画面固有 DTO を一緒に Redis に JSON 保存し、選択したスナップショットに応じて画面の種類と値を明示的に復元する汎用サンプルです。顧客名・案件固有情報は扱いません。

コンポーネント、DI サービス、Circuit 自体はシリアライズしません。Blazor 組み込みの Circuit 永続化や .NET 11 の API は使用しません。`Routes` と `HeadOutlet` の両方に `prerender: false` を指定します。

## ソリューション構成

```text
BlazorRedisSnapshots/
  BlazorRedisSnapshots.slnx
  BlazorRedisSnapshots.AppHost/        C# のプロジェクト形式 AppHost
  BlazorRedisSnapshots.Web/            Blazor の画面、DTO、Redis 保存処理
  BlazorRedisSnapshots.ServiceDefaults/ OpenTelemetry、ヘルスチェック
  BlazorRedisSnapshots.Tests/          DTO と実 Redis のテスト
  .agents/skills/                      公式 Aspire skill の固定版
  docs/design.md
```

全プロジェクトを `.slnx` に登録し、ルートの `global.json` で .NET 10 SDK を選択します。

## 画面と遷移

```text
共通ホスト / で画面種類を選択
  → DynamicComponent: 作業リスト / メモカード
  → 保存名を入力して保存（componentName + schemaVersion + state DTO → JSON → Redis）
  → 復元専用画面 /restore
  → Redis 内の保存名・保存日時・期限から選択
  → /?snapshot=<ID>
  → Redis から再読込・検証
  → allowlist で componentName → Type と対応 DTO を解決
  → DynamicComponent の Type / Parameters / @key を切替え、保存時の画面と値を再構成
```

保存は現在の画面を上書きせず、新しい ID のスナップショットを追加します。新規の空画面に戻す操作も分離します。画面を離れたときの未保存の編集内容は保持しません。

## 保存する状態

| 安定した画面名 | 保存する固有 DTO |
|---|---|
| `workpad` | タイトル、複数行メモ、優先度、任意の期限日、追加・削除可能なチェックリスト（行 ID、テキスト、完了フラグ） |
| `note-card` | 見出し、本文、色テーマ、ピン留めフラグ |

JSON envelope は `{ componentName, schemaVersion, state, id, name, savedAt, expiresAt }` の形とします。`state` は画面ごとに異なる DTO で、プロパティ集合も異なります。既知の画面名と DTO / コンポーネント Type の対応を、小さなコード内レジストリで固定します。Redis の任意の CLR 型名・assembly 名を `Type.GetType` へ渡すことはしません。

共通ホストが保持する画面 DTO を source of truth とし、型付き Parameter で子へ渡します。子は Parameter を直接変更せず、新しい DTO を型付き `EventCallback` で親へ返します。親は現在の DTO と DynamicComponent の Parameters を同時に置き換えるため、capture は常に最新値を読みます。復元時は検証済み DTO から新しい Parameters を作成し、`@key` も変えて子インスタンスを確実に置換します。

### 親子コンポーネントの分割

```text
Home（現在の EditorSession と画面 DTO を所有）
  └ DynamicComponent
      ├ WorkpadForm
      │   ├ WorkpadDetails（タイトル・メモ・優先度・期限）
      │   └ ChecklistEditor（行の追加・削除・編集・完了）
      │      → 親 WorkpadForm で完了件数を再計算
      └ NoteCardForm
          ├ NoteContentEditor（見出し・本文）
          └ NoteSettingsEditor（色・ピン留め）
```

`coordinate-components` と `author-component` skill を参照し、同じ Interactive Server render tree の通常の親子連携だけを使います。状態は下向き、通知は上向きです。子の初期化だけに状態をコピーする実装、共有 mutable Singleton、不要な CascadingValue、再描画のためのページ reload は使いません。コンポーネント tree の実体は Redis に保存せず、画面識別子と親 DTO から、DynamicComponent と通常の子 render によって tree を再構成します。

復元時は JSON、既知の画面名、スキーマ版、画面名と固有 DTO 構造の対応、ID と Redis キーの一致、必須値、長さ、行数、行 ID の重複を検証します。未知の画面名・別画面の state・不明な版はエラーです。検証が全て成功するまで編集中モデルを置き換えません。

## Redis の設計と障害時の振る舞い

| 項目 | 方針 |
|---|---|
| 本文キー | `blazor-redis-snapshots:v1:<ID>`、JSON、TTL 30 分 |
| 一覧キー | `blazor-redis-snapshots:v1:index`、Sorted Set、ID と失効時刻 |
| 一覧のメタデータ | 画面種類・保存名・日時を JSON 本文から取得し、二重管理を避ける |
| 一覧取得 | `KEYS` 全走査なし。索引から最大 50 件を取得 |
| 保存・削除 | Lua で本文と索引をまとめて更新。保存ごとに UUID を発行し、同名でも別スナップショット |
| 上限 | 50 件。超過時は古いスナップショットを本文ごと削除 |
| 期限切れ | 本文 TTL と失効日時を確認。索引の失効項目・本文のない項目を掃除 |
| 選択後の消失 | 復元時に再読込。期限切れ・削除済みを表示し、復元成功を表示しない |
| 不正データ | 明示的なエラー。部分復元しない。不正一覧があれば一覧取得全体を失敗として表示 |
| 接続失敗 | ログと画面で通知。タイムアウト時の保存・削除結果は不明な可能性を伝え、再試行前の一覧確認を促す |

単一の Redis インスタンス用のサンプルです。Redis Cluster 向けの複数キー配置設計は対象外です。保存の再試行を自動化しないため、不明な保存結果の再試行は別 ID の追加となる場合があります。

## Aspire・WSLC・skill

AppHost で Redis と Web を同時に管理します。`WithReference(cache)` で接続情報を注入し、`WaitFor(cache)` で Redis の準備を待ちます。接続情報はコードや Git に固定保存しません。

既存の `ASPIRE_CONTAINER_RUNTIME=wslc` を尊重し、他のランタイムへの切替、グローバル構成の変更、既存 daemon の停止は行いません。コンテナー起動・接続・ネットワークに問題があれば直ちに報告する方針です。

`aspire agent init` を project scope で実行済みです。Aspire 17 CLI は `.github/copilot/settings.json` に公式 plugin の参照を登録する方式です。加えて、ユーザー要望に合わせ公式 `microsoft/aspire-skills` の固定版を `.agents/skills` に配置し、AppHost の authoring と lifecycle の手順を参照します。ローカルコピーは CLI 生成物ではなく固定した公式ソースのコピーであることを README に明記します。

## 検証と公開

`DynamicComponent` と 2 種類の画面、名前付き envelope、allowlist を実装しています。ソリューションのビルドと、DTO・レジストリ・不正 JSON・未知の型名・schema 不一致・別画面 state の拒否を含む単体テスト 8 件、実 Redis テスト 1 件の計 9 件が成功しました。実 Redis テストでは、異なる 2 種類の往復、一覧、削除、本文 TTL の実失効と古い索引の掃除、不正 JSON、最大 50 件、失効日時の再確認を検証しています。

正確な AppHost の `start` / `wait` / `describe` で Redis と Web の Healthy を確認しています。`ASPIRE_CONTAINER_RUNTIME=wslc` と、`wslc list` に表示されるコンテナー ID と Aspire の Redis ID の一致も確認しました。ブラウザーでは両種類それぞれの子コンポーネントの全フィールドと行の「保存→変更→復元」、親の完了件数の更新、一覧から異種画面を 4 回交互に選ぶ復元、新規空状態への置換、削除済みキャッシュの復元拒否、初期 HTTP HTML に編集画面・画面タイトルが prerender されないことを確認しています。自身が起動した Redis だけを計画的に停止する接続障害テストでは、エラー表示と保存成功を誤表示しないことも確認しました。

README の起動停止・操作・制約を実装に合わせ、意味のある区切りでコミットし、承認された `runceel` の新規 public repository の `main` へ公開する方針です。公開対象はソースコードで、ローカル接続文字列、証明書、ログ、キャッシュは含めません。

認証・利用者別分離・永続バックアップ・本番運用の可用性設計は非目的です。単一ユーザーのローカルデモ専用であり、公開サンプルコードをそのままインターネットに公開する構成ではありません。
