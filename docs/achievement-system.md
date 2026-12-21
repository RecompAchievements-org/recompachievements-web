# Achievement system

How achievements, scores, completion medals, badges, and titles work on RecompAchievements. This is the
reference for players, recomp developers, and contributors; the database schema, the API, and the
`librecompachievements` SDK follow it.

> **Status:** agreed design. Games, sets (see [Preview sets](#preview-sets)), achievements, sessions,
> unlocks, badges, and core-set completion medals are implemented; subsets (and their medals),
> scoring, and titles are not yet.
> Values marked *initial* can be tuned later without changing the model.

## Principles

1. **Hardcore is what counts.** Only hardcore unlocks earn ranking score. Softcore is tracked for
   the player, never ranked.
2. **Developers define value; players define rarity.** Each achievement's points and rarity tier
   are set by its developer and never change on their own; the live share of players who have it
   adds a bonus on top.
3. **Mods are welcome.** Cosmetic and quality-of-life mods keep hardcore on; gameplay-changing mods
   get their own achievement sets.
4. **Unlocks must be earned.** Signed unlocks, verified builds, sanity checks, and moderation protect
   the ranking.
5. **Everything is visible.** Recomps are ports of classic games most players already know, so
   there are no hidden or secret achievements: every title, description, and icon is shown before
   it's unlocked.

## Games and sets

A **game** is one recomp registered on the platform. Its achievements are grouped into **sets**:

```
Game (e.g. Zelda 64: Recompiled)
├── Core set               ← the base game
├── Subset (dlc)           ← official extra content
├── Subset (mod)           ← achievements for a specific mod
├── Subset (randomizer)    ← achievements designed for randomized runs
└── Subset (challenge)     ← extra challenges for the base game
```

- Every game has exactly **one core set** and any number of **subsets**.
- Each subset has a **type** (`dlc`, `mod`, `randomizer`, `challenge`) and declares the **mods and
  settings it requires** (for example, a specific randomizer mod and version).
- Sets are tracked separately: each has its own completion and completion medal.
- A gameplay-changing mod makes **core-set** unlocks softcore; with **its own subset** (and the
  declared requirements met), that subset's unlocks can be hardcore.
- Only a game whose **core set is published** and that has a **verified build** can be released
  to **Ready to Play** by an admin
  (the home page section for recomps already collecting achievements). Withdrawing it changes
  neither the set nor any unlock.

## Achievements

| Field | Meaning |
|---|---|
| Identifier | `api_key_name` (e.g. `BOSS_GASCOIGNE`), the name the SDK sends; it never changes once its set is published, because released games send it |
| Title, description | Shown on the site in English, Spanish, and Portuguese (English is required; missing translations fall back to it) |
| Icon | Optional square image uploaded by the developers (see [Achievement icons](#achievement-icons)); without one, an original placeholder star in the rarity's color |
| **Points** | **1–10**, set by the developer: 1 = easiest, 10 = hardest |
| **Rarity tier** | Set by the developer and fixed: Common, Uncommon, Rare, Epic, Legendary |
| **Kind** | `progression` (required story milestone), `win_condition` (finishing the game), or `standard` |
| Progression step | Optional position in the story (1, 2, 3…), set by the developer. Used by integrity checks; sequence breaks are legitimate and never block an unlock by themselves |

### Rarity tiers and multipliers

| Tier | Multiplier |
|---|---|
| Common | ×1 |
| Uncommon | ×1.5 |
| Rare | ×2 |
| Epic | ×3 |
| Legendary | ×5 |

The tier describes how rare the developer *intends* the achievement to be. It never changes based on
player data; the live data is reflected in the Elo bonus instead.

### Achievement icons

Each achievement can have its own **icon**, uploaded by the game's developers in the developer
portal, one per achievement or many at once (each file named after an achievement's
`api_key_name`). Icons must be original art or art the developers have the rights to: never official
trophy or achievement icons from a game or its platform, which the uploader confirms on every upload.

- **Square.** A PNG, JPEG, or WebP image of another shape is cropped to its centered square. The
  platform never keeps an upload as received: it draws the image again from its pixels (dropping
  all metadata) and stores only square WebP files; small pixel art is enlarged without blurring.
- **Reviewed with the set.** An icon is part of the set draft, so it reaches players only when a
  moderator approves the draft, like the achievement's text.
- **Shown everywhere, never hidden.** Icons appear on the game page, profiles, and moderation pages.
  An achievement the player hasn't unlocked shows its icon dimmed and in grayscale, with a small
  lock.
- **Staff take down.** A moderator or admin can take down a live icon with a reason (for example,
  official trophy art): every achievement of the game using it goes back to the placeholder, the
  image can never be uploaded again for that game, its files are deleted, and the developers are
  emailed. Each takedown is kept in the games moderation log, beside the players one.
- **Cleanup.** Icons that no live achievement and no draft uses any more (replaced, discarded, or
  never saved) are deleted after a grace period.

### Rarity caps and review

To keep developer-assigned tiers honest, each set must respect these caps (*initial*), enforced by
the developer portal:

| Tier | Maximum share of a set's achievements |
|---|---|
| Legendary | 10% |
| Epic | 20% |
| Rare | 30% |
| Uncommon, Common | No limit |

Every new set, and every change to a published set, is **reviewed by a moderator** before it goes
live. Nobody reviews a game they develop or a draft they edited last. The moderator approves the
draft, which becomes the live set (with its revision raised), or returns it with a note; either way
the game's developers are emailed. An approval publishes the set, or, while the set has never been
published, keeps it a **preview** (for a recomp that hasn't integrated the SDK yet). A preview set is
published only when its developers sent the draft with a **publication request** and the game has
a verified build. A published set never goes back to a preview.

### Preview sets

Until a recomp integrates the SDK, its set is shown as a **preview**: a community draft with
original achievement text, labeled on the site as not active and not endorsed by the recomp's
developers. Preview sets show points and rarity tiers but accept no unlocks, so they have no
shares, Elo bonus, or medals.

Admins create games with an empty preview set; a game stays off the public site until its set
has achievements. A game's developers edit its set in the **developer portal** as a **draft**
beside the live set, checked against the rules above (including the rarity caps), and send it for
review; players keep seeing the live set until a moderator approves the draft. A first approval can
make the set a preview, so the game appears on the site before its recomp collects achievements.
Once the set is complete and the recomp integrates the SDK, the developers register its release
build as a verified build and **request publication**: the draft goes to review marked as a
publication request, and the moderator can publish it. Without that request, or without an active
verified build, a preview set can only stay a preview.

A draft can also be written in a spreadsheet and imported as a **CSV file** (UTF-8, comma- or
semicolon-separated, one achievement per row in display order), and exported the same way. The
header names the columns: `apiKeyName`, `kind`, `progressionStep`, `points`, `rarityTier`,
`title_en`, `description_en`, `title_es`, `description_es`, `title_pt`, `description_pt`. `kind`
and `rarityTier` take the values above (`progression`, `win_condition`, `standard`; `common` to
`legendary`); `progressionStep` and the Spanish and Portuguese columns may be empty. An import
replaces the list in the editor, and each achievement keeps the icon it has there (icons aren't
part of the file); it's checked like any other edit when the draft is saved. Once a set is
published, its achievements can be edited but never removed or renamed, since players may have
earned them.

## Hardcore and softcore

A **session** covers one player playing one game, from launch until the game closes. It records the
game's state: the build, the toggles, and the active mods, updated whenever the game reports a
change. Each **unlock** is judged hardcore or softcore from that state at the moment it happens. An
unlock is **hardcore** only if the session **started online** (see
[Offline play and outages](#offline-play-and-outages)) and all of these have held since it started:

1. **Verified build:** the executable's SHA-256 hash is one of the game's official builds registered
   by its developer (per platform: Windows, Linux, macOS).
2. **No assists:** every game toggle the developer classified as an **assist** (infinite health,
   save anywhere, slow motion, level select, cheats) is off. Toggles classified as **allowed**
   (60 fps, widescreen, UI options) don't matter. A toggle the developer hasn't classified counts
   as an assist while it's on.
3. **Allowed mods only:** every active mod (identified by mod ID and version) is on the game's
   **allowlist** of cosmetic and quality-of-life mods, or is required by the subset the achievement
   belongs to.

Otherwise the unlock is **softcore**. Once a session's state breaks a rule, every later unlock in it
is softcore until the game restarts; turning an assist off mid-session doesn't restore hardcore.
Unlocks earned **before** the change stay hardcore.

### Upgrading unlocks

An achievement unlocked in softcore can be **upgraded** by unlocking it again in hardcore.
Upgrades are never retroactive: using no assists later doesn't convert past unlocks.

### Offline play and outages

Achievements are opt-in for players (a recomp offers them as a setting, such as a launcher toggle),
and a game plays the same without them. When they're on, no unlock is lost to a missing connection:

- **Interrupted online session:** if the connection drops or the platform is briefly unavailable
  after a session started online, the SDK keeps each unlock on disk and signs and sends it once the
  connection is back, even after the game restarts. The server judges it from the session's state as usual, so it can still be
  hardcore.
- **Fully offline session:** a game started without a connection records its session and unlocks
  locally and syncs them later. The same applies to unlocks earned before the platform accepted a
  session that started offline and connected later. These unlocks are **softcore**: the platform
  can't verify the build, toggles, or mods of a session it never saw start. They still show on the profile and count toward
  completion, and can be **upgraded** by unlocking them again in an online hardcore session.

Queued unlocks keep the time they were earned and are accepted within limits set by the server;
one unlock per player and achievement still applies.

## Scoring

### Achievement value

```
base value = points × rarity multiplier           (1 to 50)
```

### Elo bonus (hardcore only)

```
share     = hardcore players who unlocked the achievement
            ÷ hardcore players who unlocked at least one achievement in that set
Elo bonus = base value × (1 − share)
```

- The bonus rewards achievements few players actually have, and can never exceed the base value.
- Shares and bonuses are **recalculated nightly**, so a player's score can move as more people play.
- **Minimum sample** (*initial*: 25): until a set has at least 25 hardcore players with one or more
  unlocks, its achievements give **no Elo bonus**.

### Player totals

| Total | Formula | Ranked? |
|---|---|---|
| **Global score** | Σ over **hardcore** unlocks of (base value + Elo bonus) | **Yes**, the site-wide ranking |
| **Softcore total** | Σ over **softcore-only** unlocks of base value (no Elo bonus) | **No**, shown on the profile only |

- Core sets and subsets count the same way.
- When an unlock is upgraded, it moves from the softcore total to the global score.
- Completion medals, badges, and titles **never add points**; points come only from achievements.
- Values are stored with two decimals and displayed rounded to whole numbers.

### Example

An achievement with 5 points and tier Rare (×2) has a base value of **10**.

| Share of the set's hardcore players who have it | Elo bonus | Hardcore value |
|---|---|---|
| 80% | 10 × 0.2 = 2 | **12** |
| 10% | 10 × 0.9 = 9 | **19** |
| 1% | 10 × 0.99 = 9.9 | **19.9** |
| (set below the minimum sample) | 0 | **10** |

In softcore the same achievement is worth **10** in the softcore total, regardless of share.

## Completion medals

Medals reward completing a set. They are for display only and give no points.

### Core set

| Medal | Condition |
|---|---|
| **Silver** | Finished: every `progression` achievement plus at least one `win_condition`, with **at least one of them in softcore** |
| **Gold** | Finished, with **all** of those achievements in hardcore. A Silver becomes Gold as soon as its softcore achievements are upgraded. |
| **Platinum** | **Every** core-set achievement unlocked in hardcore. Awarded automatically with the last one. |

### Subsets

| Medal | Condition |
|---|---|
| **Beaten** | Every achievement in the subset unlocked, at least one of them in softcore |
| **Mastered** | Every achievement in the subset unlocked in hardcore |

Beaten becomes Mastered once the remaining unlocks are upgraded.

### Upgrades and permanence

- A player holds **one medal per set**, at its highest tier reached: Silver → Gold → Platinum, or
  Beaten → Mastered. A tier can be skipped (a fully hardcore first run goes straight to Platinum).
- **Gameplay never downgrades a medal.** Playing afterwards in softcore, with assists, mods, or
  in-game hacks (such as infinite health) doesn't change a medal already earned.
- **Achievements not legitimately earned are the one exception.** That covers unlocks that were
  forged or triggered by hand, and unlocks earned with a **hidden in-game hack** (an assist the game
  reports already makes the unlock softcore). Recomps run on the player's own machine, so verified
  builds make cheating harder but can't rule it out.
- **Removal is a moderator's decision.** Once a moderator confirms a case, they act in one audited
  action on chosen achievements, on every unlock of one session, or on every unlock of the player
  in one game. They either **remove** the unlocks, which takes them and their points out of the
  player's totals, or **downgrade** them to softcore, which keeps the unlock but drops its hardcore
  status. The set's medal is recalculated from what remains: it's lowered, or removed if it no
  longer qualifies. Each removal is recorded as it was, so a moderator can **restore** it, and the
  player is emailed the reason. Automation may assist moderators later.
- **Removed achievements can be earned again** through legitimate play, under the normal rules,
  unless a moderator also **blocks the player from the game**: until the block is lifted, that
  account can't start sessions or send unlocks for it. For repeat or serious cheating, a moderator
  **disables the account**, which blocks all further use while keeping its records.
- **Set changes don't take a medal away.** A player keeps it if achievements are added later. When achievements are added after a medal was earned, the profile can show that new ones
  are available.
- **Profile counters** show Platinum, Gold, and Silver for core sets. Each set counts once, at its
  current tier. A player chooses in Settings the games each card features: **up to four** for
  Platinum and **one** each for Gold and Silver. Their choices come first, in their order, and the
  most recently upgraded games fill the rest of the card. Upgrading a game removes it from the
  lower tier's featured spot.
- **The game is told.** When an unlock earns or upgrades a medal, the SDK's answer to it names the
  new medal, so the game can celebrate it: SDK 1.1.0 and later report it as an event (see
  `docs/sdk-protocol.md`).

### How medals are stored

`user_set_medals` holds each player's current medal per set, and `user_medal_events` is its
append-only history. After a new or upgraded unlock, the server recalculates the set's tier from
`user_unlocks` and saves the unlock, the medal, and the event in **one transaction**. The
recalculation holds a lock on that player's medal for that set until the transaction ends, so
simultaneous unlocks are judged one after the other and the last one always sees the others. A
gameplay recalculation only ever raises the tier; moderator actions use their own audited path.

Each tier's date is when the unlock that completed it was earned; a tier skipped on the way up
keeps no date. `earned_set_revision` records the set's revision when the medal last went up, and
each achievement records the revision that added it (`added_revision`), so achievements added
later never count against a medal a moderator's action recalculates.

Counters and featured games are counted from a player's rows in this table (found by its primary
key), so there are no separate counter columns to drift. The table
has no set kind yet: core sets are the only sets, and the kind (with Beaten and Mastered) arrives
with subsets.

A **moderator removal** runs in one transaction: it records each unlock as it was in
`unlock_removals`, then deletes it from `user_unlocks` (remove) or clears its
`hardcore_unlocked_at` (downgrade), and writes the `moderation_actions` entry. The
same transaction recalculates the set's medal (clearing the dates of tiers no longer held, or
deleting the row) and adds a `moderation` event with the moderator; scores reflect the removal right away, and shares
and Elo bonuses update at the next nightly recalculation. A **restore** puts the recorded unlock
back, keeping the earliest dates if the player has earned it again since, and raises the medal
again if the restored unlock completes a tier.

## Progress counters

Counters such as "32 / 50 feathers" are shown **only inside the game**, which tracks them itself.
The platform never receives or stores progress toward an achievement; it only receives the unlock
once the game decides it is earned.

## Rich presence

Profiles, the player preview on comments, and the home page's Playing Now list show what a player
is doing right now, in green, such as "Lantern Keeper: Playing World 3-2, 4 lives".

- The game sends a **presence key plus values** through the SDK every 30–60 seconds, which also
  serves as the session heartbeat.
- The developer defines a **template** per key in the developer portal (its Presence section), in
  English and optionally Spanish and Portuguese, for example `Playing World {world}, {lives} lives`.
  Each `{name}` is replaced with the value of that name; missing translations fall back to English.
  Templates go live when saved, like toggles and mods. Without a template for the key, or when a
  value the template needs wasn't sent, the line says "Playing <game>".
- Presence is short-lived: a player with no heartbeat for a few minutes is shown as offline.
- Players can hide their presence in Settings (it's shown by default). Hidden players still count,
  without their names, in the number of players in a game and the home page's chart of players
  online over the last 24 hours.

## Playtime

Each session measures **time played online** from its heartbeats: every heartbeat and the end of
the session add the time since the previous one, and a long silence (a sleeping computer, a lost
connection) adds nothing when the session resumes. Sessions played fully offline add no playtime,
since their times come from the player's computer. Profiles, the progress page, and the game page
show a player's total per game, and the home page shows the platform's total hours played.

## Badges, site awards, events, and titles

- **Event awards** come from community events (for example a seasonal marathon) and
  **achievement-of-the-week** challenges: one highlighted achievement per week, earned in hardcore
  during that week.
- Awards add **badges to the profile** and may grant a **title**. They never add points.
- **Badges** recognize what a player does for the community, separately from completing games.
  Their kinds are **awards**, **recognitions**, **site roles**, **events**, and **contributions**.
- Each badge has a fixed **rarity**, on the same five tiers as achievements, set by the level of the
  goal or contribution:

  | Rarity | Level | Example |
  |---|---|---|
  | **Common** | Joining or taking a simple first step | Community member |
  | **Uncommon** | A useful, repeatable contribution | Confirmed bug reports |
  | **Rare** | A sustained role or a notable event result | Translating the site, a seasonal event |
  | **Epic** | A major contribution to the project | Significant SDK work |
  | **Legendary** | An exceptional or foundational contribution | Helping launch the platform |

- Some badges are **awarded automatically**: Community Member (a confirmed email), First Comment,
  Alpha Tester (an account created before the alpha tester period ends on 2027-01-01, which runs
  past the final launch), and the **role badges** Recomp Developer, Moderator, and Administrator,
  which follow the account's current role (a role badge is removed when the role ends). The others
  are **granted by admins**, with a reason, and can be revoked. Badges never expire otherwise.
- A player chooses which badges to feature, in the order they pick: **one to six** in the profile's
  badges card, which also shows the total earned, and **up to three** on the bottom edge of their
  profile photo (none is allowed there). Until they choose, the rarest badges are featured. A
  player with no badges shows an empty state.
- Hovering, tapping, or focusing a badge shows its name, kind, rarity, description, and unlock date.
- **Titles** come from two sources:
  - **Event titles**, earned from events, such as *"2027 Recompgeddon"* or *"Winter 2027 Ice-Recomp"*
  - **Role titles**, granted by the site, such as *Admin*, *Developer*, *Moderator*
- A player chooses **up to three** of their titles to display, in the order they pick, next to
  their nickname in the mini-profile and on their profile page. Choosing none is allowed.

## Integrity

| Layer | Rule |
|---|---|
| **Signed requests** | Every SDK request is signed with the game's secret key; unsigned, altered, stale, or repeated requests are rejected |
| **Integrity checks** | Server-side checks on every unlock that impossible or implausible play is rejected or flagged |
| **Anomaly flags** | Automatic flags for suspicious activity, reviewed by moderators |
| **Reports and moderation** | Players can report profiles, photos, comments, or another player's achievements in a game; moderators review flags and reports and can remove achievements not legitimately earned, with their points and medals, or downgrade them to softcore (audited and restorable), block a player from collecting in one game, or disable accounts for repeat or serious cheating |

## Data model impact

The schema follows from this design. Tables marked *built* exist today with the fields shown;
the rest, and fields marked *later*, arrive with their features.

| Table | Key fields |
|---|---|
| `users` (*built*) | `username` (unique ignoring case), `email` (unique), `email_confirmed`, `discord_id` and `github_id` (each unique), `password_hash` (null until a password is set), `locale`, `is_enabled`, `show_presence` (whether the profile and the home page show what the player is playing), `created_at`, `edited_at` (null until first edited), `last_activity_at`; only enabled accounts with a confirmed email can collect achievements; `role` (`player`, `moderator`, `admin`), `muted_until`, `avatar_key`, `avatar_terms_accepted_at` |
| `comments` (*built*) | `wall_user_id` or `game_id` (exactly one), `author_id`, `body` (plain text, up to 1000 characters), `created_at` (comments on profile walls and game pages) |
| `moderation_reports` (*built*) | `reporter_id`, `reported_user_id`, `target_type` (`profile`, `photo`, `comment`, `achievements`), `target_key`, `reason`, `details`, `snapshot`, `status` (`open`, `resolved`, `dismissed`), `resolved_by_id`, `resolved_at`, `resolution_note`, `created_at`; one open report per reporter and target |
| `forum_categories` (*built*) | `key`, `name` and `description` (localized), `admin_only` (who may start posts), `comments_enabled`, `display_order` |
| `forum_posts` (*built*) | `category_id`, `slug` (unique per category, fixed once published), `title` and `body` (localized Markdown), `status` (`draft`, `published`), `author_id`, `created_at`, `published_at`, `edited_at`, `pinned_at` (set while pinned) |
| `set_reviews` (*built*) | `game_id`, `set_id`, `reviewer_id`, `decision` (`approved`, `approved_preview`, `returned`), `note`, `revision` (the set's revision after the decision), `achievement_count`, `submitted_by_id`, `submitted_at`, `created_at`; append-only log of set review decisions (no foreign keys, so entries outlive what they name) |
| `moderation_actions` (*built*) | `moderator_id`, `target_user_id`, `action`, `report_id`, `reason`, `evidence`, `expires_at`, `created_at`; append-only audit log of staff actions on players |
| `user_sessions` (*built*) | `user_id`, `token_hash`, `last_seen_at`, `expires_at` (website sign-ins, not game sessions) |
| `user_tokens` (*built*) | `user_id`, `purpose` (`confirm_email`, `set_password`), `email`, `token_hash`, `expires_at` (single-use emailed links) |
| `games` (*built*) | `id` (the game's permanent identifier, which the SDK sends; the `slug` can be renamed), `slug`, `title`, `original_platform`, `original_game`, `license`, `platforms`, `summary` (localized), `repo_url`, `featured`, `slider_order` (its place among featured games in the home page slider), `listed_at` (when its core set was first approved, as a preview or published; orders the game lists), `latest_version`, `released_at`, `ready_at` (when an admin released it to Ready to Play; null when it isn't), `credits` (names, each with an optional link, that the game's developers or admins add for contributors without an account), `art` (SteamGridDB cover, hero, and icon links with their pages and artists; hand-picked or picked automatically), `steam_grid_db_id` |
| `game_developers` (*built*) | `game_id`, `user_id`, `added_by_id`, `added_at`; the accounts that develop a game (a link, not a role; a game without one is managed by the platform) |
| `admin_actions` (*built*) | `admin_id`, `action` (`create_game`, `update_game`, `add_developer`, `remove_developer`, `retire_key`), `game_id`, `target_user_id`, `detail`, `reason`, `created_at`; append-only log of the admin area (no foreign keys, so entries outlive what they name) |
| `achievement_sets` (*built*) | `game_id`, `kind` (`core` / `subset`), `status` (`preview`, `published`), `revision` (raised each time a reviewed draft goes live); *later:* `subset_type` (`dlc`, `mod`, `randomizer`, `challenge`), `requirements` |
| `achievement_set_drafts` (*built*) | `set_id` (one draft per set), `achievements` (the next version of the set's achievements, as JSON, each with its optional icon key), `status` (`editing`, `in_review`, `returned`), `review_note`, `updated_by_id`, `updated_at`, `submitted_at`, `publication_requested` (the developers asked to publish a preview set with this draft) |
| `achievements` (*built*) | `set_id`, `api_key_name`, `title` and `description` (localized), `points` (1–10), `rarity_tier`, `kind` (`progression`, `win_condition`, `standard`), `progression_step` (optional), `display_order`, `added_revision` (the set revision whose approval added it), `icon_key` (the approved icon, or null for the placeholder) |
| `achievement_icons` (*built*) | `key` (primary key; names the icon's files and comes from a hash of the image, so the same image always gets the same key), `game_id`, `uploaded_by_id`, `created_at`, `removed_at` (set when staff take it down; the key can't be used again) |
| `game_moderation_actions` (*built*) | `moderator_id`, `game_id`, `action`, `api_key_name`, `detail`, `reason`, `created_at`; append-only log of staff actions on a game's content, such as icon takedowns (`remove_icon`, with the icon's key in `detail`) |
| `game_keys` (*built*) | `game_id`, `key_id` (first 16 hex characters of the key's SHA-256), `ciphertext` (the key, encrypted), `master_key_id`, `created_by_id`, `created_at`, `retired_by_id`, `retired_at`; a game has one active key, or two while one is being replaced |
| `game_builds` (*built*) | `game_id`, `platform` (`windows`, `linux`, `macos`), `arch` (`x86_64`, `arm64`), `sha256`, `label`, `created_at`, `retired_at` (verified builds; retired ones no longer verify until restored; platform, arch, and label can be corrected, and a build no session has used can be deleted; a game whose set is published always keeps at least one active build, so its last one is retired or deleted only after a replacement is registered) |
| `game_toggles` (*built*) | `game_id`, `key`, `classification` (`allowed` / `assist`) |
| `mod_allowlist` (*built*) | `game_id`, `mod_id`, `version` |
| `sdk_link_requests` (*built*) | `device_code_hash`, `user_code`, `game_id`, `game_key_id`, `device_name`, `user_id` (set when the player decides), `status` (`pending`, `approved`, `denied`), `interval_seconds`, `last_polled_at`, `created_at`, `expires_at`; one row per device link in progress, deleted once the game receives the answer or the code expires |
| `sdk_tokens` (*built*) | `user_id`, `game_id`, `token_hash`, `device_name`, `created_at`, `last_used_at`; one player token per player, game, and device (linking the same game again on that device replaces it), listed in Settings as a connected game; revoking deletes it |
| `game_sessions` (*built*) | `user_id`, `game_id`, `sdk_token_id`, `game_key_id` (the key that started it, to see how many players still use an old build), `game_version`, `platform`, `arch`, `build_hash`, `toggles` and `mods` (JSON, the latest state the game reported), `offline` (played without a connection and synced later; its unlocks are softcore; its ID is generated by the SDK), `party_id` (groups the sessions of one co-op run), `softcore_reasons` (why it isn't hardcore: `unverified_build`, `assist_on`, `mod_not_allowed`), `downgraded_at` (when it lost hardcore), `presence_key` and `presence_values` (the latest presence), `started_at`, `last_heartbeat_at`, `ended_at` (set when the game ends it, or by the server when heartbeats stop), `played_seconds` (time played online, measured from heartbeats; zero for offline sessions) |
| `game_presence_templates` (*built*) | `game_id` + `key` (primary key), `text` (localized; `{name}` placeholders for the values the game sends) |
| `user_unlocks` (*built*) | `user_id`, `achievement_id`, `softcore_unlocked_at` (the first unlock of any kind), `hardcore_unlocked_at` (the first hardcore one), `session_id` and `build_hash` (of the session behind the row's latest change); unique on `(user_id, achievement_id)` |
| `unlock_removals` (*built*) | `user_id`, `achievement_id`, `game_id`, `kind` (`remove`, `downgrade`), `softcore_unlocked_at`, `hardcore_unlocked_at`, `session_id`, `build_hash` (the unlock as it was), `moderator_id`, `reason`, `removed_at`, `restored_by_id`, `restored_at`; one row per unlock a moderator removed or downgraded, kept after a restore |
| `game_blocks` (*built*) | `user_id` + `game_id` (primary key), `moderator_id`, `reason`, `created_at`; a player who can't collect achievements in one game until a moderator lifts it (lifting deletes the row; the audit log keeps the history) |
| `sdk_request_nonces` (*built*) | `game_key_id` + `nonce` (primary key), `received_at`; nonces of signed requests already accepted, recorded before the request runs so none can be replayed; old rows are cleaned up |
| `achievement_stats` | `achievement_id`, `hardcore_unlockers`, `share`, `elo_bonus`, `calculated_at` (nightly) |
| `user_set_medals` (*built*) | `user_id` + `set_id` (primary key), `tier` (1 Silver, 2 Gold, 3 Platinum; enforced by a check), `tier_1_at`, `tier_2_at`, `tier_3_at` (when each tier was reached; a skipped tier stays empty), `upgraded_at`, `earned_set_revision`, `featured_position` (1–4 for Platinum, 1 for Gold and Silver; unique per user and tier, null when not chosen); *later, with subsets:* `kind` (`core` / `subset`) and the Beaten and Mastered tiers |
| `user_medal_events` (*built*) | `user_id`, `set_id`, `from_tier` (null when first earned), `to_tier` (null when a moderator's action took it away), `reason` (`earned`, `upgraded`, `moderation`), `session_id`, `actor_id` (the moderator, if any), `created_at`; append-only |
| Badge catalog (*built*, in code) | Not a table: `BadgeCatalog` in the API lists each badge's permanent `key`, `kind` (`award`, `recognition`, `role`, `event`, `contribution`), rarity, whether admins grant it, and its name and description in English, Spanish, and Portuguese |
| `user_badges` (*built*) | `user_id` + `badge_key` (primary key), `granted_at`, `granted_by_id` (the admin, null when awarded automatically), `banner_position` (1–6) and `photo_position` (1–3), each unique per user and null when not featured there |
| `titles`, `user_titles` | Title text (per language), source (`event` / `role`); which titles a user holds, and for up to three of them a display position (1–3) |

## SDK contract (summary)

Recomps integrate through the `librecompachievements` SDK, which calls `/api/sdk/v1`. Its first
integration, and the launch test of this whole design, is **Bloodborne for Linux** (built on
bbport), which also has online co-op. The full protocol, with every request, response, and error, is in
[`sdk-protocol.md`](sdk-protocol.md).

| Operation | Purpose |
|---|---|
| Device link | The player approves the game once on the website with a short code; the game receives a player token for that game only, revocable from Settings |
| Start session | Sends the build hash, toggle states, and active mods; returns whether the session can be hardcore, the game's achievements, and the player's unlocks. Only enabled accounts with a confirmed email can collect achievements |
| Report assist / mod change | Updates the session's state; later unlocks in the run are judged against it |
| Unlock | Signed unlock of one achievement; the server judges it hardcore or softcore from the session's state. Unlocks that can't be sent are queued on disk and retried (see [Offline play and outages](#offline-play-and-outages)) |
| Sync offline session | Sends a session played without a connection, with its state and unlocks, once online; its unlocks are softcore |
| Presence heartbeat | Presence key and values; keeps the session alive |

## Initial values

| Setting | Value |
|---|---|
| Points range | 1–10 |
| Rarity multipliers | ×1, ×1.5, ×2, ×3, ×5 |
| Rarity caps per set | Legendary 10%, Epic 20%, Rare 30% |
| Elo minimum sample | 25 hardcore players in the set |
| Elo recalculation | Nightly |
| Presence heartbeat | Every 30–60 seconds |

## Open questions

To decide when scoring is built:

- **Editing a published set:** if a developer changes an achievement's points or tier (after
  review), are existing unlocks revalued immediately or at the next nightly recalculation?
- **Collections:** a recomp that bundles several games (e.g. the Uncharted collection port) is one
  game with one core set for now, whose win condition is finishing every game. Should each game in
  a collection get its own set, with its own completion medal?
