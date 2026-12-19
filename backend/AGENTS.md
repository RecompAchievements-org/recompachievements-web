# AGENTS.md — backend

Rules for AI agents working in `backend/`. They add to the root [`AGENTS.md`](../AGENTS.md), whose
numbered rules (RULE-001 to RULE-007) and guardrails always apply. Setup and commands for people
are in [`README.md`](README.md).

Stack: .NET 10 (LTS) · ASP.NET Core Minimal APIs · EF Core 10 · PostgreSQL 17 (Npgsql) · xUnit v3 +
Testcontainers.

## Commands that must pass (run from `backend/`)

- `dotnet build` — zero warnings (warnings are errors)
- `dotnet test` — all tests green (Docker must be running)
- `dotnet ef migrations has-pending-model-changes --project src/RecompAchievements.Api` — no changes
- `docker build -t recompachievements-api .` when the Dockerfile, project files, or packages change

## Structure and conventions

- `Program.cs` is only the composition root: it calls `Add…`/`Use…`/`Map…` extension methods.
  Cross-cutting setup lives in `Infrastructure/`, one concern per file.
- Each feature lives in `Features/<Feature>/`: `<Feature>Endpoints.cs` with a
  `Map<Feature>Endpoints(this RouteGroupBuilder group)` method, its request/response records, and its
  EF entity configuration (`IEntityTypeConfiguration<T>`). No controllers, no MVC.
- Public endpoints are mapped on the `/api/v1` route group in `Program.cs`. The website's internal
  key is enforced for that whole path by middleware (`app.UseInternalKey("/api/v1")`), so callers
  without it are rejected before any body is read or validated.
- SDK endpoints are mapped on the `/api/sdk/v1` group (`Features/Sdk/`), outside the internal key.
  `app.UseSdkSigning()` runs the SDK version gate and checks each request's signature, timestamp,
  and nonce before the endpoint runs or its body is parsed; endpoints read the signing key's game
  with `SdkSigning.Caller(context)` and the player with `SdkPlayers.ResolveAsync`. Every SDK
  endpoint that writes gets a rate-limit policy, and game keys are never logged.
- Resolve the client's address only with `ClientAddress.Resolve(context)`; never read request
  headers for it directly.
- Endpoints return `TypedResults` (`Results<Ok<T>, NotFound, …>`) so OpenAPI knows every response.
  Errors are ProblemDetails; never return bare strings or anonymous error objects.
- Requests and responses are `sealed record` types. Never return EF entities from endpoints.
- Validation uses .NET 10's built-in Minimal API validation (`AddValidation()`): DataAnnotations
  on request records, plus `IValidatableObject` for rules attributes can't express. Invalid
  requests get `400` ValidationProblemDetails automatically.
- Every request and response type is listed in `AppJsonContext` (`Infrastructure/Json.cs`,
  source-generated, camelCase). No reflection-based serialization on hot paths.
- Responses must not reveal whether a person exists (e.g. the sign-up endpoint answers `202` with
  the same body for new, pending, and confirmed emails).
- Outgoing email goes through `IEmailSender` (`Infrastructure/Email/`): the transactional email API
  when `Brevo:ApiKey` is set, console logging in Development. User-facing email text is localized
  (en, es, pt) and every value inserted into HTML is encoded. Email failures are logged, never shown
  as API errors.
- Store secrets as hashes when only comparison is needed: confirmation links, password links, and
  session tokens all come from `SecureToken` (`Infrastructure/SecureToken.cs`, SHA-256 stored).
- Use the injected `TimeProvider` for "now", never `DateTime.UtcNow` directly.
- Endpoints with writes or abuse risk get a named rate-limit policy (`RequireRateLimiting`) on top of
  the global limit (see Security).
- Use `async` all the way, pass `CancellationToken` to every EF and I/O call, never block on tasks.

## Database and migrations

- `AppDbContext` is pooled and uses **no-tracking** queries by default; call `AsTracking()` only
  where an entity is loaded to be modified.
- Table and column names are snake_case automatically; don't set names by hand unless required.
- `AddDatabase` turns off Npgsql's GSS (Kerberos) encryption: our databases don't use it, and the
  chiseled image lacks the library it needs (which made every new container log "Cannot load
  library libgssapi_krb5"). Keep it off unless a database ever requires Kerberos.
- Each entity has an `IEntityTypeConfiguration<T>` in its feature folder; `AppDbContext` applies them
  all with `ApplyConfigurationsFromAssembly` and exposes a `DbSet` per entity.
- Migrations are applied at startup when `Database:ApplyMigrationsOnStartup` is true (Development,
  tests, hosted); there is no separate migration step.
- Change the schema only through `dotnet ef migrations add <PascalCaseName>`; commit the migration
  and the updated snapshot together. Never hand-edit the snapshot. If an analyzer flags the
  generated code (e.g. CA1861 on column arrays), add a `#pragma warning disable` with a reason at
  the top of that migration instead of rewriting it.
- Production holds real user data (accounts, unlocks), so RULE-005 exception 2 applies: applied
  migrations are never edited or deleted, and every schema change is a new forward migration that
  fills in existing rows. `ApiFactory` applies the full migration chain, so CI tests it.
- A migration that isn't on `main` yet hasn't reached production, so it isn't followed by another:
  a change before the next release regenerates it (delete it, restore the snapshot from `main`,
  `migrations add` again) and keeps one migration per release. Before deleting it, roll local
  databases back past it (`dotnet ef database update <previous migration>`), then apply the new
  one; when the schema is unchanged, repointing the `__EFMigrationsHistory` row is enough.
- No lazy loading. Select only the columns an endpoint needs (`Select` into a response record).
- Text shown in several languages is a `LocalizedText` (`en` required, `es`/`pt` optional) mapped
  as a JSON complex property (`ComplexProperty(...).ToJson()`, a `jsonb` column); endpoints take a
  `lang` query value and return resolved strings with `LocalizedText.For(lang)`.
- Uniqueness and integrity live in the database (unique indexes, foreign keys), not only in code:
  e.g. the unique `(user_id, achievement_id)` unlock rule from the root guardrails.

## Developer portal

- Games, sets, and achievements live only in PostgreSQL. Admins create games (the admin area);
  a game's developers edit them in the developer portal (`Features/Portal/`, `/api/v1/dev/...`).
  Being a developer isn't a role: it's a `game_developers` link between an account and a game.
  Every `/dev/games/{slug}` route goes through `RequireDeveloperAsync`, which re-reads the link
  (or the admin role) from the database and answers 404 to everyone else.
- Developers change only their project's details (summary, platforms, repository, license, latest
  version, release date, SteamGridDB id, credits); the title, slug, original game, featured flag, slider
  order, hand-picked art, and Ready to Play stay with admins (who can also edit credits).
- A set changes only through its draft (`achievement_set_drafts`, one per set, beside the live
  set): developers save and submit it, a moderator approves or returns it
  (`Features/Moderation/SetReviewEndpoints.cs`), and approval copies it onto the live set, matching
  achievements by `apiKeyName` so their IDs (and unlocks) stay. Approval publishes the set, or with
  `preview` keeps a never-published set a preview; a published set never goes back. Publishing a
  preview set needs the draft's `publication_requested` (sent with `requestPublication` on submit)
  and an active verified build (`HasVerifiedBuildAsync`), checked on submit and again on approval
  (`LockVerifiedBuildsAsync`, which locks the active builds). A game whose set is published keeps at
  least one active build: retiring or deleting its last one is refused (`last_verified_build`), under
  the same lock, so publishing and retiring can't race. A decision locks the draft row
  (`FOR UPDATE`) inside its transaction and commits with its `set_reviews` entry; the game's
  developers and the draft's last editor can't review it. A published `apiKeyName` can never be removed or renamed: players' unlocks
  point at it. Unlocks are accepted only on published sets.
- **Achievement icons** (`Features/Portal/AchievementIcons.cs`) follow the photo rule: only
  `SquareImages` output is stored (`crispUpscale` keeps small pixel art sharp), named by its hash.
  An icon reaches players only through the draft and its review: a draft may name only this game's
  icons that staff haven't taken down (checked on save and again on approval, where the icon rows
  are locked `FOR SHARE` so a takedown can't slip in). The takedown
  (`RemoveAchievementIconAsync`) locks the drafts, then the icon row, in the same order as an
  approval; it clears the key everywhere in the game, keeps the row with `removed_at`, writes
  its `game_moderation_actions` entry, and deletes and purges the files after the commit.
  `achievement_icons` rows are deleted only by `AchievementIconCleanup`, row before files; a live
  achievement's foreign key keeps an icon in use.
- `GameRules` holds every rule from `docs/achievement-system.md` (points 1–10, a
  `win_condition`, rarity caps, text lengths, art hosts); request records call it from
  `IValidatableObject`. Achievement text is **original**: never official trophy or achievement
  names, descriptions, or icons.
- Game `art` comes only from SteamGridDB, referenced by link with its page and artist (root
  guardrail); `GameRules.IsAllowedArtImage` allows only its CDN and pages. Games without art get it
  picked once after startup by `GameArtFiller` through `SteamGridDbClient` (official API only, never
  crawling the website); hand-picked art and `{}` opt-outs always win, and a new SteamGridDB id
  drops picked art so it's picked again.
- **Verified builds** are identified by their hash, which never changes. Developers can correct a
  build's platform, architecture, and label, and delete a build only while no session (verified or
  not) has reported its hash; after that it stays on record and can only be retired (and restored
  if that was a mistake), because it's what those sessions were judged against.
- **Game keys** are 32 random bytes shown to the developer once (`rca_gk_` + base64url). The
  database keeps only AES-256-GCM ciphertext (`GameKeyVault`), bound to the game and key id, under
  a master key from configuration (`SdkKeys`, never in the repository); `MasterKeyId` allows
  rotating it. Never log, return, or store a key in plain text after it's issued. A game has at
  most two active keys, so a replacement can ship before the old one is retired.
- The admin area (`Features/Admin/`, `/api/v1/admin/...`) goes through `RequireAdminAsync`, which
  re-reads the role and enabled state and answers 404 to everyone else. Every write saves its
  `admin_actions` entry in the same `SaveChanges`; removing a developer and retiring a key need a
  reason. Moderation keeps its own logs: `moderation_actions` for actions on players and
  `game_moderation_actions` for actions on a game's content (such as icon takedowns; no foreign keys,
  so entries outlive what they name). A new game's slug never
  changes, and the public game list and pages show only games whose core set has achievements
  (`Listed()`). Every game list uses one order (`InListOrder()`): Ready to Play games first (most recently released first), then published games, then preview ones, each most recently made public first (`listed_at`, set
  by the core set's first approval). `slider_order` orders only the featured slider.
- **Ready to Play** (`ready_at`): admins release a game only while its core set is published and it
  has an active verified build, and
  can withdraw it; neither action touches the set or any unlock. `/games/ready` also requires the
  published set. `credits` are names with optional `http`/`https` links, written by the game's developers (portal
  details) or admins, validated by
  `GameRules.Credits`; developer credits come from `game_developers` and list only public accounts
  (the same `Visible()` filter as public profiles), loaded for every listed game in one query.
- Badges: the catalog is `BadgeCatalog` (key, kind, rarity, `Grantable`, order, and the name and
  description in en/es/pt); a new badge is one entry there (plus its glyph in the website's
  `BadgeIcon`), and a key is never renamed or reused.
  Automatic badges are awarded where their fact changes, with one small statement
  (`BadgeAwards.AwardAsync`, or `SyncRoleBadgesAsync` for role and developer changes); a new
  automatic badge also ships a migration that awards it to existing accounts that already qualify
  (`migrationBuilder.Sql`, `INSERT … ON CONFLICT DO NOTHING`, like `Badges.AwardExistingAccountsSql`),
  so every database gets it exactly once. Players' badges ride on the existing public
  player response; don't add a separate per-profile request.
- Optional notification emails go through `subscriptions` (`Features/Notifications/`): one row per
  account and followed thing (`target_type` + `target_id`), and `last_emailed_at` keeps a burst of
  activity to one email, claimed with a single conditional update. A new kind of notification adds
  a `SubscriptionTargets` value, not a table or a column. Every new account follows its own wall
  (`Subscription.OwnWall`, in each place an account is created).
- Unlock moderation (`ModerationEndpoints.Unlocks.cs`) writes each removed or downgraded unlock to
  `unlock_removals` in the same transaction as the change and its audit entry, never deletes those
  rows (a restore marks them), and emails the player only after the commit.
- **Completion medals** (`Features/Medals/`) follow `docs/achievement-system.md` through
  `MedalRules` (pure, unit-tested). Every change to `user_unlocks` updates the set's medal in the
  same transaction: gameplay through `MedalAwards.RaiseAsync`, which only ever raises it, and
  moderator actions through `MedalAwards.RecalculateAsync`, which may lower, remove, or raise it
  and never counts achievements added after the medal was earned (`added_revision`, set when an
  approval adds an achievement). Both hold the player-and-set lock before reading unlocks, so
  simultaneous unlocks can't miss a medal; a new path that writes unlocks must do the same. Every
  change adds a `user_medal_events` row.
- Each Phase 3 change adds only the tables it uses (RULE-005). Until Phase 3 reaches `main`, its
  schema lives in one migration, `DeveloperPortal`: a later PR removes it, restores the snapshot
  from `main`, and adds it again with its own changes (see "Database and migrations").
- Local development and tests seed invented sample games (`SampleGames`, `SampleGames:SeedOnStartup`)
  into an empty database, never in Production. Their names and text are original.

## Accounts

`Features/Accounts/` holds users, sessions, emailed links, and Discord/GitHub sign-in. Its rules
are security rules; keep every one when changing the code:

- **Identity.** An account has up to three identities, each unique where set: `Email`, `DiscordId`,
  `GithubId`. Only a platform's ID finds an account for a platform sign-in; emails never find,
  link, or merge accounts. Connecting a platform never changes `Email`.
- **Collecting achievements needs an enabled account with a confirmed email**
  (`User.CanCollectAchievements`). A platform
  email is used only when the platform marks it verified and no confirmed account has it; an
  unverified one is never stored. Every other email is confirmed through our own link. The SDK
  session and unlock endpoints check it (`cannot_collect`) before recording anything, together
  with the player's `game_blocks` row for the game (`CanCollectAsync`), so a moderator's game block
  reuses the same answer and needs no SDK change.
- **Passwords.** Email sign-in needs a confirmed email and a set `PasswordHash`; a null hash never
  matches anything. A password is set only through the emailed set-password link
  (`forgot-password` → `reset-password`), never directly by a signed-in request, and setting one
  revokes every session. Every sign-in failure returns the same `invalid_credentials` problem and
  must stay indistinguishable from the others (keep `DummyPassword` in place).
- **Disabled accounts** (`IsEnabled` false) are kept, never deleted automatically, so their email
  and platform IDs stay reserved. Every new way in (sign-in, session, emailed link, SDK player
  token) must refuse them. Email sign-in answers with the usual `invalid_credentials`.
- **`EditedAt`** is set only by the `UserEditStamp` interceptor on saved changes; don't set it by
  hand. `ExecuteUpdate` bypasses it, so account data is changed through tracked entities.
- **`LastActivityAt`** is the exception: `Sessions` moves it forward with a direct update, so
  activity never counts as an edit. SDK session starts, ends, and offline syncs update this same
  column the same way.
- **Sessions.** Read the signed-in user only with `Sessions.ResolveAsync` (bearer token from the
  website). Signed-in endpoints return `AccountProblems.NotSignedIn()` without a valid session.
- **No enumeration.** Register, resend, and forgot-password always answer `202`; links are sent
  only through `AccountLinks`, whose abuse protection never changes the answer.
- **Disconnecting** a platform must leave a way to sign in (confirmed email with a password, or the
  other platform).
- **Public player data** comes only from `PlayerEndpoints` (`PublicPlayerResponse`,
  `PublicByUsername`). Never add an email, platform ID, alpha status, exact activity time, or other
  private field; disabled accounts and unconfirmed registrations stay `404`.
- **Reserved usernames** (`AccountText.IsReserved`, answered as `username_reserved`, never as
  taken) include every page directly under `/account` and the site's own sections: when adding
  such a page, reserve its name in the same change.
- **Comments** (`Features/Comments/`): walls and game pages share one `comments` table (exactly one
  of `wall_user_id` or `game_id`, enforced by a check) and the rules in `CommentThreads`: anyone
  reads, posting needs `CanCollectAchievements` and no active mute, and the posting limit counts
  across all threads. A wall comment's author or the wall's owner deletes it; a game comment only
  its author; anyone else gets `404`. Bodies are plain text, checked by `CommentText`, and must
  never be rendered as HTML or Markdown. New comment threads reuse `CommentThreads`.
- **Profile photos** (`PhotoEndpoints`, `AvatarImages`): never store or serve an upload as received.
  Decode it, refuse anything but a static JPEG, PNG, or WebP, and store only the re-encoded WebP
  files. Storage goes through `IMediaStore`; photo URLs come from `AvatarImages.Urls`. The decoding,
  square crop, and encoding are shared with achievement icons in `Infrastructure/Media/SquareImages`.
- **Pending platform sign-ups** are never stored: `PendingSignupTokens` signs them (HMAC, short
  lifetime) until the welcome step creates the account.
- Errors the website must tell apart carry a `code` extension (`AccountProblems`); add new codes
  there and to the website's `AuthError` list together.

## Forum

`Features/Forum/` holds forum categories and posts:

- Admin endpoints (`/api/v1/forum-admin`) re-read the role from the database and answer `404` to
  everyone else. Public endpoints return published posts only.
- Posts are Markdown **source**; the API validates text with the comment rules and never renders
  HTML. Rendering is the website's job, with its safe subset.
- Who may start posts (`admin_only`) and whether posts take comments (`comments_enabled`) are
  per-category settings. When the first commentable category arrives, comments on posts join the
  shared `comments` table as a new thread.
- A published post's slug never changes (`slug_locked`), because links to it are shared.

## Moderation

`Features/Moderation/` holds reports and staff actions; keep every rule when changing it:

- **Access.** Staff endpoints are in the `/moderation` group, whose filter re-reads the role from the
  database and answers `404` to everyone else. Check `StaffMember.CanActOn` before every action:
  nobody acts on themselves, moderators act only on players, and only admins change roles.
- **Audit.** Every staff change and its `ModerationAction` commit in one transaction. The log is
  append-only (only expired text evidence is erased). User IDs there aren't foreign keys, so records
  survive account deletion.
- **After the commit:** emails and file cleanup run only once the change is saved, and their failure
  never undoes it. A removed image must also be purged from the CDN; report a failed purge to staff.
- **Mute** is stored only as `MutedUntil` and read through `User.IsMutedAt`. It blocks social
  features and must never block earning achievements.
- **Privacy.** Staff responses never include an email or platform ID. A legal hold's evidence
  location is never returned, and its owner isn't emailed.

## Tests

- Every endpoint gets integration tests through `ApiFactory` (real PostgreSQL in a container):
  success, validation failure, and error paths. Test names use `Behavior_under_condition`.
- Tests run in the `Testing` environment (API docs off). `ApiFactory` applies migrations at
  startup, captures emails in `CapturingEmailSender`, replaces Discord and GitHub with
  `FakeOAuthProvider` (tests issue codes for any identity), stores media in `FakeMediaStore`, and `CreateWebsiteClient()` calls like
  the website does, isolated per test. Use unique emails per test; account tests share helpers in
  `Accounts/AccountTestKit.cs`.
- Don't mock EF Core or the database.

## Performance

- The goal is raw throughput for the SDK telemetry path: Minimal APIs, pooled contexts, compiled
  queries for the hottest reads when measurements justify them, no per-request reflection.
- Native AOT is **not** used: EF Core's AOT support is still experimental. Revisit only with
  measurements and the owner's agreement.
- Redis is not used yet; add it only when a feature needs it (cross-instance limits). Live presence
  reads `game_sessions` in PostgreSQL, through the partial index on live sessions; the 24-hour
  history reads only the last day's online sessions through its own covering index
  (`ix_game_sessions_last_heartbeat_at_online`). Presence queries must stay bounded by recent
  activity, never scan every session ever played.

## Security

- Abuse protection lives in code (`Infrastructure/RateLimiting.cs`, the feature endpoints, and their
  tests). Read it before changing an endpoint, keep it at least as strict, and give every new
  endpoint that writes data or sends email protection comparable to the existing ones. Per the root
  guardrail, never describe limits, thresholds, or detection methods in docs.
- Only endpoints that touch nothing may use `DisableRateLimiting()`; anything that queries the
  database stays limited.
- Configuration and secrets come from environment variables (`ConnectionStrings__Database`, …).
  `appsettings.Development.json` holds local-only credentials matching `docker-compose.yml`; never
  put real credentials anywhere in the repo. Document every new variable in `.env.example` and
  `README.md` (RULE-003).
- The browser never calls the API directly (the Next.js server does), so CORS stays off. Don't
  enable it without the owner's agreement.
- `ForwardedHeaders:TrustAllProxies` is only for hosts where the API is reachable solely through
  their proxy.
- SDK unlocks follow the root guardrail: signed with a per-game secret, server-side integrity
  checks, idempotent duplicate handling. `user_unlocks` is written only with the atomic upsert in
  `SdkSessionEndpoints.RecordUnlockAsync` (unique `(user_id, achievement_id)`), which inserts a
  first unlock, upgrades a softcore one to hardcore, and otherwise changes nothing.

## Packages

- Versions live only in `Directory.Packages.props` (central package management); project files
  reference packages without versions.
- Stay on the **10.0.x** line for Microsoft packages (.NET 10 LTS); don't upgrade to 11.x without
  the owner's agreement.
- Ask before adding any package, and check its license is AGPL-compatible (MIT, Apache-2.0, BSD,
  PostgreSQL are fine).

## Comments

C# follows RULE-002: single-line `//` comments, and `/** **/` paragraph blocks for anything longer
(not stacked `//` lines or `///` XML docs).
