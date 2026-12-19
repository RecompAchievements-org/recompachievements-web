# RecompAchievements — Backend

The REST API behind [recompachievements.org](https://recompachievements.org/): the public web API
(`/api/v1`) used by the website and community tools, and the game-client API (`/api/sdk/v1`)
used by `librecompachievements`. For the project overview see the
[root README](../README.md); coding rules for this folder live in [`AGENTS.md`](AGENTS.md).

> **Status:** live in production with health checks, the game directory (preview achievement sets), the developer portal, and player
> accounts (email and password, Discord, GitHub), profile photos, walls, and moderation. The SDK
> API (request signing, the device link, sessions, unlocks, and offline sessions) is live at
> `https://api.recompachievements.org`, and the website shows players' unlocks and progress.

## Stack

- **.NET 10 (LTS)**, ASP.NET Core **Minimal APIs**
- **EF Core 10** with **PostgreSQL 17** (Npgsql), snake_case table and column names
- **xUnit v3** integration tests against a real PostgreSQL container (Testcontainers)
- **SkiaSharp** to re-create uploaded photos and achievement icons, and the **AWS S3 SDK** for S3-compatible media storage
- Built-in ASP.NET Core rate limiting, ProblemDetails errors, OpenAPI, and health checks
- Container image on Microsoft's minimal "chiseled" runtime (no shell, non-root)

## Getting started

Requirements: **.NET 10 SDK** (pinned in `global.json`) and **Docker**.

```bash
# From the repository root: start PostgreSQL 17 (local-only credentials)
docker compose up -d

# Run the API; restarts by itself after any code change. An empty local database gets a few
# invented sample games (SampleGames:SeedOnStartup in appsettings.Development.json)
dotnet watch --no-hot-reload --project backend/src/RecompAchievements.Api   # http://localhost:5080
```

Then open `http://localhost:5080/health/ready`, or the API reference at
`http://localhost:5080/scalar` (Development only). Sample requests are in
`src/RecompAchievements.Api/RecompAchievements.Api.http`.

## Commands (run from `backend/`)

| Command | Purpose |
|---|---|
| `dotnet build` | Build; any warning fails the build |
| `dotnet test` | Integration tests (needs Docker running) |
| `dotnet tool restore` | Install the pinned `dotnet-ef` tool |
| `dotnet ef migrations add <Name> --project src/RecompAchievements.Api` | Create a migration after changing the model |
| `dotnet ef migrations has-pending-model-changes --project src/RecompAchievements.Api` | Check no model change is missing a migration (CI runs this) |
| `docker build -t recompachievements-api .` | Build the production container image |

When `Database:ApplyMigrationsOnStartup` is `true` (Development, tests, and the hosted
instance), pending migrations are applied when the API starts; EF Core locks the database while
migrating, so two instances starting together can't apply the same migration twice.

## Project structure

```
backend/
├── RecompAchievements.slnx           # Solution
├── global.json                       # .NET SDK pin; enables Microsoft.Testing.Platform for dotnet test
├── Directory.Build.props             # Shared build settings (warnings as errors, server GC, analyzers)
├── Directory.Packages.props          # Central package versions
├── dotnet-tools.json                 # Local tools (dotnet-ef)
├── Dockerfile                        # Multi-stage build, ReadyToRun, chiseled non-root runtime
├── .env.example                      # Environment variables for hosted environments (dummy values)
├── src/RecompAchievements.Api/
│   ├── Program.cs                    # Composition root: wires the pieces below
│   ├── Infrastructure/               # Database, error handling, rate limiting, proxy, security, API docs
│   ├── Infrastructure/Email/         # IEmailSender: transactional email API (hosted) or console logging (Development)
│   ├── Infrastructure/Media/         # IMediaStore: S3-compatible storage and CDN purge, or a local folder (Development); SquareImages (square WebP re-creation)
│   ├── Data/                         # AppDbContext and Migrations/
│   └── Features/<Feature>/           # One folder per feature: endpoints, contracts, entity config
│       ├── Accounts/                 # Users, sessions, email links, Discord/GitHub sign-in, profile photos, account emails, cleanup
│       ├── Comments/                 # Comments on profile walls and game pages (one shared table)
│       ├── Moderation/               # Reports, staff actions, the players and games logs, and set reviews
│       ├── Notifications/            # Subscriptions: what each account follows for email notifications
│       ├── Badges/                   # Badge catalog (with its en/es/pt text), held badges, automatic awards, featured badges
│       ├── Portal/                   # Developer portal: game developers, set drafts, achievement icons (uploads, cleanup), builds, toggles, mods, game keys (GameKeyVault)
│       ├── Admin/                    # Admin area: create and edit games, release them to Ready to Play, assign developers, retire keys, grant badges, the admin log
│       ├── Progress/                 # Players' public achievement progress, read from their unlocks
│       ├── Sdk/                      # SDK API: request signing and version gate, device link, player tokens, connected games, sessions, unlocks, cleanup
│       ├── Forum/                    # Forum categories and posts (admin-managed News)
│       └── Games/                    # Games, sets, achievements; GameRules; sample games; SteamGridDB art picking
└── tests/RecompAchievements.Api.Tests/
    ├── ApiFactory.cs                 # In-memory API + throwaway PostgreSQL container
    └── <Area>/…Tests.cs
```

## Configuration

Settings come from `appsettings*.json` and environment variables (environment wins). Hosted
environments set these (see `.env.example`):

| Variable | Purpose |
|---|---|
| `ConnectionStrings__Database` | PostgreSQL connection string (required) |
| `ASPNETCORE_ENVIRONMENT` | `Production` when hosted; `Development` locally |
| `ASPNETCORE_HTTP_PORTS` | Listening port inside the container (`8080`) |
| `ForwardedHeaders__TrustAllProxies` | `true` only where the API is reachable solely through the host's proxy |
| `Database__ApplyMigrationsOnStartup` | `true` to apply pending migrations at startup |
| `SdkKeys__CurrentMasterKeyId`, `SdkKeys__MasterKeys__<id>` | The master keys that encrypt game keys at rest: each is 32 random bytes in base64 under an id, and the current id encrypts new keys. Keep an old master key listed until every game key encrypted with it is retired. Without one, the portal can't issue game keys (`503 keys_unavailable`). Never reuse the development value |
| `InternalApi__Key` | Shared secret between the website and the API; required for `/api/v1` (long random value). Also the base of the key that signs pending Discord/GitHub sign-ups, so changing it cancels sign-ups in progress |
| `Brevo__ApiKey` | Transactional email API key. Required outside Development; without it, Development logs emails to the console instead |
| `Email__FromAddress`, `Email__FromName` | Sender of outgoing email (`contact@recompachievements.org`, `RecompAchievements`) |
| `Discord__ClientId`, `Discord__ClientSecret` | Optional. The Discord application used for "Continue with Discord"; without both, Discord isn't offered |
| `GitHub__ClientId`, `GitHub__ClientSecret` | Optional. The GitHub OAuth app used for "Continue with GitHub"; without both, GitHub isn't offered |
| `SteamGridDb__ApiKey` | Optional. SteamGridDB API key: games without `art` get it picked once after startup. Empty: nothing is fetched |
| `MediaStorage__BucketName`, `__ServiceUrl`, `__AccessKey`, `__SecretKey`, `__PublicBaseUrl` | S3-compatible bucket for profile photos and achievement icons, and its public CDN address. Without a bucket, Development uses an ignored `.local-media/` folder and other environments turn uploads off |
| `MediaStorage__PurgeUrl`, `MediaStorage__PurgeToken` | CDN purge endpoint and token; required with a bucket outside Development, so removed images leave the CDN |
| `MediaStorage__EvidenceBucketName` | Optional private bucket for evidence kept under a legal hold |
| `AlphaPhase__EndsAt` | Until when new accounts get the Alpha Tester badge at sign-up (ISO 8601; production: `2027-01-01T00:00:00Z`, the same moment the `Badges` migration used for existing accounts). Empty gives it to every new account (development and tests) |
| `Site__BaseUrl` | Website address used in email links and the device link page the SDK shows (`https://recompachievements.org`; `http://localhost:3000` locally) |
| `SdkApi__MinimumSdkVersion` | Optional. The oldest SDK version (e.g. `1.0.0`) the SDK API still serves; older versions get `426 sdk_outdated`. Empty: every version is served |

`appsettings.Development.json` holds local-only values (database credentials matching
`docker-compose.yml`, a development internal key); real secrets never go in the repository.
Abuse-protection settings have safe defaults in code and are intentionally not listed here.

**Emails in development:** with no `Brevo__ApiKey`, every email (account confirmations, password
links, notices) is written to the API's console, so you can copy links from there.

**Discord and GitHub sign-in:** each platform's app must list the website's callback as its
redirect URL: `{Site__BaseUrl}/auth/callback/discord` and `{Site__BaseUrl}/auth/callback/github`
(for local testing, `http://localhost:3000/auth/callback/…`). The Discord app needs the `identify`
and `email` scopes; the GitHub app asks for `user:email`. Both use the authorization code flow
with PKCE; client secrets stay on the API.

## Endpoints

| Route | Purpose |
|---|---|
| `GET /health/live` | The process is running (no dependencies checked) |
| `GET /health/ready` | The database is reachable; `503` otherwise |
| `GET /openapi/v1.json`, `GET /scalar` | OpenAPI document and reference UI (Development only) |
| `GET /api/v1/games?lang=en` | Listed games (those whose core set has achievements): Ready to Play games first (most recently released first), then published games, then preview ones, each most recently made public first. Each with its core set's status, achievement count, total points, featured flag and `sliderOrder` (its place in the home page slider), latest version, release date, `readyAt` (when it was released to Ready to Play, or `null`), and image |
| `GET /api/v1/games/ready?lang=en` | The 20 most recent Ready to Play games (released by an admin, core set published), newest release first, each with its summary and `credits`: `developers` (public developer accounts with `username` and `avatar`, in the order they were added) and `others` (`name` and optional `url`, written by the game's developers or admins) |
| `GET /api/v1/games/{slug}?lang=en` | One game (including original game, repository, license, `readyAt`, and `credits` as above) with its core-set achievements in order, each with its `icon` (`small` 96px and `large` 256px URLs, or `null` for the placeholder); `404` if unknown or not listed yet |

**Accounts** (`/api/v1/auth`). Signed-in requests send the session token as
`Authorization: Bearer <token>`; errors carry a machine-readable `code` (e.g. `username_taken`)
next to the ProblemDetails fields.

| Route | Purpose |
|---|---|
| `POST /register` | Email + password account; emails a confirmation link. Always `202` (the owner of an already registered email gets an email instead), `409 username_taken`, `409 username_reserved`. Rate limited |
| `POST /confirm-email` | Confirms an email with the emailed token (after registering or `email/add`): `200`, `404` unknown or used, `410` expired (links last 24 hours), `409 email_in_use` |
| `POST /resend-confirmation` | Sends the confirmation link again for an unconfirmed registration. Always `202` |
| `POST /sign-in` | Email and password; returns `{ token, expiresAt }`. Every failure is the same `401 invalid_credentials` (unknown email, wrong password, no password set, unconfirmed email). Rate limited |
| `POST /sign-out` | Ends the current session (`204`) |
| `GET /me` | The signed-in account: username, email and whether it's confirmed, password set, connected platforms, `canCollectAchievements`, `isAlphaTester`, `createdAt`, `lastActivityAt`, `role`, `isMuted`, `mutedUntil`, `avatar`, `isDeveloper` (develops at least one game), `wallCommentEmails`, and `showPresence` |
| `PUT /email-preferences` | Signed in: `{ wallComments }` turns wall comment emails on or off (`204`). Account, security, and moderation emails can't be turned off |
| `PUT /presence-visibility` | Signed in: `{ show }` chooses whether the profile and the home page show what the player is playing (`204`); on by default. Hidden players still count, without their names, in the presence totals |
| `GET /badges?lang=` | Signed in: every badge held (rarest first) and the keys featured on the badges card (`banner`) and the photo (`photo`), in order |
| `PUT /badges/featured` | Signed in: `{ banner, photo }` sets the featured badges in order: held keys, each once, one to six for the card (none when nothing is held) and up to three for the photo (`204`). `400 badges_invalid` |
| `GET /medals` | Signed in: every completion medal held (`tier`, `game`, `upgradedAt`; best and newest first) and the game slugs the player chose for each card (`platinum`, `gold`, `silver`), in order |
| `PUT /medals/featured` | Signed in: `{ platinum, gold, silver }` sets the games each medal card features first, in order: slugs of games where the player holds a medal of that tier, each once, up to four for Platinum and one each for Gold and Silver (`204`); the most recent medals fill the rest. `400 medals_invalid` |
| `POST /forgot-password` | Emails a single-use link (1 hour) to set or reset the password, only to a confirmed email. Always `202`. This is also how platform-created accounts set their first password |
| `POST /reset-password` | Sets the password with that link; signs out every session and sends a notice. `404`, `410` |
| `GET /usernames/available?username=` | Whether a username can be chosen (`available`), and whether it's `reserved` (never available, as opposed to taken by someone) |
| `POST /email/add` | Signed in, no confirmed email yet: emails a confirmation link for this address. `409 email_in_use`, `409 email_already_set` |
| `GET /providers` | Platforms configured for sign-in (`discord`, `github`) |
| `POST /oauth/{provider}/start` | The platform's authorize URL, `state`, and PKCE `codeVerifier` (the website keeps the last two) |
| `POST /oauth/{provider}/complete` | Exchanges the code: `403 account_disabled` if the platform ID's account is disabled; `signed-in` with a session when it has an account, else `pending` with a short-lived signed `pendingToken`, the email the new account will use (or `null`), and a suggested username |
| `POST /oauth/complete-signup` | Creates the pending account with the chosen username; returns a session. `409 username_taken`, `409 username_reserved`, `400 signup_expired` |
| `POST /oauth/{provider}/connect` | Signed in: connects the platform if its ID isn't on another account (`409 platform_linked_elsewhere`); returns an `emailOffer` (the platform's verified email) only for accounts without a confirmed email |
| `DELETE /connections/{provider}` | Signed in: disconnects a platform, only if a confirmed email with a password or the other platform remains (`409 last_sign_in_method`) |
| `PUT /photo?rightsConfirmed=true` | Uploads or replaces the player's photo (raw image body). Needs a confirmed email, an established account, no active mute, and the rights confirmation. Accepts static JPEG, PNG, or WebP and stores new square WebP files. `400 photo_invalid`, `400 photo_rights_required`, `403 account_muted`, `403 photo_not_allowed_yet`, `503 photos_unavailable`. Rate limited |
| `DELETE /photo` | Deletes the player's photo (`204`). Rate limited |

A **disabled** account (`users.is_enabled = false`) keeps its data, and its email and platform IDs
stay reserved, but it can't use anything: its sessions stop working on the next request, email
sign-in gets the usual `401 invalid_credentials`, platform sign-in gets `403 account_disabled`, and
no emailed link is sent or accepted. `users.edited_at` is null until the account's data first
changes. `users.last_activity_at` starts at creation and moves forward on sign-in and session use;
it survives sign-out and session cleanup and doesn't count as an edit.

**Players and walls** (`/api/v1/users/{username}`, matched ignoring case; `404` for unknown names,
disabled accounts, and unconfirmed registrations). Names of pages under `/account` are reserved.

| Route | Purpose |
|---|---|
| `GET /?lang=` | Public information only: `username`, `createdAt`, `lastActiveOn` (a UTC date, never a time), `avatar` (`small` and `large` URLs, or `null`), `role` (`moderator` or `admin` for staff, `null` for players), `badgeCount`, the featured badges: `badges` (up to six) and `photoBadges` (up to three), each with `key`, `kind`, `rarity`, `name` and `description` in `lang`, and `grantedAt`, and `presence`: what the player is playing right now (`game` with `slug`, `title`, `originalPlatform`, and `art`, and `text`, the game's presence template filled in, in `lang`, or `null`), or `null` when not playing or hidden |
| `GET /wall?page=<n>` | One numbered page of comments (default `1`), newest first, with each author’s username, join date, and photo, `canDelete` for the signed-in viewer, and `page`, `pageSize`, `total`, and `totalPages`; an invalid page is `400`, and a page past the end is empty. Comments by disabled accounts are hidden |
| `POST /wall` | Signed in with a confirmed email (`403 email_required`) and not muted (`403 account_muted`): posts plain text, up to 1000 characters. Rate limited. A comment by someone else emails the wall's owner, unless they turned it off in Settings; a burst of comments sends one email |
| `DELETE /wall/{id}` | The comment's author or the wall's owner (`204`); anyone else gets `404`. Rate limited |
| `GET /progress?lang=` | Achievement progress from the player's unlocks: totals (`unlocked`, `hardcoreUnlocked`, `points`), `games` (each game played or with unlocks, most recent first: core-set size, unlocks, points, `lastPlayedOn`, `playedSeconds`, the time played online, and `medal`), `medals` (one entry per tier, Platinum first: `total` and the `featured` games, the player's choice first and then the most recent), and the six most recent unlocks (`recent`, each with its achievement's `icon`; an upgrade to hardcore counts); dates are UTC days |
| `GET /games/{slug}/unlocks` | The player's unlocks in one game (`unlocks`: `apiKeyName`, `unlockedOn`, and `hardcoreOn`, `null` while softcore only), `playedSeconds`, the time played online, and `medal` (`silver`, `gold`, `platinum`, or `null`). `404` for an unknown game |

**Presence and stats** (`/api/v1`; public, read only):

| Route | Purpose |
|---|---|
| `GET /presence?lang=` | Who is playing now: `playingCount` (every player in a game) and `players` (up to 20 who show their presence, most recently started first: `username`, `avatar`, `role`, and `presence` as on a player) |
| `GET /presence/history` | Players online over the last 24 hours: 48 half-hour slots (`start`, `players` online; offline sessions aren't counted), the last one the current slot. The same in every language, so it takes no `lang` |
| `GET /stats` | Platform totals: `games` and `achievements` with a published set, `players` (enabled accounts with a confirmed email), `hardcoreUnlocks`, `softcoreUnlocks` (not upgraded to hardcore), and `hoursPlayed` (online playtime) |

A session is live while its game keeps sending heartbeats and hasn't ended it. Each heartbeat and
the end of a session add the time since the previous heartbeat to `game_sessions.played_seconds`,
except after a long silence; offline sessions add none.

**Game comments** (`/api/v1/games/{slug}/comments`; `404` for unknown games) share the wall's
rules and response shape, including `?page=<n>`: anyone reads, posting needs a confirmed email and no active mute, and the
posting limit is shared with walls. `DELETE /{id}` is for the comment's author only (anyone else
gets `404`); staff remove others through moderation. Deleting a game deletes its comments.

**Forum.** Anyone reads published posts; text uses `lang` and falls back to English. Posts are
Markdown source: the API never renders HTML. Admin endpoints answer `404` to everyone else, read
the role from the database on every request, and are rate limited.

| Route | Purpose |
|---|---|
| `GET /api/v1/forum/categories` | Categories with their published post count, every pinned post, and the five most recent posts |
| `GET /api/v1/forum/{category}/posts?page=<n>` | One numbered page of published posts (title, excerpt, author, date) |
| `GET /api/v1/forum/{category}/posts/{slug}` | One published post, with the languages it has |
| `GET /api/v1/forum-admin/{category}/posts`, `GET …/{slug}` | Admin: every post including drafts, and a post's source in each language |
| `POST /api/v1/forum-admin/{category}/posts`, `PUT …/{slug}`, `DELETE …/{slug}` | Admin: create, update (publish or unpublish), or delete. `409 slug_taken`; `409 slug_locked` when a published post's address would change |

The `AddAccountsAndCommunity` migration creates the **news** category, titled "Latest News" (admins only, comments off), and publishes the
Alpha v1.0 announcement, shown as written by the RecompAchievements Team.

**Developer portal** (`/api/v1/dev`). Signed in. `GET /games` lists the games the account
develops (every game for admins), with each core set's status, draft status, and whether a game
key is active. Everything under `/games/{slug}` is for the game's developers and admins: anyone
else gets `404`, and access is read from the database on every request. Writes are rate limited.

| Route | Purpose |
|---|---|
| `GET /games/{slug}` | The game as its developers see it: editable details, the live set and its draft (each achievement with its `iconKey`, and `icons`: the URLs of every key used), builds, toggles, allowed mods, key ids, and developers |
| `PUT /games/{slug}/details` | Summary, platforms, repository, license, latest version, release date, SteamGridDB id (a new id drops picked art), and `credits` (as in the admin game form). The title, slug, original game, featured flag, order, and hand-picked art stay with admins |
| `PUT /games/{slug}/set/draft`, `DELETE …` | Saves the whole draft (validated by the set rules) or discards it. Each achievement may name an uploaded icon (`iconKey`). `409 draft_in_review` while it's reviewed; `409 published_achievement_removed` when a published `apiKeyName` is missing; `400 icon_invalid` when an `iconKey` isn't one of this game's icons or was taken down |
| `PUT /games/{slug}/achievement-icons?rightsConfirmed=true` | Uploads one achievement icon (raw image body), confirming it's original or the developers' to use. Accepts a static JPEG, PNG, or WebP, center-crops it to a square, and stores new 96px and 256px WebP files; answers its `key` (the same image always gets the same key) with the `small` and `large` URLs, for the draft to use. `400 icon_invalid`, `400 icon_rights_required`, `400 icon_removed` (taken down by staff), `409 icons_limit` when the game holds too many icons (unused ones are cleaned up), `503 icons_unavailable` without media storage. Rate limited |
| `POST /games/{slug}/set/draft/submit` | Sends the draft for review; `requestPublication: true` asks to publish a preview set with it (the set complete and the SDK integrated). `409 no_draft`, `409 draft_in_review`; with a publication request, `409 already_published` for a published set and `409 no_verified_build` when the game has no active verified build |
| `POST /games/{slug}/builds`, `PUT …/builds/{id}`, `POST …/builds/{id}/retire`, `POST …/builds/{id}/restore`, `DELETE …/builds/{id}` | Registers a verified build (platform, arch, executable SHA-256, label; `409 build_exists`), corrects its platform, arch, and label (never its hash), retires one or restores a retired one, or deletes one no session has used (`409 build_in_use`). While the core set is published, the last active build can't be retired or deleted until another is registered (`409 last_verified_build`). Each build says whether a session has used it (`inUse`) |
| `PUT /games/{slug}/toggles`, `PUT …/mods` | Replaces the toggles (`assist` or `allowed`) or the mods allowed in hardcore |
| `PUT /games/{slug}/presence-templates` | Replaces the presence templates: `{ templates: [{ key, text: { en, es, pt } }] }`, English required, each `{name}` placeholder a valid value name (braces are allowed only around one); live when saved |
| `POST /games/{slug}/keys`, `POST …/keys/{keyId}/retire` | Issues a game key, returned once as `rca_gk_…` with its key id (`409 too_many_keys` at two active keys, `503 keys_unavailable` without a master key), or retires one |

**Admin area** (`/api/v1/admin`). Admins only: anyone else gets `404`, and the role is read from
the database on every request. Every write is rate limited and saved together with its entry in
the admin log (`admin_actions`); removing a developer and retiring a key need a reason.

| Route | Purpose |
|---|---|
| `GET /games`, `GET /games/{slug}` | Every game (in the public list order, then those not public yet) with its set status, achievement count, and developers; one game with its admin fields, art mode (`auto`, `none`, `custom`), developers, keys, and recent log entries |
| `POST /games` | Creates a game (slug, title, original console and game, platforms, summary) with an empty preview set, placed last in the slider order. It stays off the public list until its set has achievements. The slug `ready` is reserved. `409 slug_taken` |
| `PUT /games/{slug}` | Title, original console and game, featured flag, slider order (its place among featured games in the home page slider), art: `auto` (picked from SteamGridDB), `none`, or `custom` images, and `credits` (names with an optional `http`/`https` link, for contributors without an account). The slug never changes |
| `POST /games/{slug}/ready`, `…/ready/withdraw` | Releases a game to Ready to Play (`release_game` in the admin log) or withdraws it (`withdraw_game`); neither touches the set or any unlock. `409 set_not_published` unless the core set is published, `409 no_verified_build` without an active verified build, `409 already_ready`, `409 not_ready` |
| `POST /games/{slug}/developers` | Adds an enabled, confirmed account as a developer. `404 user_not_found`, `409 already_developer` |
| `POST /games/{slug}/developers/{username}/remove` | Removes a developer, with a reason |
| `POST /games/{slug}/keys/{keyId}/retire` | Retires any game key at once, with a reason. `409 key_retired` |
| `GET /users?query=` | Up to 10 enabled accounts whose username starts with the query, each with its role, photo, and join date, for the developer search |
| `GET /log?before=` | The admin log, newest first, 25 entries a page |
| `GET /users/{username}/badges?lang=` | Every catalog badge for an active player: whether they hold it (`grantedAt`) and whether admins grant it (`grantable`) |
| `POST /users/{username}/badges/{key}`, `…/{key}/revoke` | Grants or revokes an admin-granted badge with a `reason` (saved as `grant_badge` / `revoke_badge` in the admin log); a grant emails the player. `400 badge_not_grantable` for automatic badges, `409 badge_held`, `409 badge_not_held` |

**Moderation.** `POST /api/v1/reports` lets a signed-in player report a `profile`, `photo`,
`comment`, or another player's `achievements` in one game (with `gameSlug` and the `cheating` or
`other` reason; `404` when they have no unlocks there) (`202`, also for a repeated open report;
`400 cannot_report_self`; rate limited).
Everything under `/api/v1/moderation` is for staff: anyone else gets `404`, and the role is read
from the database on every request. Writes need a reason, are rate limited, commit with their audit
entry, and answer `403 moderation_forbidden` when the target isn't allowed.

| Route | Purpose |
|---|---|
| `GET /reports?status=&before=`, `GET /reports/{id}` | The report queue and one report with its target and account summary |
| `POST /reports/{id}/resolve`, `/dismiss` | Closes a report and tells the reporter the outcome |
| `GET /users/{username}` | Account summary for staff, with no email or platform IDs |
| `GET /log/players?before=` | The append-only log of actions on players (accounts, photos, comments, unlocks), newest first |
| `GET /log/games?before=&lang=` | The append-only log of actions on a game's content (`remove_icon`), newest first, with the game and the achievement's title in `lang` (null once deleted) |
| `POST /comments/{id}/remove` | Removes a comment (wall or game page) and emails its author the reason; report reviews include `commentLocation` (thread and page) to open it in context |
| `POST /users/{username}/photo/remove` | Deletes a photo, purges it from the CDN, and emails the reason |
| `POST /users/{username}/mute`, `/unmute` | Mutes until a date, or ends the mute |
| `POST /users/{username}/disable`, `/enable` | Disables an account (ends its sessions and removes its photo) or enables it |
| `PUT /users/{username}/role` | Admin only: changes a role |
| `GET /users/{username}/games` | The games where a player has unlocks, removals, or a block, with unlock, hardcore, and removal counts |
| `GET /users/{username}/games/{slug}?lang=` | A player's unlocks in one game, each with its rarity, `icon`, and session (verified build, platform, toggles, mods, offline, party, softcore reasons), the removal history, and the block |
| `POST /users/{username}/games/{slug}/unlocks/remove` | `mode` (`remove` or `downgrade`) and exactly one scope (`apiKeyNames`, `sessionId`, or `all`), optional `reportId` and `blockGame`: records each unlock in `unlock_removals`, then deletes it or clears its hardcore date, and emails the player. `409 nothing_to_remove` |
| `POST /users/{username}/games/{slug}/removals/{id}/restore` | Puts a removed unlock back, keeping the earliest dates if it was earned again, and emails the player. `409 already_restored` |

| `POST /users/{username}/games/{slug}/block`, `/unblock` | Blocks the player from collecting in the game (the SDK API answers `403 cannot_collect`) or lifts it; both email the player. `409 already_blocked`, `409 not_blocked` |
| `POST /users/{username}/photo/legal-hold` | Admin only, for serious illegal content: preserves a private copy, unpublishes the image, and disables the account without emailing its owner |
| `GET /set-reviews` | Set drafts waiting for review, oldest first (each with `canReview`), and the last decisions |
| `GET /set-reviews/{slug}` | A game's live set beside its draft (with `icons`, as in the portal), its developers, and the set's past decisions |
| `POST /set-reviews/{slug}/approve` | Makes the draft the live set (achievements keep their IDs by `apiKeyName`), publishes it, and raises its revision; with `preview: true` the set stays a preview instead (`approved_preview` in the log). An optional `note` is kept and included in the developers' email. `409 draft_invalid` when the draft breaks the set rules, `409 set_published` for a preview approval of a published set. Publishing a preview set needs the developers' publication request (`409 publication_not_requested`) and an active verified build (`409 no_verified_build`) |
| `POST /set-reviews/{slug}/return` | Sends the draft back with a required `note`, shown to the developers. The live set doesn't change |
| `POST /games/{slug}/achievements/{apiKeyName}/icon/remove` | Takes down a live achievement's icon with a `reason`: every achievement of the game and the draft using it go back to the placeholder, the image can't be uploaded again, the takedown is kept in the games log (`game_moderation_actions`), the files are deleted and purged from the CDN (`cachePurged`), and the developers are emailed the reason. `404` when the achievement has no icon |

Removing, downgrading, and restoring unlocks recalculate the player's medal for the game in the same
transaction (achievements added after it was earned never count against it); when it changed, the
answer's `medal` gives the tier before and after (`from`, `to`, `null` for none). The game detail
includes the current `medal` and when each tier was reached.

Set reviews answer `403 review_forbidden` to the game's developers and to the draft's last editor,
and `409 not_in_review` when no draft is waiting (also when another reviewer decided first). Each
decision is saved with its `set_reviews` entry, and the game's developers are emailed in their
language.

**Device link and connected games** (website side). Signed in (`401 not_signed_in` otherwise). The
link routes are rate limited per session, so codes can't be guessed.

| Route | Purpose |
|---|---|
| `GET /api/v1/link/{code}` | A pending device link by the code the game shows (any case, with or without the dash): the game's slug and title, the device name, and when the code expires. `404 link_invalid`, `410 link_expired` |
| `POST /api/v1/link/{code}/approve`, `/deny` | Approves the link for the signed-in account, or denies it (`204`); the game's next poll gets the player token or `access_denied`. `404 link_invalid`, `410 link_expired` |
| `GET /api/v1/auth/connected-games` | The games linked to the account, one entry per device: game, device name, linked and last used dates |
| `DELETE /api/v1/auth/connected-games/{id}` | Revokes that player token (`204`); the game must be linked again. `404` for anyone else's |

**SDK API** (`/api/sdk/v1`). Called by games through `librecompachievements`, never by the website,
and outside the internal key. [`docs/sdk-protocol.md`](../docs/sdk-protocol.md) is the contract:
every request is signed with the game's key, and the signature, timestamp, and nonce are checked
before the body is read by the endpoint (`401 invalid_signature`, `401 stale_request`,
`401 key_revoked`). SDK versions older than `SdkApi__MinimumSdkVersion` get `426 sdk_outdated`.

| Route | Purpose |
|---|---|
| `POST /link/start` | Starts a device link for `gameId` and `deviceName`: returns the device code, the user code, the link page (`{Site__BaseUrl}/link`), its lifetime, and the poll interval. `404 unknown_game`; a key of another game is `401 invalid_signature`. Rate limited |
| `POST /link/poll` | `200` with `playerToken` (`rca_pt_…`) and the player's username once approved (only once per device code); otherwise `400 authorization_pending`, `400 slow_down`, `400 expired_token`, or `403 access_denied` |
| `DELETE /token` | Revokes the player token in use (`204`); `401 invalid_token` for revoked, unknown, or disabled accounts' tokens, and for tokens of another game |
| `POST /sessions` | Starts a session (`201`) from the build, toggles, mods, optional `partyId`, and `locale`: whether it's hardcore and why not (`softcoreReasons`), the published sets with their achievements (localized), and the player's unlocks. `403 cannot_collect`, `404 unknown_game`, `409 set_not_active` |
| `PATCH /sessions/{id}` | Replaces the reported toggles or mods (`200` with `hardcore` and `softcoreReasons`); hardcore lost is never regained in the session |
| `POST /sessions/{id}/heartbeat` | Keeps the session open and stores its presence (`204`); reopens a session the server closed |
| `POST /sessions/{id}/end` | Ends the session (`204`) |
| `POST /sessions/{id}/unlocks` | Records one unlock (`200`): `result` `unlocked`, `upgraded`, or `already`, `mode` `hardcore` or `softcore` from the session's state, and `medal` when it earned or upgraded the set's completion medal (else `null`). `404 unknown_achievement`, `404 unknown_session`, `409 session_expired` |
| `POST /offline-sessions` | Records a session played offline and its unlocks as softcore (`200`, one result per unlock, a medal earned by the batch on its set's last recorded unlock); sending the same `sessionId` again records nothing new |

Player tokens are stored only as hashes and belong to one player, one game, and one device:
linking the same game again on the same device replaces the earlier token. A session is hardcore
only from a verified build with no assists on (toggles not classified as allowed count as assists)
and only allowed mods. `user_unlocks` holds one row per player and achievement, written with one
atomic upsert, so retries and concurrent requests never duplicate or downgrade an unlock. Every
session and unlock endpoint needs a player who can collect achievements. Sessions whose heartbeats
stopped are closed automatically; expired device links, used nonces, and tokens left unused for a
long time are deleted automatically.

Expired sessions and email links are deleted automatically, and so are email + password
registrations never confirmed before their link expired, and moderation text evidence after 90
days (except legal holds). `lang` is `en`, `es`, or `pt` (default `en`); text without a
translation falls back to English.

### Conventions for all endpoints

- Public endpoints live under `/api/v1`; the game-client SDK uses `/api/sdk/v1`.
- `/api/v1` is called only by the website's server code and requires the shared internal key
  (`401` otherwise).
- Errors are [RFC 9457](https://www.rfc-editor.org/rfc/rfc9457) ProblemDetails
  (`application/problem+json`) with a `traceId`, including `404` and `429`.
- Requests are rate limited; exceeding a limit returns `429` with a `Retry-After` header.
- Request bodies are limited to 1 MB; responses send `X-Content-Type-Options: nosniff` and
  `Referrer-Policy: no-referrer`.
- Logs are structured JSON outside Development.

## Games and achievement sets

Games, sets, and achievements live only in the database: admins create games, and each game's
developers edit it through the developer portal (above). Production keeps the games imported by
the former JSON catalog, managed by the platform until an admin assigns developers. Locally and in
tests, an empty database gets a few **invented** sample games (`SampleGames`); they're never
seeded in Production.

Sets follow [`docs/achievement-system.md`](../docs/achievement-system.md) (`GameRules`): points
1–10, at least one `win_condition`, rarity caps per set, and `progressionStep` on story milestones.
Achievement text is **original**: never official trophy lists or icons. A set changes only through
its draft, which goes live after review; a published `apiKeyName` can't be removed or renamed.

**Achievement icons** (`Portal/AchievementIcons.cs`) are uploaded through the portal and stored in
media storage as `achievement-icons/{gameId}/{hash}-96.webp` and `-256.webp`, named by a hash of the
re-created image, so the URLs never change and stay cached. An `achievement_icons` row records each
upload for its game, written before the files (uploading the same image again restarts its grace
period), and a game can hold only a bounded number of icons at once. Drafts and live achievements point at it by key, and an approval copies the
key to the live achievement (dropping one staff took down meanwhile). `AchievementIconCleanup`
runs every 12 hours and deletes icons that no live achievement and no draft uses any more once they're past
a grace period; icons staff took down keep their row so the image can't come back.

**Where a game's art comes from:**

| `art` on the game | Result |
|---|---|
| With images | Hand-picked: used as is, never fetched |
| `{}` (empty) | Opted out: generated art, never fetched (use it for takedowns or wrong matches) |
| Missing | Picked automatically once after startup through SteamGridDB's API (needs `SteamGridDb__ApiKey`): the best-rated static, safe-for-work cover, hero (3840×1240 when available, since the slider enlarges it), and icon; kept across restarts. A developer setting a new `steamGridDbId` drops picked art, so it's picked again on the next start. Lookups that fail are retried on the next start |

Hand-picked art is a SteamGridDB 600×900 grid (`cover`), a hero (`hero`), and optionally an icon,
each as `{ url, sourceUrl, author }`: the image link on `cdn2.steamgriddb.com`, the asset's page
(`https://www.steamgriddb.com/grid/…`, `/hero/…`, `/icon/…`), and the uploader's name. Images are
never copied into the repository, and logos are never used.

## Performance notes

Chosen for raw performance: Minimal APIs (no MVC), pooled `DbContext`, no-tracking queries by
default, server GC with Dynamic PGO, and ReadyToRun compilation in the container for fast startup.
Native AOT isn't used yet because EF Core's AOT support is still experimental.
