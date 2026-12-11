# Employee Management — Blazor Redis Snapshots

.NET 10 / Blazor Interactive Server の **画面識別子 + 型付き DTO の保存・復元**を試す公開サンプルです。英語 UI の架空の従業員管理画面を、独立した通常ページと `DynamicComponent` によるページ内復元の両方で表示します。

**単一ユーザーのローカルデモ専用です。** 従業員データはすべて架空です。実際の人事 DB、認証、利用者別分離、給与・権限管理、永続バックアップはありません。Profile と Onboarding は編集用の下書きで、保存しても Directory の固定レコードは更新しません。実在する個人情報や秘密情報を入力しないでください。

## Demo

[![Snapshot demo: restore the saved employee profile inline](docs/assets/snapshot-demo.jpg)](https://github.com/runceel/blazor-redis-snapshots/releases/download/demo-v1/employee-snapshot-demo.mp4)

Save a snapshot, change the page, then restore inline or navigate to the restored page. The video also shows restoring employee search and detail context.

**[Watch the demo (MP4 · 1m 51s · 4.1 MiB)](https://github.com/runceel/blazor-redis-snapshots/releases/download/demo-v1/employee-snapshot-demo.mp4)** — Japanese captions, no audio. Click the thumbnail or link to open the video; playback or download behavior depends on your browser.

The video is hosted as a [GitHub Release asset](https://github.com/runceel/blazor-redis-snapshots/releases/tag/demo-v1), not stored in Git history.

## 画面と 2 種類の復元

| 通常ページ | URL | 保存する状態 |
|---|---|---|
| Employees | `/employees` | 編集中の名前・職種キーワードと部署、最後に実行した条件、選択 ID、検索段階 |
| Employee detail | `/employees/EMP-1002` など | 上記の条件・選択文脈に加えて詳細表示段階 |
| Profile | `/profile` | 氏名、職種、部署、勤務地、上長、入社日、メモ、リモート勤務 |
| Onboarding | `/onboarding` | 氏名、部署、入社日、メモ、追加・削除できる準備タスクの ID・タイトル・完了状態 |

Employees / Profile / Onboarding は**それぞれ別の routable Razor ページ**です。Employees の詳細選択でも URL が変わります。通常ページは同じ型付き業務 content component を直接配置し、復元ページだけがそれを `DynamicComponent` として配置します。`/` は Employees へ移動します。

1. 上部の **Employees / Profile / Onboarding** でページを選び、入力します。
2. **Snapshot name** を付けて **Save snapshot**。保存は毎回新しい ID で、同名でも上書きしません。
3. 値を変更したり、**New workspace** で現在の種類を空にしたりします。
4. **Saved workspaces** (`/restore`) を開き、同じスナップショットに対して次の 2 パターンを比較します。

| ボタン | 動作 |
|---|---|
| **Restore here** | `/restore` の URL のまま、一覧の下に `DynamicComponent` で保存時の画面を再構成します |
| **Open restored page** | 対応する通常ページへ実際に遷移し、保存時の DTO を適用します。詳細はその従業員の詳細 URL です |

ページ内復元も編集可能ですが、通常ページの下書きとは**別のコピー**です。そこで入力を変えてから **Open restored page** を押しても、Redis の元スナップショットを再読込するので元の保存状態が戻ります。逆の順序も繰り返せます。復元はキャッシュを消費・削除せず、期限も延長しません。**Delete** だけが保存済みスナップショットを削除します。

### 検索・履歴・リロード

Employees は 6 件の架空レコードをキーワード（氏名または職種）と部署で検索します。未検索と結果 0 件は別表示です。入力中の条件と実行済みの条件は別々に保存し、結果は固定データと実行済み条件から氏名順に再計算します。詳細から戻ると両方の条件・結果・最後に選んだ従業員が戻ります。

通常のアプリ内ナビゲーションとブラウザーの戻る・進むでは、同じ Circuit の `EmployeeWorkspaces` scoped service が各ページの DTO を保持します。ユーザー別状態を Singleton にはしません。ページ reload、新しいタブ、Circuit の消失では未保存の下書きは復活しません。通常 URL の直入力は初期状態になり、既知の詳細 URL は固定レコードと「全従業員」の検索文脈を作ります。

遷移型復元の URL は `?snapshot=<ID>&restore=<request-ID>` を持ちます。この明示的なリンクを開く・reload する・履歴で再訪する場合は Redis を再読込します。同じリンクでの通常の再描画や入力中には再適用しません。別の **Open restored page** 操作は新しい request-ID を使い、同じ snapshot も再適用できます。期限切れ、削除済み、不正な ID、URL と DTO の不一致はエラーになり、空の画面へ黙ってフォールバックしません。

## ソリューション

```text
BlazorRedisSnapshots.slnx
BlazorRedisSnapshots.AppHost\          C# プロジェクト形式の Aspire AppHost
BlazorRedisSnapshots.Web\              独立ページ、共通 content、DTO、Redis
BlazorRedisSnapshots.ServiceDefaults\  OpenTelemetry、ヘルスチェック
BlazorRedisSnapshots.Tests\            MSTest、Redis、Playwright native IME
docs\design.md                        状態所有と復元の設計
.agents\skills\                       固定した公式 Aspire skill/reference
```

全プロジェクトを `.slnx` に登録しています。AppHost は `AddRedis("cache")` と Web を構成し、`WithReference(cache)` で接続情報を注入、`WaitFor(cache)` で準備を待ちます。接続文字列をソースに固定保存しません。

## 前提と起動・停止

- .NET 10 SDK。`global.json` は .NET 10 の feature band roll-forward を許可します。
- Aspire CLI 17 以降。Aspire package は 17.0.1 です。
- Aspire が利用できるコンテナーランタイムと、信頼済みの HTTPS 開発証明書。必要な場合だけ `dotnet dev-certs https --trust` を実行してください。

PowerShell でリポジトリルートから、停止中にビルドして実行します。

```powershell
dotnet build .\BlazorRedisSnapshots.slnx
aspire run --apphost .\BlazorRedisSnapshots.AppHost\BlazorRedisSnapshots.AppHost.csproj
```

ターミナルを残す必要がない起動には `aspire start --apphost .\BlazorRedisSnapshots.AppHost\BlazorRedisSnapshots.AppHost.csproj --non-interactive` も使えます。表示された `web` の URL を開いてください。ポートや Redis の接続情報は実行ごとに異なる場合があります。Dashboard のログイン URL を Git に保存しないでください。

別ターミナルから状態確認・停止する場合も同じ AppHost を指定します。

```powershell
aspire wait cache --apphost .\BlazorRedisSnapshots.AppHost\BlazorRedisSnapshots.AppHost.csproj --non-interactive
aspire wait web --apphost .\BlazorRedisSnapshots.AppHost\BlazorRedisSnapshots.AppHost.csproj --non-interactive
aspire describe --apphost .\BlazorRedisSnapshots.AppHost\BlazorRedisSnapshots.AppHost.csproj
aspire stop --apphost .\BlazorRedisSnapshots.AppHost\BlazorRedisSnapshots.AppHost.csproj --non-interactive
```

Redis は session lifetime で永続ボリュームはなく、停止・再作成後のデータ保持は保証しません。通常停止に `--force` は不要です。他の AppHost、コンテナー、daemon を停止しないでください。

稼働中 Web の変更には、出力ファイルをロックしたまま直接ビルドする代わりに resource 操作を使えます。**Web の再起動で既存 Circuit と未保存の下書きは失われます。**

```powershell
aspire resource web rebuild --apphost .\BlazorRedisSnapshots.AppHost\BlazorRedisSnapshots.AppHost.csproj --non-interactive
aspire wait web --apphost .\BlazorRedisSnapshots.AppHost\BlazorRedisSnapshots.AppHost.csproj --non-interactive
```

### WSLC

既に Aspire が WSLC を使うよう構成された環境を尊重します。確認例は `Get-Command wslc` と `$env:ASPIRE_CONTAINER_RUNTIME` です。動作確認では `ASPIRE_CONTAINER_RUNTIME=wslc`、Aspire の Redis コンテナー ID と WSLC の ID の一致、および Redis/Web の Healthy を確認しました。

WSLC 自体のセットアップ、グローバル構成の上書き、別ランタイムへの切替、daemon の追加起動、WSL 設定変更はこのサンプルの対象外です。停止完了表示より後にコンテナー削除が完了する場合もあるため、終了確認は対象 AppHost と所有 ID に限定してください。

## 状態の所有とコンポーネント分割

| 共有する業務 content | 役割別の子 |
|---|---|
| `EmployeeDirectoryView` | `EmployeeSearchPanel`（条件・結果）/ `EmployeeDetailPanel`（詳細・戻る） |
| `EmployeeProfileEditor` | `ProfileIdentityFields`（基本情報）/ `ProfileWorkDetails`（勤務情報） |
| `EmployeeOnboardingEditor` | `OnboardingDetails`（入社準備情報）/ `OnboardingChecklist`（行操作）。content で完了件数を集計 |

`coordinate-components` / `author-component` に沿い、型付き `[Parameter]` で下へ、`EventCallback<T>` で更新を上へ渡します。通常ページの source of truth は scoped service の DTO、inline 復元は Restore ページ内の独立した `EditorSession` の DTO です。サービスに Component や disposed page の callback を保持しません。同時に別の購読 UI を更新する仕組みは必要ないため、状態通知イベントや CascadingValue は追加していません。

子は新しい record / 行リストを通知し、親が現在値を置換します。タスク編集は行 ID と変更した値を使って現在のリストへ merge し、古い行を閉じ込めた callback による上書きを避けます。保存は現在の DTO を capture します。復元は JSON から新しく deserialize し、明示的な復元・リセット時だけ `@key` を変えて子 tree を再構成します。

### 日本語 IME

子のテキスト入力は標準の `change` 境界で DTO へ反映します。親 Parameter に対する `oninput` 通知では、親子の再描画で旧値が input に書き戻され、未確定範囲が失われて文字が重複する不具合がありました。変換中はブラウザーに入力を保持させ、フォーカス移動時に確定値を通知します。保存・検索を直接クリックした場合も、その前の change を処理して最新値を使います。タイマーや DOM の継続書換えは使いません。

## 保存 JSON と安全な復元

```json
{
  "schemaVersion": 2,
  "id": "0a9c51d7-7400-42e2-8d9f-45a03f83d36a",
  "name": "First-day preparation",
  "savedAt": "2026-12-10T08:00:00+00:00",
  "expiresAt": "2026-12-10T08:30:00+00:00",
  "componentName": "employee-onboarding",
  "state": {
    "employeeName": "Example Starter",
    "department": "Engineering",
    "startDate": "2027-01-11",
    "notes": "Fictional onboarding plan",
    "tasks": [
      { "id": "2c224fd0-ec22-42c9-8a4c-a8c0bdd85703", "title": "Prepare equipment", "isCompleted": true }
    ]
  }
}
```

`EditorRegistry` は `employee-directory` / `employee-profile` / `employee-onboarding` から既知の content Type・固有 DTO・安全な通常 route を解決します。Redis に任意の型名や URL を入れて信用する方式ではなく、`Type.GetType` は使いません。版、必須値、余分なプロパティ、別画面の state、部署・表示段階・従業員 ID、結果に含まれない選択、行数・重複 ID、不正 JSON を拒否します。

**Component、component tree、サービス、Circuit はシリアライズしません。** 保存するのは名前と純粋な DTO で、復元時は通常の render から tree を作ります。Blazor 組み込み Circuit 永続化や .NET 11 API は使用しません。`App.razor` の `Routes` と `HeadOutlet` は両方 `new InteractiveServerRenderMode(prerender: false)` です。

### Redis の期限・一覧・整合

| 項目 | 振る舞い |
|---|---|
| TTL / 上限 | 保存から **30 分**、最大 **50 件**。超過時は古い本文と索引を削除 |
| 本文 / 索引 | `blazor-redis-snapshots:v2:<32桁ID>` / `blazor-redis-snapshots:v2:index` |
| 一覧 | Sorted Set から最大 50 件。メタデータは本文から取得し、`KEYS` 全走査や二重管理はしない |
| 保存・削除 | 単一 Redis 上の Lua で本文と索引をまとめて更新 |
| 失効・本文なし | TTL と envelope 期限を再確認。古い索引項目も掃除 |
| 復元時の消失 | 両モードとも本文を再読込し、明示エラー。部分復元や成功表示はしない |
| 不正本文 | 一覧全体を失敗として通知。対象のローカルサンプルキーを管理ツールで除去して復旧 |
| 接続失敗 | ログと画面で通知。保存・削除結果が不明な場合は再試行前の一覧確認を促す |

以前の汎用画面の schema 1 / `v1:` は勝手に消去・変換しません。schema 2 / `v2:` の一覧と分離し、旧リンクや未知型を現在の画面として再解釈しません。旧キーは元の TTL まで残ります。

保存は UUID を新規発行するため、不明な保存結果の再試行は別 ID の追加となる場合があります。Redis はキャッシュであり、消失も通常ケースです。Redis Cluster 向け配置や本番 HR システムの耐久性・可用性設計は含みません。

## テスト

Redis とブラウザーなしで DTO、schema、allowlist、route map、復元コピーの分離を確認できます。

```powershell
dotnet test .\BlazorRedisSnapshots.Tests\BlazorRedisSnapshots.Tests.csproj --filter "TestCategory!=Redis&TestCategory!=Browser"
```

実 Redis は **このローカルデモ専用の空の論理 DB 15** を使います。接続文字列は一時環境変数 `SNAPSHOT_TEST_REDIS` に渡し、ファイルや Git に保存しません。UI の DB は変更しません。共有・本番 Redis や並列の同じ DB に対して実行しないでください。

ブラウザーテストには `SNAPSHOT_TEST_WEB` に実際のローカル Web URL を指定します。Playwright の Chromium を用意するか、インストール済み Edge には `SNAPSHOT_TEST_BROWSER_CHANNEL=msedge` を使えます。指定した実 Redis と Web の両方を使う例:

```powershell
$env:SNAPSHOT_TEST_REDIS = '<Aspire が生成したローカル Redis 接続文字列>'
$env:SNAPSHOT_TEST_WEB = '<aspire describe で確認した Web の URL>'
$env:SNAPSHOT_TEST_BROWSER_CHANNEL = 'msedge'
# 稼働中は、resource rebuild 済みの Web を参照してテスト側だけビルドする
dotnet test .\BlazorRedisSnapshots.Tests\BlazorRedisSnapshots.Tests.csproj -p:BuildProjectReferences=false
Remove-Item Env:SNAPSHOT_TEST_REDIS,Env:SNAPSHOT_TEST_WEB,Env:SNAPSHOT_TEST_BROWSER_CHANNEL
```

`TestCategory=Redis` / `TestCategory=Browser` で絞れます。環境変数未指定のケースは未実施（Inconclusive）で、成功検証として数えません。

`WorkspaceBrowserTests` は別ブラウザーで `Input.imeSetComposition` を使い、未確定ローマ字・かな、変換・確定、追加入力、途中挿入、Backspace、変換中 Enter と確定後の検索、直後の保存を確認します。3 画面の inline / 通常ページ復元、元 snapshot の非破壊、URL、検索詳細と履歴、直アクセス、不正 ID、Circuit 間分離も対象です。**Windows IME の候補ウィンドウや OS 固有のキー操作を自動化したものではありません。**

## Aspire の project-local skill

ルートで次を実行済みです。

```powershell
aspire agent init --workspace-root . --agents copilot --scope project --skills aspire --mcp=false --non-interactive
```

Aspire 17 CLI は `.github\copilot\settings.json` に公式 `aspire-skills` plugin の参照を登録します。MCP やユーザーの global 設定は追加していません。

さらに公式 `microsoft/aspire-skills` の `e529b608336cd41c1b1262aa76d00d9e4ef1bff8` から `aspire` / `aspireify` / `aspire-orchestration` と reference を `.agents\skills` に固定配置し、構成・起動・resource rebuild の手順で利用しています。これは CLI 生成物ではなく、出典とライセンスを記載した公式ソースのコピーです。詳細は [.agents/skills/README.md](.agents/skills/README.md) と [docs/design.md](docs/design.md) を参照してください。
