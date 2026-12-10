# Employee Management — 保存・復元の設計

## 目的と非目的

.NET 10 / Blazor Interactive Server で、**独立した通常ページから画面名 + 型付き DTO を Redis に保存し、inline DynamicComponent と通常ページ遷移の 2 パターンで復元**します。UI は英語の架空従業員管理デモです。実在する個人・顧客・案件情報、実際の HR DB 更新、認証、利用者別分離は扱いません。

保存するのは Component / component tree / DI サービス / Circuit ではなく純粋な DTO です。組み込み Circuit 永続化や .NET 11 API は使用しません。`Routes` / `HeadOutlet` は両方 `prerender: false` で、同一 Interactive Server render tree に配置します。

## ソリューションとページ

```text
BlazorRedisSnapshots.slnx
├ BlazorRedisSnapshots.AppHost\          C# project AppHost
├ BlazorRedisSnapshots.ServiceDefaults\  OTel / health
├ BlazorRedisSnapshots.Web\
│ ├ Components\Pages\
│ │ ├ Employees.razor       /employees、/employees/{EmployeeId}
│ │ ├ Profile.razor         /profile
│ │ ├ Onboarding.razor      /onboarding
│ │ ├ Restore.razor         /restore
│ │ ├ Home.razor            / から Employees へ
│ │ └ WorkspacePageBase.cs  snapshot query 読込・保存・失敗処理の共有
│ ├ Components\Editors\    業務 content / 子 / 保存パネル
│ ├ Employees\             固定データ / Circuit scoped DTO 状態
│ └ Snapshots\             schema / allowlist / Redis
├ BlazorRedisSnapshots.Tests\
├ .agents\skills\
└ docs\design.md
```

Employees / Profile / Onboarding は**別々の routable wrapper**です。全種類の route を 1 枚の巨大な共通 host に付ける構成ではありません。通常ページは共有 content を型付き Parameter で直接使い、`WorkspaceShell` と `SnapshotSavePanel` で共通の保存 UI を提供します。DynamicComponent は Restore ページ内の inline 再構成に使用します。

## 2 つの復元経路

```text
通常ページの DTO を編集
  → Save snapshot（新 ID の JSON envelope）
  → Redis payload + sorted-set index
  → /restore の一覧
      ├ Restore here
      │   → Redis 再読込 / 検証 / 新 DTO
      │   → allowlist → content Type / typed Parameters
      │   → /restore のまま DynamicComponent + 子 tree
      │
      └ Open restored page
          → allowlist → 安全な通常 route + snapshot ID + request ID
          → 実際の Blazor navigation
          → 通常ページが Redis 再読込 / URL・schema・DTO 検証
          → Circuit のページ DTO に新コピーを適用
          → 共通の型付き content + 子 tree
```

`EditorRegistry.RouteFor` は DTO の検索/詳細段階も検証し、詳細なら既知の従業員 ID を含む `/employees/{id}` を返します。Redis に任意 URL や CLR/assembly 名を保存して信用しません。`Type.GetType`、forceLoad、reload、見かけだけの history 書換えは使用しません。

同じ snapshot に対して A→B / B→A を繰り返しても元の状態が戻ります。両経路とも Redis JSON から新しい DTO と List を deserialize し、inline とページの mutable 参照を共有しません。inline の編集は独立コピーのみを変え、元 snapshot を更新しません。復元で消費・削除・TTL 延長もしません。

遷移リンクは `?snapshot=<32桁ID>&restore=<request-ID>` を使用します。新しい明示的な Open 操作ごとに request-ID を変え、同 snapshot の再適用を可能にします。wrapper は同じ request の通常再描画では再読込せず、入力中の DTO を初期値で上書きしません。URL と保存型/段階/選択 ID の不一致は適用前に拒否します。ページを離れた後に完了した Redis read は、その disposed wrapper からページ状態へ適用しません。

## DTO と状態所有

| componentName | 固有 DTO と保存内容 |
|---|---|
| `employee-directory` | `EmployeeDirectoryDto`：`draft` / `applied` のキーワード・部署、`stage`、`selectedEmployeeId` |
| `employee-profile` | `EmployeeProfileDto`：氏名・職種・部署・勤務地・上長・入社日・メモ・リモート勤務 |
| `employee-onboarding` | `EmployeeOnboardingDto`：氏名・部署・入社日・メモ・タスク（ID・タイトル・完了） |

schema 2 envelope は `{ schemaVersion, id, name, savedAt, expiresAt, componentName, state }` です。画面名と DTO のプロパティ集合を対応付け、未知型、旧型、別画面 state、必須値欠落、余分な値、不正 JSON、不明な版を拒否します。氏名等の長さ、部署 allowlist、タスク最大 20 件と重複/空 ID も検証します。

通常ページの source of truth は `EmployeeWorkspaces` **Scoped** service の純粋な DTO です。同じ Circuit の route 間で下書きを保持し、Component / EventCallback / disposed page をサービスに保持しません。各 page wrapper だけがその表示中の DTO を読み書きし、inline は別所有なので、購読通知イベントや追加 CascadingValue は不要です。ユーザー別 mutable Singleton はありません。

Restore ページはローカルな `EditorSession` の DTO と Parameters を所有します。型付き callback が最新 DTO と Parameters を同時に置換し、capture は最新値を参照します。選択した snapshot を明示復元するときだけ新しい `@key` を付け、異種切替や同種再適用でも全ての子に保存値を反映します。通常の入力では key を変えません。

### 共通 content と子

```text
Employees wrapper または inline DynamicComponent
  └ EmployeeDirectoryView
      ├ EmployeeSearchPanel（条件・実行・結果・選択通知）
      └ EmployeeDetailPanel（固定従業員詳細・戻る通知）

Profile wrapper または inline DynamicComponent
  └ EmployeeProfileEditor
      ├ ProfileIdentityFields（氏名・職種・部署）
      └ ProfileWorkDetails（勤務地・上長・日付・リモート・メモ）

Onboarding wrapper または inline DynamicComponent
  └ EmployeeOnboardingEditor（完了件数集計）
      ├ OnboardingDetails（従業員・部署・日付・メモ）
      └ OnboardingChecklist（タスク追加削除・入力・完了）
```

`coordinate-components` / `author-component` に従い、データは `[Parameter]` で下へ、更新は `EventCallback<T>` で上へ流します。子は Parameter を直接 mutate せず新 record / List を返します。タスクは古い行 record を閉じ込めた callback で置換せず、安定した行 ID と変更値を現在リストへ merge します。入力直後の完了操作でタイトルを巻き戻さないためです。

### IME の確定境界

親 Parameter にバインドしたテキストの `oninput` 通知は使いません。旧実装では composition 中の親子再描画が input.value に旧値を書き戻し、IME の未確定範囲を壊して中間文字を累積させました。同じ DOM node のまま重複することを CDP で再現しています。

修正後は標準の `change` 境界で確定値を通知します。composition 中はブラウザーが入力と selection を所有します。直接の検索/保存クリックでも先に change を処理し、保存処理はその時点の DTO を capture します。検索は標準 form submit を使い、変換中 Enter と確定後 Enter を回帰検証します。debounce や継続的 DOM 書換えによる回避はしません。

## Directory の URL と検索文脈

架空レコードは 6 件だけです。外部 API / DB / paging は追加しません。`applied=null` の未検索と 0 件の実行結果を区別します。入力だけ変えた `draft` は実行済み結果を変更せず、結果/詳細実体は固定データと `applied` から氏名順に再計算します。

通常ページでの選択は詳細 URL へ、戻るは一覧 URL へ実際に遷移します。browser Back / Forward も route parameter から段階と選択を合わせ、条件・実行結果・選択文脈を保持します。inline で同じ操作をすると DTO の段階だけ変わり、Restore の URL は変わりません。

不明な部署、段階、従業員 ID、実行結果外の選択、未検索の選択、選択のない詳細は明示エラーです。URL 直入力の既知詳細は「全従業員」の文脈を作ります。通常 URL の reload / 新タブは新 Circuit の初期状態で、未保存下書きや snapshot の自動復活はありません。snapshot query 付き URL を reload / 履歴再訪した場合のみ、元の明示リクエストとして再読込します。期限切れ時に初期画面へ黙って置換しません。

## Redis と互換性

| 項目 | 方針 |
|---|---|
| 本文 | `blazor-redis-snapshots:v2:<32桁ID>`、JSON、TTL **30 分** |
| 索引 | `blazor-redis-snapshots:v2:index`、失効時刻を score にした Sorted Set |
| 上限 | **50 件**。超過時は古い本文と索引を削除 |
| 一覧 | `KEYS` なし。索引から上限付き取得し、メタデータは本文から読む |
| 更新 | 単一 Redis の Lua により本文と索引をまとめて保存・削除 |
| 失効 | 本文 TTL / envelope 期限を確認し、古い索引・本文なしの ID を掃除 |
| 競合 | 選択後に削除/期限切れでも両モードが再読込して拒否。成功表示・部分復元をしない |
| 不正本文 | 明示エラー。壊れた項目のある一覧は全体を失敗として表示 |
| 接続失敗 | ログと UI で通知。保存/削除結果が不明なら再試行前に一覧確認を促す |

schema 1 / `v1:` は消去・自動変換せず分離します。旧型を employee DTO として解釈しません。旧リンクは利用不可を表示し、旧キーは既存 TTL まで残ります。保存は新 UUID なので再試行は別 snapshot となる場合があります。Redis は cache で、単一 instance 用です。Cluster 配置や永続データベースの代替は非目的です。

## Aspire / WSLC / 検証

C# AppHost の Redis integration と `WithReference` / `WaitFor` を使います。既存 `ASPIRE_CONTAINER_RUNTIME=wslc` を尊重し、他 runtime、global 設定、WSL 構成、借用 daemon は変更しません。対象 AppHost の `describe` / `wait` を使用し、Web 変更は対象 resource の `rebuild` で反映します。

`aspire agent init --scope project` は実行済みで、Aspire 17 CLI は `.github\copilot\settings.json` に公式 plugin 参照を登録します。加えて公式固定版の `.agents\skills` を配置し、構成・起動・監視の該当指示を活用しています。ローカルコピーと CLI 生成物の違い・出典は README に記載しています。

テストは DTO/envelope/allowlist/route と可変参照の分離、実 Redis の 3 型の往復・一覧・削除・TTL 実失効・不正 JSON・50 件上限・v1 非破壊を扱います。Browser は各通常ページの保存→inline→遷移型復元、反復と元状態の非破壊、子入力とチェック、詳細 URL / 戻る・進む / 直アクセス / 不正 ID / Circuit 間分離を検証します。

native CDP composition により未確定文字→変換→確定、追加入力、途中編集、Backspace、変換中 Enter、保存への直接クリックを確認します。文字列 fill だけの確認ではありませんが、Windows IME 候補ウィンドウ/OS 辞書 UI の実操作を自動化したものではありません。検証はユーザーのタブを触らない別ブラウザーで行います。

公開対象はソースコードです。秘密、個人ローカル構成、証明書、ログ、キャッシュ、Dashboard token は含めません。ローカル単一ユーザー向け公開サンプルであり、そのまま本番/インターネットへ公開する構成ではありません。
