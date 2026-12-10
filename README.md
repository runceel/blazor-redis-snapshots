# Blazor Redis Snapshots

.NET 10 / Blazor Interactive Server の **`DynamicComponent` 名 + 画面固有 DTO の明示的な保存・復元**を試す、小さな公開サンプルです。

作業リスト、メモカード、検索→詳細のカタログは、構造も DTO も異なる 3 種類のコンポーネントです。共通ホストで種類を選んで操作し、名前を付けて Redis に保存します。専用の復元画面でスナップショットを選ぶと、対応するコンポーネントと保存時の値・表示段階が再構成されます。

> **単一ユーザーのローカルデモ専用です。** コードを公開するサンプルであり、そのまま公開ホスティングするアプリではありません。認証・利用者別分離・永続バックアップはありません。個人情報や秘密情報を入力しないでください。

## 構成

```text
BlazorRedisSnapshots.slnx
BlazorRedisSnapshots.AppHost/         C# プロジェクト形式の Aspire AppHost
BlazorRedisSnapshots.Web/             Blazor、DynamicComponent、DTO、Redis 保存処理
BlazorRedisSnapshots.ServiceDefaults/ OpenTelemetry、ヘルスチェック
BlazorRedisSnapshots.Tests/           MSTest：DTO/レジストリと実 Redis
docs/design.md                       設計方針
.agents/skills/                      固定した公式 Aspire skill と reference
```

全プロジェクトをルートの `.slnx` に登録しています。AppHost は Redis integration の `AddRedis("cache")` と Web を起動し、`WithReference(cache)` で接続情報を注入、`WaitFor(cache)` で Redis の準備を待ちます。接続文字列をソースに固定保存しません。

## 前提と起動・停止

- .NET 10 SDK。`global.json` は .NET 10 内で feature band のロールフォワードを許可します。
- Aspire CLI 17 以降。本サンプルの Aspire package は 17.0.1 です。
- Aspire が利用できるコンテナーランタイム。Windows の既存 WSLC 環境でも動作確認していますが、WSLC のインストールやセットアップ自体は本リポジトリの対象外です。
- HTTPS 開発証明書をローカル開発環境で信頼済みであること。必要な場合だけ `dotnet dev-certs https --trust` を実行してください。

PowerShell でリポジトリのルートから実行します。

```powershell
dotnet build .\BlazorRedisSnapshots.slnx
aspire start --apphost .\BlazorRedisSnapshots.AppHost\BlazorRedisSnapshots.AppHost.csproj --non-interactive
aspire wait cache --apphost .\BlazorRedisSnapshots.AppHost\BlazorRedisSnapshots.AppHost.csproj --non-interactive
aspire wait web --apphost .\BlazorRedisSnapshots.AppHost\BlazorRedisSnapshots.AppHost.csproj --non-interactive
aspire describe --apphost .\BlazorRedisSnapshots.AppHost\BlazorRedisSnapshots.AppHost.csproj
```

表示された Dashboard または `web` の HTTPS URL を開きます。ポート・Redis のパスワード・接続情報は実行ごとに異なる場合があります。接続情報や Dashboard のログイン URL を Git に保存しないでください。

停止も同じ AppHost を指定します。他の AppHost やコンテナーは停止しません。

```powershell
aspire stop --apphost .\BlazorRedisSnapshots.AppHost\BlazorRedisSnapshots.AppHost.csproj --non-interactive
```

Redis は session lifetime の一時キャッシュで、永続ボリュームは付けていません。停止・再作成後のデータ保持は保証しません。通常の停止に `--force` は不要です。

### WSLC を使う場合

Aspire が既に WSLC を使うよう構成されている環境をそのまま利用します。確認例は `Get-Command wslc` と `$env:ASPIRE_CONTAINER_RUNTIME` です。本サンプルからグローバル構成の書換え、Docker Desktop への切替、daemon の追加起動、WSL 設定変更は行いません。

動作確認では `ASPIRE_CONTAINER_RUNTIME=wslc`、Aspire の Redis コンテナー ID と `wslc list` に表示される ID の一致、および Redis/Web の Healthy を確認しました。WSLC の可用性・バージョン・ネットワーク要件は利用環境に依存します。

CLI の停止完了表示より後にコンテナーの削除が完了する場合があります。終了確認では `aspire ps` に加え、その AppHost が所有していたコンテナー ID の状態を確認してください。削除待ちを理由に他のコンテナーや daemon を停止しないでください。

## 操作

1. **Editor type** で **Workpad checklist** を選び、タイトル・メモ・優先度・期限・チェックリストを編集します。
2. **Snapshot name** を入力して **Save snapshot**。別の状態へ変更し、別名で保存することもできます。同じ保存名でも別 ID のスナップショットです。
3. **Note card** に切り替え、見出し・本文・色・ピン留めを編集し、名前を付けて保存します。種類の切替は未保存の編集内容を破棄します。
4. **Catalog search & detail** ではキーワードとカテゴリを入力し、**Search catalog** で固定の架空ガイドを検索します。**View details** で詳細、**Back to search results** で一覧へ戻ります。検索画面・詳細画面のどちらでも保存できます。
5. **Restore snapshots** を開きます。Redis 内の保存名・画面種類・保存日時・期限が表示されます。
6. **Restore** を押すと、選択した種類の `DynamicComponent` と状態が戻ります。異なる種類を交互に選んで動きを確認できます。
7. **New blank editor** は現在の種類の空の画面を作り直します。**Delete** は保存済みスナップショットを削除します。

画面を離れたときの未保存の状態は保持しません。復元はキャッシュを消費せず、期限内なら繰り返せます。編集しても保存済み JSON は変更されません。

カタログでは、検索実行後に入力だけを変えても表示中の結果は変わりません。「編集中の条件」と「実行した条件」を別々に保存するため、その状態も復元できます。未検索と結果 0 件は別表示です。詳細から戻ると両方の条件・結果・最後に選んだ項目が保持されます。外部 API や DB は使いません。

## 仕組み

主な実装は `BlazorRedisSnapshots.Web\Snapshots` と `Components\Editors`、共通ホストの `Components\Pages\Home.razor` です。

```text
DynamicComponent に型付き画面 DTO と EventCallback を Parameters で渡す
  → 子の編集: 新しい DTO を親へ通知 → 現在の DTO と Parameters を置換
  → 保存時: 最新の画面固有 DTO → JSON の state
  → componentName / schemaVersion / メタデータと一緒に Redis 保存
  → 復元時: envelope と DTO を検証
  → allowlist で componentName → Component Type / 対応 DTO を解決
  → 新しい DTO / Parameters / @key で DynamicComponent と子 tree を再構成
```

保存 JSON の例（メモカード）:

```json
{
  "schemaVersion": 1,
  "id": "0a9c51d7-7400-42e2-8d9f-45a03f83d36a",
  "name": "Idea before editing",
  "savedAt": "2026-12-10T08:00:00+00:00",
  "expiresAt": "2026-12-10T08:30:00+00:00",
  "componentName": "note-card",
  "state": {
    "heading": "An idea",
    "body": "A short note",
    "theme": "Mint",
    "isPinned": true
  }
}
```

`EditorRegistry` の allowlist は `workpad` → `WorkpadForm` / `WorkpadDto`、`note-card` → `NoteCardForm` / `NoteCardDto`、`catalog-browser` → `CatalogBrowserForm` / `CatalogBrowserDto` だけです。任意の CLR 型名・assembly 名を保存して `Type.GetType` でロードする方式ではありません。必須項目の欠落・未知プロパティ・未知の画面名・schema 不一致・別画面の state・不正 JSON を拒否します。

カタログの `state` は次のようになります。`draft` は編集中の条件、`applied` は最後に実行した条件（未検索なら `null`）、`stage` は `search` / `detail`、`selectedItemId` は選択した固定項目の ID です。結果一覧や詳細オブジェクトそのものは保存せず、`Catalog\CatalogData.cs` の固定データと条件からタイトル順に再計算します。不明なカテゴリ・表示段階・項目 ID、保存条件の結果に含まれない選択、選択のない詳細は明示エラーで拒否します。

```json
{
  "draft": { "keyword": "journal", "category": "Reading" },
  "applied": { "keyword": "reading", "category": "Reading" },
  "stage": "detail",
  "selectedItemId": "reading-journal"
}
```

### 分割された画面と状態の所有

`coordinate-components` / `author-component` の方針に沿って、画面を意味のある親子に分割しています。

| 動的な親画面 | 子コンポーネント |
|---|---|
| `WorkpadForm` | `WorkpadDetails`（基本情報）と `ChecklistEditor`（行一覧・追加削除・編集）。親で完了件数も表示 |
| `NoteCardForm` | `NoteContentEditor`（見出し・本文）と `NoteSettingsEditor`（色・ピン留め） |
| `CatalogBrowserForm` | `CatalogSearchPanel`（条件・検索結果）と `CatalogDetailPanel`（選択項目の詳細）。親 DTO の表示段階で切替 |

共通ホストが所有する画面 DTO が唯一の source of truth です。型付き `[Parameter]` で値を渡し、子は record の `with` や新しい行リストを作り、`EventCallback<T>` で更新を親へ返します。親が保持する現在値と Parameters を同時に更新するので、子で編集した直後の capture も古い状態を参照しません。復元時は DTO の差し替えと `@key` により全ての子へ値が反映されます。子の初期化時だけに値をコピーする処理はありません。

子のテキスト入力は標準の `change` 境界で DTO へ反映します。親 Parameter に直接結び付けた `oninput` 通知では、親子の再描画途中に旧値が input へ書き戻され、日本語 IME の未確定範囲が失われて文字が重複するためです。変換中はブラウザーが入力を保持し、フォーカス移動時に確定値を通知します。保存・検索ボタンを直接クリックした場合も、その前の change を処理して最新値を使います。

Redis に component tree 自体を保存するのではなく、**画面識別子 + 親 DTO** から tree を再構成します。全て同じ Interactive Server render tree の親子なので、不要な CascadingValue・状態管理 framework・ユーザー別 mutable Singleton・ページ reload は導入していません。

**コンポーネントや Circuit をシリアライズする実装ではありません。** `DynamicComponent.Instance` やサービス参照を保存せず、DTO の capture/apply だけを行います。Blazor 組み込みの Circuit 永続化や .NET 11 の API は使用していません。`App.razor` の `Routes` と `HeadOutlet` には、両方とも `new InteractiveServerRenderMode(prerender: false)` を指定しています。JavaScript 無効時の静的な編集画面は提供しません。

### Redis の TTL・一覧・整合性

| 項目 | 振る舞い |
|---|---|
| 保存期限 | 保存時から **30 分**。復元で延長しません。UI にも表示します |
| 最大件数 | **50 件**。超過時は古い本文と索引を削除します |
| 本文キー | `blazor-redis-snapshots:v1:<IDをハイフンなしで表記>`、JSON と TTL |
| 一覧キー | `blazor-redis-snapshots:v1:index`、失効時刻を score にした Sorted Set |
| 一覧取得 | `KEYS` 全走査なし。索引から最大 50 件を取得し、名前・種類・日時は実際の本文から読むため二重管理しません |
| 保存・削除 | 単一 Redis 上で Lua により本文と索引をまとめて更新します |
| 古い索引 | 一覧時に失効項目を除去し、本文のない ID も索引から除去します |
| 競合・期限切れ | 復元クリック時に本文と期限を再確認。消失済みならエラーで、誤った復元や成功表示はしません |
| 不正データ | 明示エラーで部分復元しません。一覧に不正本文があれば一覧全体を失敗として表示します。ローカル Redis の管理ツールで該当のサンプルキーを削除して復旧してください |
| 接続失敗 | ログと画面で通知。タイムアウト時の保存・削除結果は不明な可能性があるため、再試行前に一覧確認を促します |

新規保存には UUID を発行します。保存結果が不明なときの再試行は別 ID の保存となる場合があり、冪等な業務トランザクションではありません。Redis はキャッシュなので、eviction・再作成等による消失も通常の「存在しない」ケースとして扱います。単一 Redis インスタンス専用であり、Redis Cluster 向けの複数キー配置設計は含みません。

## テスト

Redis がなくても実行できる DTO・JSON envelope・allowlist のテスト:

```powershell
dotnet test .\BlazorRedisSnapshots.Tests\BlazorRedisSnapshots.Tests.csproj --filter "TestCategory!=Redis&TestCategory!=Browser"
```

実 Redis のテストは、Aspire が起動した**このローカルデモ専用 Redis** の接続文字列を、一時的な環境変数で渡して実行します。実際の値をファイルに保存したりコミットしたりしないでください。TLS 接続の場合は開発証明書を信頼した環境を使ってください。

```powershell
$env:SNAPSHOT_TEST_REDIS = '<Aspire が生成したローカル Redis 接続文字列>'
dotnet test .\BlazorRedisSnapshots.Tests\BlazorRedisSnapshots.Tests.csproj --filter "TestCategory=Redis"
Remove-Item Env:SNAPSHOT_TEST_REDIS
```

テストは論理 DB **15** を使用し、自身が作成したスナップショットを後処理で削除します。UI はデフォルトの DB を使います。DB 15 はこのテスト専用の空の DB とし、本番・共有 Redis に対して実行しないでください。同じ Redis を使うテストの同時実行も避けてください。接続文字列がない場合、このテストは「未実施（Inconclusive）」です。3 種類の DTO（カタログは検索と詳細の両段階）の実往復、一覧、削除、本文 TTL の実失効と古い索引の掃除、不正 JSON 拒否、最大件数、失効日時の再確認を検証します。

ブラウザーの確認手順は上の「操作」のとおりです。検索を保存→別条件で実行→復元、詳細を保存→別項目・別条件へ移動→復元→一覧へ戻る、他の 2 種との交互復元を確認します。初回 HTTP HTML に編集内容が含まれず、接続後に対話操作できることも確認対象です。

IME のブラウザー回帰テストは稼働中のローカルアプリに対して実行します。`SNAPSHOT_TEST_WEB` に実際の URL を指定し、`TestCategory=Browser` で実行してください。Microsoft.Playwright の Chromium をインストールするか、インストール済みの Edge を使う場合は `SNAPSHOT_TEST_BROWSER_CHANNEL=msedge` を指定します。テスト自身の別ブラウザーで `Input.imeSetComposition` を使い、未確定入力・変換・確定・追加入力・途中挿入・Backspace と、その直後の保存復元を検証します。文字列の fill だけではありませんが、Windows IME の候補ウィンドウや OS 固有のキーボード操作の実機確認を代替するものではありません。URL 未指定時は未実施です。

## Aspire の project-local skill

プロジェクトルートで次を実行済みです。

```powershell
aspire agent init --workspace-root . --agents copilot --scope project --skills aspire --mcp=false --non-interactive
```

Aspire 17 CLI は従来の skill ファイルコピーではなく、`.github\copilot\settings.json` に公式 `aspire-skills` plugin の参照を登録します。MCP やユーザーの global 設定は追加していません。

さらにローカルの設計・起動手順を参照できるよう、公式 `microsoft/aspire-skills` の `e529b608336cd41c1b1262aa76d00d9e4ef1bff8` から `aspire` / `aspireify` / `aspire-orchestration` の skill と reference を `.agents\skills` に固定配置しています。これは CLI 生成物ではなく公式ソースのコピーです。出典とライセンスは [.agents/skills/README.md](.agents/skills/README.md) に記載しています。

設計の詳細は [docs/design.md](docs/design.md) を参照してください。
