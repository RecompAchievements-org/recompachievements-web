# RecompAchievements

[![Website](https://img.shields.io/website.svg?url=https%3A%2F%2Frecompachievements.org&label=recompachievements.org)](https://recompachievements.org/)
[![CI](https://img.shields.io/github/actions/workflow/status/RecompAchievements-org/recompachievements-web/ci.yml.svg?branch=develop&label=CI)](https://github.com/RecompAchievements-org/recompachievements-web/actions/workflows/ci.yml)
[![License: AGPL-3.0](https://img.shields.io/badge/license-AGPL--3.0-d73a49.svg)](LICENSE)
[![Stack: .NET 10 | Next.js 16](https://img.shields.io/badge/stack-.NET%2010%20%7C%20Next.js%2016-512bd4.svg)](#architecture)
[![SDK: latest release](https://img.shields.io/github/v/release/RecompAchievements-org/librecompachievements.svg?label=SDK&color=8a2be2)](https://github.com/RecompAchievements-org/librecompachievements)
[![Discord](https://img.shields.io/badge/chat-Discord-5865F2.svg?logo=discord&logoColor=white)](https://discord.gg/8pYJtzvN5j)

**Community-driven achievement tracking for native static recompilations.**

🌐 **[recompachievements.org](https://recompachievements.org/)** · 🐙 [GitHub organization](https://github.com/RecompAchievements-org) · 🎮 [Discord](https://discord.gg/8pYJtzvN5j) · 💬 [Reddit](https://www.reddit.com/user/RecompAchievements/) · ▶️ [YouTube](https://www.youtube.com/@RecompAchievements)

RecompAchievements brings RetroAchievements-style progression, leaderboards, and social profiles to
native PC ports built via **static recompilation** — such as N64, GameCube, PS2, PS3, and PS4
recomp projects (e.g. *Zelda 64: Recompiled*, *Bloodborne for Linux*) — that run outside
traditional emulators.

> **Status: live.** The website and the API run on recompachievements.org, with a game directory,
> player accounts (email and password, Discord, or GitHub) with public profiles, profile photos, and
> comments, community moderation, and a forum for project news. Recomp developers manage their games
> in the developer portal, and the stable SDK API (`/api/sdk/v1`) links games to player accounts and
> records sessions and unlocks, which game pages and profiles show, and players earn badges. Profiles
> and the home page show who is playing right now, with each game's presence text, and playtime. Recomps
> already collecting achievements are highlighted as **Ready to Play**, crediting their developers. Players
> earn **completion medals** from their unlocks; subsets and scores are still previews with sample data. The
> website has no versions: it improves over time.

---

## Why

[RetroAchievements](https://retroachievements.org/) works by reading emulator memory through
`rcheevos`. Static recompilations translate console code into **native x86_64/ARM executables**, so
there is no emulator to hook into — players who prefer native ports (high frame rates, widescreen,
mods) have no achievement tracking.

Recompilations also make something better possible: because developers control the native code, an
achievement can fire from the **exact game function** that matters (e.g. the frame a boss-death
routine runs) instead of watching memory addresses.

## Goals

1. **A standard for recomp achievements.** One lightweight, open SDK any recomp can drop in:
   `rca_unlock(client, "BOSS_GASCOIGNE")`.
2. **A home for players.** Profiles, completion percentages, rarity stats, recent unlocks, live
   "currently playing" presence and playtime, and (later) leaderboards.
3. **Tools for recomp developers.** A portal to register a recomp, define achievement sets, and
   manage API keys.
4. **Mod-friendly by design.** Support quality-of-life mods and randomizers, with a hardcore mode
   tied to verified builds for players who want it.
5. **Open and trustworthy.** Fully open-source platform; security comes from cryptographic signing,
   not obscurity.

## Reference recomp: Bloodborne for Linux (🩸)

[Bloodborne for Linux](https://github.com/ayozetr/bloodborne_linux), the native Linux and Steam Deck
port of *Bloodborne* built on bbport, is the recomp the platform and the SDK were designed around,
as a typical one. Like every recomp, its developers integrate the SDK themselves, following the SDK's
[integration guide](https://github.com/RecompAchievements-org/librecompachievements/blob/main/docs/integrating.md).

What that means for design decisions:

- The SDK must build into a C++ project on Linux and the Steam Deck, and on Windows for the many
  recomps that ship there too.
- Bloodborne for Linux is licensed under GPL-3.0 and builds on bbport (GPL-2.0), so the SDK must stay
  usable from GPL code (its MIT option allows GPL-2.0 too; Apache-2.0 alone would not).
- Bloodborne for Linux has online co-op (including Seamless Co-op), so co-op achievements and
  sessions with other players are first-class cases, not edge cases.
- Players switch achievements on from the launcher (opt-in), and the game plays the same without
  them.
- Players often play offline (on the Steam Deck, for example), so the SDK queues unlocks on disk
  and sends them later: unlocks from an interrupted online session can stay hardcore, and unlocks
  from a fully offline session sync as softcore.

## Ecosystem

| Repository | Visibility | Purpose | License |
|---|---|---|---|
| **recompachievements-web** (this repo) | Public | Website, REST API, database migrations | AGPL-3.0 |
| [`librecompachievements`](https://github.com/RecompAchievements-org/librecompachievements) | Public | C/C++ client SDK embedded in recomps | MIT / Apache-2.0 (MIT keeps it usable from GPL-2.0 recomps) |
| `api-docs` | Public (planned) | OpenAPI specs for bots, overlays, Steam Deck plugins | — |
| `infra` | Private | Deployment configuration | — |

## Architecture

```
 ┌────────────────────┐   HMAC-signed    ┌──────────────────────┐      ┌──────────────┐
 │ Recomp executable  │  /api/sdk/v1/*   │                      │─────▶│ PostgreSQL   │
 │ + librecompachieve │ ───────────────▶ │     Backend API      │      └──────────────┘
 └────────────────────┘                  │ (.NET 10, EF Core)   │      ┌──────────────┐
                                         │                      │─────▶│ Redis (later)│
 ┌────────────────────┐   /api/v1/*      │                      │      └──────────────┘
 │ Next.js frontend   │ ───────────────▶ │                      │      ┌──────────────┐
 │ (SSR, OG embeds)   │                  └──────────────────────┘      │ Media storage│
 └────────────────────┘                                                │ (photos, CDN)│
          ▲  browsers, Discord embeds          ▲  community bots       └──────────────┘
```

| Layer | Technology | Why |
|---|---|---|
| Frontend | Next.js 16 (App Router) · React 19 · TypeScript · Tailwind CSS v4 | Server rendering for SEO and Discord/OpenGraph embeds; English, Spanish, and Portuguese (Brazil) |
| Backend API | .NET 10 (LTS) · ASP.NET Core Minimal APIs · EF Core | Raw performance for the high-frequency SDK telemetry API; strong typing; built-in OpenAPI |
| Database | PostgreSQL 17 | Relational integrity; unique constraints prevent duplicate unlocks |
| Cache / rate limit | Redis (or Valkey), added when needed | Cross-instance rate limits and cached rarity (in-memory rate limiting until then; live presence reads PostgreSQL sessions) |
| Media storage | S3-compatible object storage behind a CDN | Player profile photos and achievement icons, processed by the API and served from a separate media address |
| Hosting (frontend) | Vercel | First-party support for Next.js 16 features (proxy, Cache Components, partial prerendering); preview deploy per PR |

### API surfaces

- **Public & web API — `/api/v1/...`**: called by the website's server with its internal key;
  signed-in visitors are identified by an opaque session token that the website keeps in an
  HttpOnly cookie (the browser never calls the API). API keys for community tools come later.
  e.g. `GET /api/v1/games/{slug}`, `POST /api/v1/auth/sign-in`, `GET /api/v1/auth/me`,
  `GET /api/v1/games/ready` (the Ready to Play games, with their credits),
  `GET /api/v1/presence` (who is playing now), `GET /api/v1/presence/history` (players online over
  the last 24 hours), `GET /api/v1/users/{username}/progress` (a player's completion, medals, and
  recent achievements), and
  `GET /api/v1/stats` (platform totals).
- **Game client / SDK API — `/api/sdk/v1/...`** (live at `https://api.recompachievements.org`):
  called only by the SDK. Every request is signed with the game's key; players link a game once with a short code
  approved on the website (`/link`), which gives the game a player token for that game only.
  - `POST /link/start`, `POST /link/poll` — the device link; `DELETE /token` signs the game out.
  - `POST /sessions` — records the executable's build hash, toggles, and active mods, and returns
    whether the session can be hardcore, the achievements, and the player's unlocks.
  - `POST /sessions/{id}/unlocks` — records an unlock after server-side integrity checks, and says
    when it earned or upgraded the set's medal;
    `PATCH /sessions/{id}`, `…/heartbeat`, and `…/end` report changes, presence, and the end.
  - `POST /offline-sessions` — syncs a session played without a connection (softcore).

  The full contract is in [`docs/sdk-protocol.md`](docs/sdk-protocol.md).

Both APIs are versioned in the path. Once a version is in use by released recomps or community
tools, breaking changes go to a new version and the old one stays supported until it is retired with
a published notice.

### Achievements, scoring, and data model

Achievements belong to **sets** (a core set per game plus DLC, mod, randomizer, and challenge
subsets). Each has developer-set **points** (1–10) and a fixed **rarity tier**; only **hardcore**
unlocks (a session started online, verified build, no assists, allowlisted mods) count toward the
**global score**, which adds a nightly-recalculated **Elo bonus** for achievements few players have. Core sets award **Silver,
Gold, and Platinum** medals; subsets award **Beaten** and **Mastered**. Medals can be upgraded but
never downgraded by gameplay, even when playing later with in-game hacks. If achievements weren't
legitimately earned (forged unlocks, or earned with a hidden hack), a moderator can remove them,
which also removes their points and lowers or removes the medal. Removed achievements can be earned
again legitimately; repeat or serious cheaters have their accounts disabled. Medals are awarded with
the unlock that earns them (`user_set_medals`, with their history in `user_medal_events`), and
players choose in Settings which games each medal card on their profile features.

Games and their achievement sets live in the platform's database. Admins create games and choose
which are **featured** on the homepage; each game's developers manage it in the **developer
portal**: its details (latest version, release date, repository), its achievement set (edited as a
draft, or imported from and exported to a CSV file, and reviewed by a moderator before it goes
live), an optional square **icon** per achievement (uploaded one by one, or many at once matched by
file name, and reviewed with the draft; locked achievements show it dimmed with a lock), verified
builds, toggles, allowed mods,
and game keys. A **preview set** (original achievement text) is shown but accepts no unlocks; a
**published** set accepts them. Developers **request publication** when the set is complete, the
recomp has integrated the SDK, and its release build is registered as a verified build. A published
game always keeps at least one verified build: a new one is registered before the last is retired.

Once a game's set is published, it has a verified build, and the recomp is collecting achievements,
an admin **releases it to Ready to Play** (`ready_at`): it's highlighted on the home page and marked as verified across the
site. Admins can withdraw it again; both are recorded in the admin log, and neither touches the set
or anyone's unlocks. Every game page **credits** the people behind the recomp: its developer
accounts, plus names (with an optional link) that the game's developers or admins add for contributors without an account,
such as upstream authors (`credits`).

The full design, including the data model and the SDK operations, is in
[`docs/achievement-system.md`](docs/achievement-system.md); the SDK's protocol is in
[`docs/sdk-protocol.md`](docs/sdk-protocol.md).

### Accounts

A player account can be identified by up to three things, each unique: an **email**, a **Discord
ID**, and a **GitHub ID**. People sign up with email and password (confirmed by email) or with
Discord or GitHub; the other methods can be connected later from Settings.

- **Only accounts with a confirmed email can collect achievements.** A Discord/GitHub sign-up uses
  the platform's verified email when it gives one (and no other account has it); otherwise the
  account starts without an email, and the player adds and confirms one through our own email.
- Only the platform's ID finds an account; emails never link or merge accounts. Connecting a
  platform never changes the account email.
- Signing in with email needs a confirmed email and a password. Accounts created through Discord or
  GitHub get their first password through the emailed "set or reset your password" link.
- Every account created before `AlphaPhase:EndsAt` gets an **Alpha Tester** badge: the alpha and
  the first weeks after the final launch (including the accounts made from the earlier alpha
  sign-up list, whose confirmed sign-ups became accounts before the list was deleted). It's
  awarded automatically only; admins can't grant or revoke it.
- **Badges** recognize what a player does for the community. The platform awards some by itself
  (Community Member, First Comment, Alpha Tester until `AlphaPhase:EndsAt`, and the Recomp
  Developer, Moderator, and Administrator role badges, which follow the current role); admins
  grant the rest from
  `/admin/badges`, with a reason in the admin log and an email to the player. Players choose in
  Settings which badges their profile features (up to six on the badges card and three on the
  photo; the rarest until they choose). The catalog, with each badge's text in English, Spanish,
  and Portuguese, lives in the API's code (`BadgeCatalog`); `user_badges` records who holds what.
- Every player has a **public profile** at `/account/<username>` with a comment **wall**. Anyone
  can read it; accounts with a confirmed email can post; a comment's author or the wall's owner can
  delete it. The owner is emailed about new comments (one email for a burst), unless they turn it
  off in Settings. Profiles show only the username, join date, last active day, score fields,
  playtime per game, what the player is playing right now (unless they turn it off in Settings), and
  a **Moderator** or **Admin** role for staff accounts, and stay out of search engines for now. Email and sign-in details live in private Settings.
- An account can be **disabled** without deleting it: it can't sign in or use its sessions or
  emailed links, and its email and platform IDs stay reserved.
- Established accounts with a confirmed email can upload a **profile photo**, confirming they may
  use the image. The API re-creates every upload as a square WebP without metadata.

Data: `users` (username, email, confirmation, Discord and GitHub IDs, password hash, enabled flag,
role, mute end, profile photo, whether presence is shown, created, edited, and last activity dates), `user_sessions`
(hashed session tokens), `user_tokens` (hashed single-use email links), `comments`
(plain-text comments on profile walls and game pages), `moderation_reports`, the append-only
`moderation_actions` audit log of actions on players, the `game_moderation_actions` log of actions on a
game's content (such as icon takedowns), `unlock_removals` and `game_blocks` for achievement moderation, and
`subscriptions` (what each account follows for email notifications, starting with its own wall).
The forum uses `forum_categories` (each decides who may post and whether posts take comments) and
`forum_posts` (Markdown text in English with optional Spanish and Portuguese). Endpoints are listed
in [`backend/README.md`](backend/README.md#endpoints).

### Community moderation

Photos and comments are public as soon as they're posted. Signed-in players can **report** a
profile, photo, comment, or another player's achievements in a game, and **moderators** review the
queue. They can remove content, **mute**
an account (no comments or photo changes until a set date, but it can still earn achievements), or
disable it. Each decision needs a reason, is recorded in an audit log, and is emailed to the player
with how to appeal. **Admins** also manage roles. Copyright complaints use notice and takedown:
valid requests to `contact@recompachievements.org` are handled within 5 business days, and repeat
infringers are disabled. The public rules are at `/rules`.

Moderators also handle **achievements not legitimately earned**: from a player's account review
they open one game's unlocks, each with its session (build, platform, toggles, mods, offline,
party), and remove chosen unlocks, one session's, or all of them, or downgrade them to softcore.
They can also block the player from collecting in that game. Every removal is audited, emailed to
the player with the reason, and can be restored.

Moderators also **review achievement sets**: a new set, or a change to a published one, goes live
only once a moderator who doesn't develop the game approves it; otherwise it goes back to its
developers with a note. Until a set is first published, the moderator can approve it as a
**preview**: the game shows on the site, but its achievements can't be earned. A preview set is
published only when its developers requested publication with the draft and the game has a
verified build. Moderators can also **take down** a live achievement icon (for example, official
trophy art) with a reason: the achievement goes back to the placeholder, the image can't be
uploaded again, and the developers are emailed.

### Website pages

| Route | Page |
|---|---|
| `/` | Home: a call to action (Create Your Account, shown only when signed out), Community Stats as a strip under the hero (live games and achievements, players, hardcore and softcore unlocks, hours played, each with an icon; refreshed hourly), featured recomps slider (full-bleed banners that crossfade, with progress bars; a Ready to Play game's banner shows the verified mark in its top-right corner, explained on hover or tap), Playing Now (how many players are in a game, up to 20 of them with what they're doing in a scrolling list with profile previews, and a chart of players online over the last 24 hours with its now, peak, average, and low, and each bar's count on hover or tap; refreshed every minute), Ready to Play (the 20 most recent recomps released to it, newest first, as poster cards with each game's cover art that scroll sideways like Latest News, each crediting its developers and contributors; hidden while there are none), games (the first six in the platform's list order: Ready to Play games, most recently released first, then published games, then preview ones, each most recently made public first; ready ones carry the verified mark), and Latest News at the bottom (the news category's pinned and five most recent posts, as cards that scroll sideways, under a title that opens the News forum). On narrower screens, the header's Games, Forum, and GitHub links move into a menu button |
| `/sign-up`, `/sign-in` | Create an account or sign in: email and password, Discord, or GitHub |
| `/confirm-email` | Confirms an account email with the emailed link |
| `/forgot-password`, `/reset-password` | Set or reset a password through an emailed link |
| `/welcome` | After a Discord/GitHub sign-up: shows the account email (or that there is none yet) and picks the username |
| `/account` | Sends signed-in players to their own profile |
| `/account/[username]` | Public player profile: a compact badges card (one to six featured, with the total earned; up to three also shown on the photo's bottom edge), Platinum, Gold, and Silver medal counters (up to four featured Platinum games, one each for Gold and Silver, chosen in Settings or else the most recent), last game played with its playtime, last achievements earned, completion with playtime and medal per game, and subsets earned (Mastered and Beaten); subsets are labeled sample data for now. All of it sits beside a card with the username on top, a green line saying what the player is playing right now, photo, points, Elo, ranking, last activity, member since, and the progress, settings, and report buttons at the bottom; full-width comment wall below |
| `/account/settings` | Private settings: profile information, account standing (mutes), profile photo, featured badges and medals, email, email notifications, privacy (show what you're playing), connected platforms, password, sign out |
| `/account/messages` | Placeholder for messages between players (future feature) |
| `/progress/[username]` | Public completion progress of a player: average completion, achievements unlocked, and points (tinted tiles with icons, like the home stats), and every game played with its playtime, most recent first |
| `/privacy` | Privacy notice |
| `/content-policy` | What the site hosts, image sources, and removal requests |
| `/rules` | Community rules: allowed content, copyright, reports, consequences, and appeals |
| `/forum` | Forum home: each category with its pinned posts and five most recent posts; `/forum/news` lists official announcements (admins post, no comments), and `/forum/news/[slug]` shows one post. Admins write and edit posts at `/forum/news/new` and `/forum/news/[slug]/edit` |
| `/moderation` | Staff only: report queue, report and account reviews, a player's unlocks in one game (`/moderation/users/[username]/games/[slug]`: remove, downgrade, restore, block, with the player's medal and how each action changed it), achievement set reviews (`/moderation/sets`, with icon takedowns), and the audit log (`/moderation/log`), split into players and games (`?category=games`) |
| `/admin` | Admins only: create games, edit their name, place in the featured slider, and art, and their credits (which the game's developers can also edit), release a game with a published set and a verified build to Ready to Play or withdraw it, choose their developers, retire any game's key, grant and revoke badges (`/admin/badges`), and the admin log |
| `/games` | Game directory, in the same order as the home page's games, with a filter for All Games or only Ready to Play ones (`?show=ready`, with a count on each) |
| `/games/[slug]` | Game detail — a Ready to Play pill for released games, "Made By" credits (developer accounts and other contributors), achievements with their icons, points, rarity (with the signed-in player's unlocks, medal, and playtime; once they have one, locked achievements fold into a closed dropdown), and saved player comments |
| `/dev` | Developer portal — a game's developers manage its details (including credits for contributors without an account), achievement set and its icons, builds, toggles, mods, presence text, and keys |

The site is available in **English** (unprefixed URLs), **Spanish** (`/es/...`), and **Portuguese,
Brazil** (`/pt/...`). See [`frontend/README.md`](frontend/README.md#internationalization).

## Repository structure

```
recompachievements-web/
├── .agents/            # Reviewed agent skills and their Python requirements (see .agents/skills/README.md)
├── .github/workflows/   # CI (ci.yml): backend and frontend checks on every PR, summarized as "CI result"
├── frontend/            # Next.js 16 website (see frontend/README.md)
├── backend/             # .NET 10 REST API (see backend/README.md)
├── docker-compose.yml   # Local PostgreSQL 17 for development
├── docs/                # Design docs (achievement-system.md, sdk-protocol.md)
├── AGENTS.md            # Rules for AI coding agents
├── SECURITY.md          # How to report vulnerabilities
└── LICENSE              # AGPL-3.0
```

## Getting started

Requirements: **Node.js 20.9+** (developed on Node 24) and npm; **.NET 10 SDK** and **Docker**
for the backend.

```bash
# Website
cd frontend
npm install
cp .env.example .env.local   # local API address, internal key, and test human-check keys
npm run dev                  # http://localhost:3000

# Database + API (from the repository root)
docker compose up -d         # PostgreSQL 17 on localhost:5432
dotnet watch --no-hot-reload --project backend/src/RecompAchievements.Api   # http://localhost:5080, restarts on changes
```

Under `npm run dev`, a **Dev Menu** button in the bottom-right corner switches mock data on for live
presence, community stats, achievement progress, playtime, news posts, and Ready to Play games, to check those layouts without running a game; it doesn't
exist in production builds.

More commands (tests, migrations, Docker image) are in [`frontend/README.md`](frontend/README.md)
and [`backend/README.md`](backend/README.md).

## Deployment

The website is live at **[recompachievements.org](https://recompachievements.org/)**, hosted on
Vercel:

- Every merge to `main` deploys to production.
- Every pull request gets a preview deployment.
- The Vercel project builds the `frontend/` folder with the default Next.js settings.

The API runs as a container built from `backend/` (its `Dockerfile`), deploys from `main`, and
applies pending database migrations at startup.

Account, DNS, and email configuration are kept outside this repository.

## Roadmap

- [x] Project setup and Next.js scaffold
- [x] Website live on recompachievements.org (Vercel), with robots.txt, sitemap, and social preview images
- [x] Frontend foundations: design system, layout, and English/Spanish/Portuguese translations
- [x] Backend foundations: .NET 10 API, PostgreSQL, integration tests, container image, and CI
- [x] Alpha tester sign-up: the first end-to-end feature, with the API deployed
- [x] Game directory and game pages backed by the API, with preview achievement sets
- [x] Accounts and sign-in: email and password, Discord, and GitHub, with the confirmed email
  required to collect achievements
- [x] Public player profiles with comment walls (scores are placeholders until real unlocks exist)
- [x] Profile photos and community moderation: reports, roles, content removal, mutes, disabled
  accounts, an audit log, and public community rules
- [x] Saved game comments, sharing the wall's rules, reports, and moderation
- [x] Forum with an admin-only News category and the Alpha v1.0 announcement
- [x] Developer portal: it **replaced the JSON game catalog**, so games and achievements are
  stored only in PostgreSQL. Developers manage details, set drafts, builds, toggles, mods, and game
  keys; admins create games, choose their developers, and can retire any game's key, with every
  change in an admin log; moderators approve or return each set draft before it goes live
- [x] SDK API (`/api/sdk/v1`, live at `https://api.recompachievements.org`): signed requests, the
  device link (the Link a Game page, and Connected games in Settings), sessions, unlocks (hardcore
  and softcore), and offline sessions, with real unlocks on game pages and profiles
- [x] [`librecompachievements`](https://github.com/RecompAchievements-org/librecompachievements)
  C/C++ SDK, stable since 1.0.0, with its integration guide and API reference
- [x] Final launch: the website and the SDK API out of alpha (accounts created during the alpha
  keep an Alpha tester badge)
- [ ] First recomps shipping achievements, integrated by their own developers with the SDK's guide
- [x] Moderator tools for achievements not legitimately earned: reports, removing or downgrading
  unlocks (by achievement, session, or game), restoring them, and blocking a player from a game
- [ ] An automated bot that flags suspicious unlocks for moderators
- [x] Badges: automatic and admin-granted, featured by each player from Settings
- [x] Live presence: who is playing now on profiles and the home page, with presence text developers
  write in the portal, playtime, players online over the last 24 hours, and community stats
- [x] Ready to Play: admins release recomps with a published set and a verified build to a home
  page section, with credits for each game's developers and contributors; developers request
  publication of a preview set once it's complete and the SDK is integrated
- [x] Completion medals: Silver, Gold, and Platinum for core sets, earned from real unlocks,
  recalculated by moderator actions, featured by each player from Settings, and announced in game
  by SDK 1.1.0
- [x] Achievement icons: developers upload a square icon per achievement (one by one or in bulk),
  reviewed with the set, shown dimmed with a lock until unlocked, and taken down by staff when needed
- [ ] Leaderboards and the public API docs

## Legal & content policy

RecompAchievements tracks **achievement definitions and player progress only**. It does **not**
host or link to game binaries, ROMs, or recompiled executables, and it never uses game logos or
official trophy icons. Achievement text is original, and achievement icons are original or the
developers' own: they confirm it on every upload, and moderators review them with the set. Game art (covers, backgrounds, icons) comes
from [SteamGridDB](https://www.steamgriddb.com/), chosen by hand or picked from its top-rated
images through its official API, loaded from its servers rather than stored here, and credited on each game page with the artist and a link; it is used only to
identify the game. Games without art get generated artwork.

All trademarks belong to their respective owners. RecompAchievements is not affiliated with any game
publisher, platform holder, or with RetroAchievements.

If you believe content on the platform infringes your rights, contact
[contact@recompachievements.org](mailto:contact@recompachievements.org); valid requests are
handled within 5 business days. Profile photos are uploaded by players, and achievement icons by
each game's developers, who confirm they may use them; repeat infringers are disabled. The full policy is on the website's
[content policy](https://recompachievements.org/content-policy) and
[community rules](https://recompachievements.org/rules) pages.

## Contributing

The project is in its early stages. Issues and ideas are welcome. Before opening a pull request,
please open an issue to discuss larger changes. Write code, comments, docs, and commit messages in
English, and update any documentation your change affects in the same pull request. AI-assisted
contributions should follow [`AGENTS.md`](AGENTS.md).

**On AI assistance:** AI tools are used in the development of this project. Every change is
reviewed and committed by a human maintainer, and only people are credited as contributors.

## Contact

- **General questions, recomp developer partnerships, press:**
  [contact@recompachievements.org](mailto:contact@recompachievements.org)
- **Security vulnerabilities:** please **do not** open a public issue — see
  [`SECURITY.md`](SECURITY.md).
- **Bugs and feature requests:** [GitHub Issues](https://github.com/RecompAchievements-org/recompachievements-web/issues)
- **Community chat:** [our Discord server](https://discord.gg/8pYJtzvN5j)
- **News and announcements:** [u/RecompAchievements on Reddit](https://www.reddit.com/user/RecompAchievements/)
  and [@RecompAchievements on YouTube](https://www.youtube.com/@RecompAchievements)

## License

[GNU Affero General Public License v3.0](LICENSE). If you run a modified version of this platform
as a network service, you must make your source code available to its users.
