<!-- BEGIN:nextjs-agent-rules -->

## This is NOT the Next.js you know

This version has breaking changes — APIs, conventions, and file structure may all differ from your training data. Read the relevant guide in `node_modules/next/dist/docs/` (resolved from this file's directory; in monorepos the `next` package may not be visible from the repo root) before writing any code. Heed deprecation notices.

This block is written and re-added by `next dev` — verify at `node_modules/next/dist/server/lib/generate-agent-files.js`. Removing it from a diff only re-creates the uncommitted change; committing it with your work keeps the tree clean.

<!-- END:nextjs-agent-rules -->

## Frontend rules

Stack: Next.js 16 (App Router, Turbopack, Cache Components + Partial Prefetching enabled),
React 19, TypeScript (strict), Tailwind CSS v4 (CSS-first config in `src/app/globals.css`).

### Commands (run from `frontend/`)

- `npm run dev` — local dev server
- `npm run lint` — ESLint; must pass
- `npm run build` — production build; must pass before a task is done

### Rendering & data

- **Server Components by default.** Add `"use client"` only to leaf components that need state,
  effects, or browser APIs. Never put `"use client"` on a page or layout.
- **All data access goes through `src/lib/api/`.** Pages and components never call `fetch` on the
  backend directly. That layer calls the .NET API (`backend/`) from server code only, using a
  server-only base URL environment variable; the browser never talks to the API. Features are
  built end to end (database → API → page), so there is no mock-data layer. The exceptions, by
  the owner's request, are `components/progress/sampleProgress.ts` (subsets on public
  profiles), which must stay labeled "sample data" on screen, with those pages `noindex`, and is
  deleted when real data exists; and the local developer menu (`lib/devtools/`,
  `components/devtools/`), whose mocks replace API data only under `next dev`. Every devtools
  check goes through `devToolsEnabled` (NODE_ENV, inlined at build time), so a production build
  never reads its cookie, renders the menu, or accepts its action. New mocks hook into
  `lib/api/` the same way: an uncached wrapper that returns the mock, or the real data when the
  option is off.
- `src/lib/api/client.ts` (`apiPost`, typed `ApiResult`, ProblemDetails) is the only place that
  attaches the website's API credentials and request context. Every file under `src/lib/api/` starts
  with `import "server-only"`.
- Forms post to **Server Actions** (`actions.ts` next to the page) and use `useActionState` in a
  small client component. Actions receive the locale as a hidden field (root params aren't
  available there), return error **codes** that the client translates, and never return secrets.
  The one exception is a newly issued game key, which the developer portal shows once and keeps
  only in client state; never log it, cache it, or put it in a URL.
  Validate on the server even when the input has native constraints.
- Mutations triggered by emailed links happen on a button press (POST), never on page load.
- Forms that send email to a typed address (account sign-up, forgot-password)
  include a human-verification challenge (`HumanCheck`, or `HumanCheckSubmit` in account forms).
  Its token must be verified on the server (`verifyHumanToken` in `src/lib/turnstile.ts`) with
  that form's action name before the API is called; never skip or weaken that check, and keep it
  failing closed when its secret is missing.
- **Caching uses `"use cache"`** in data functions, always paired with `cacheLife(...)`, and
  `cacheTag(...)` where the data can be invalidated (e.g. `game:${slug}`). Do not use the legacy
  `fetch` `next: { revalidate }` options or `export const revalidate`.
- Wrap slow or per-user sections in `<Suspense>` with a skeleton fallback so the shell streams.
  Every skeleton **matches the real layout**: same grid, padding, aspect ratios, and line heights,
  built from `ui/Skeleton` (`Skeleton` blocks, `SkeletonText` lines that take the real text's
  classes), so nothing shifts when the content arrives. Keep a component's skeleton next to it
  (`GameCardSkeleton` in `GameCard.tsx`) and update both together. Images fade in over a
  `Skeleton` once loaded (`FadeInImage`, used by `GameArt` and `GameBackdrop`), so they never pop in.
- **The build never needs the API.** Components that render API data call `await connection()`
  first and sit inside `<Suspense>`; the cached data function makes later requests instant. Pages
  with params the build doesn't list (`/games/[slug]`) read `params` inside `<Suspense>` too, and
  anything in the shared layout that reads the URL (`LocaleSwitcher`) has its own boundary.
- Mutations (forms, settings, dev portal) use **Server Actions**, validated on the server.
- Secrets and backend URLs are read only in server code. Only `NEXT_PUBLIC_*` vars reach the client.

### Accounts and sessions

- The session token, the pending Discord/GitHub sign-up, the OAuth `state`/PKCE verifier, and the
  email offer live only in HttpOnly cookies managed by `src/lib/auth/session.ts`. Nothing else
  reads or writes them, and they are never passed to Client Components or put in URLs.
- Read the signed-in account with `getCurrentAccount()` (deduplicated per request) inside
  `<Suspense>`; never outside a boundary, or the page stops being prerendered. Pages that need a
  signed-in visitor redirect to `/sign-in` from inside that boundary.
- Calls made for a visitor use `apiSend` with `visitor()` (session and IP); never cache them.
- `/auth/callback/[provider]` must keep checking the returned `state` against the saved flow
  before sending the code to the API, and each flow is used once (`takeOAuthFlow`).
- The welcome step reads the pending sign-up from its cookie, never from the form.
- Forms that create or replace a password (sign-up, reset) use `NewPasswordFields`: it asks twice
  and shows live whether the two match, and the server still compares them
  (`checkPasswordConfirmation`); the repeated value is never sent to the API. Sign-in asks once.
- Account forms use `EmailField` and `UsernameField` (`components/auth/LiveFields.tsx`) for live
  feedback: format as you type (problems shown after leaving the field, or at once for characters
  that are never allowed) and, for usernames, availability checked after a short pause. Feedback
  lines use the shared `FieldStatus`, which takes no space until it has something to say. The
  server always validates again on submit.
- Account error codes come from the API's `code` field; the list is `AuthError` in
  `src/lib/auth/forms.ts`, translated from `auth.errors`. Add new codes in both places.
- Account pages are `noindex` and stay out of `publicPaths`, including public profiles for now.
- `/account/[username]` is public: it renders only `getPublicPlayer` data and never passes the
  `/me` account to its UI. Anything private belongs in `/account/settings`. A new page directly
  under `/account` must also be added to the API's reserved usernames.
- Profile photos render through `ProfilePhoto` with `unoptimized`, so removed images keep no copy in
  the image cache. Uploads go through the Settings Server Action; the API is what validates them.
- Achievement icons render only through `AchievementIcon` (`components/game/`), also `unoptimized`;
  never draw a ★ or an icon image elsewhere. Uploads go through `uploadAchievementIconAction` in
  `dev/actions.ts`, and only the key it returns is kept in the draft.
- `/moderation` pages call `requireStaff()` inside `<Suspense>` and are `noindex`. That guard only
  hides the page; every permission is enforced by the API. Report reasons live in
  `lib/moderationVocabulary.ts` so client components can use them (`lib/api/` is server-only). New comment sections offer `ReportButton`
  once their comments are saved.
- Forum posts render only through `components/forum/Markdown.tsx` (headings, paragraphs, lists,
  bold, italic, code, and links to `https://` or site paths). Never render post text as HTML or
  add a Markdown library without asking. The editor preview uses the same renderer.
- Comment UI is shared through `components/comments/CommentThread.tsx` and always renders plain
  text. Every comment section, including future ones, uses it, so each comment shows its author
  column (`CommentAuthor`: photo with profile preview, username, join date). A muted viewer gets
  `blockedNotice` instead of the composer in every section; the API refuses their posts too. Saved threads (walls and game
  pages) use `SavedComments` with a `CommentThreadRef` and show one numbered page at a time
  (`CommentPagination`, `?commentsPage=`; posting returns to page 1, a page past the end redirects
  to the last); reads and writes go through
  `lib/api/comments.ts`, are per visitor, and are never cached.

### Internationalization

Locales: `en` (default, no URL prefix), `es` (`/es/...`), `pt` (Brazilian Portuguese, `/pt/...`).
All routes live under `src/app/[lang]/`; `src/proxy.ts` rewrites English URLs to `/en` internally,
redirects `/en/...` to the unprefixed URL, and applies the saved (`NEXT_LOCALE` cookie) or detected
language on unprefixed visits.

- **No hard-coded UI text.** Every visible string, `aria-label`, `alt`, and metadata text comes from
  `src/i18n/messages/<locale>.json`. Brand names (`RecompAchievements`, `GitHub`) may stay literal.
- **Add every key to all three files** in the same change. `en.json` defines the `Messages` type, so
  a key missing from `es.json` or `pt.json` fails `npm run build`.
- In Server Components, read the locale with `getLocale()` and strings with `getMessages()` from
  `@/i18n/server`. Route Handlers (including `opengraph-image`) and Server Actions can't use
  `next/root-params`: they take the locale from `params` and call `loadMessages(locale)`.
  Never pass `lang` down as a prop. Client Components receive translated strings
  as props from their Server Component parent.
- Build internal links with `localizePath(locale, "/path")`; never write `/es/...` by hand.
- Placeholders use `{name}`: `interpolate()` for text, `rich()` for React elements (links, spans).
  Counts use `plural()`; numbers and dates use `formatNumber/formatDate`
  from `@/i18n/format`, never `toFixed` or manual formatting.
- Every page's metadata sets `alternates: localeAlternates(locale, "/path")` (canonical + hreflang).
- Translations are written in the target language's gaming vocabulary (`logros`, `conquistas`);
  Portuguese is Brazilian.
- **Copy style:** English headings and buttons use Title Case (Chicago: "I Build a Recomp",
  "Back to Home"); Spanish and Portuguese use sentence case. Use typographic characters in every
  language: `’` and `“ ”`, not `'` and `"`; `…`, not `...` (loading text ends with `…`).
- Brand names and code tokens (`RecompAchievements`, `GitHub`, `AGPL-3.0`) are wrapped in
  `translate="no"` so browser auto-translation leaves them intact.

### Routes (v1.0)

Paths below are unprefixed (English); each also exists under `/es` and `/pt`. Pages live in
`src/app/[lang]/`.

- `/` — home: Community Stats (`CommunityStats`, cached hourly) as a strip of tiles right under the
  hero, without a heading (each stat with its own icon and color tint, and an "Updated every hour"
  footnote on the right), featured recomps slider
  (`FeaturedSlider`: full-bleed banners with the text on a gradient that crossfade like the backdrop, and slim progress bars plus a
  pause button under the card; a Ready to Play game's slide shows the verified mark top right,
  explained by an `IconTooltip`, so the "Art by …" credit sits top left on phones and bottom right
  on large screens), Playing Now (`PlayingNow`: up to 20 players who
  show their presence as same-height list rows in two columns (one-line presence ending in "…",
  the photo opening `PlayerPreview`) in a fixed-height panel that scrolls, and the 24-hour
  `ActivityChart` (its headline number is everyone in a game right now; hovering or tapping a bar shows its
  count through `ActivityBarsTooltip`), first on phones and beside the list on desktop at the same height;
  cached for a minute, so it's resolved per request inside its `<Suspense>`), Ready to Play
  (`ReadyToPlay`: the games admins released, newest first, the 20 most recent as poster
  cards (the `cover` art) in one row that scrolls sideways like Latest News (`scrollRow.ts`), with their compact `GameCredits`;
  nothing when there are none; in its own `<Suspense>`), games (`GameGrid`: the first six in the
  API's order: Ready to Play, then published, then preview, each newest first), and Latest News at
  the bottom (`LatestNews`: the News category's pinned and recent posts as upright cards in one
  row that scrolls sideways and snaps to each card, under a title that links to the News forum with
  the forum home's `CategoryTitleLink`); primary call to action: Create Your
  Account, which opens `/sign-up` and is hidden from signed-in players (`JoinButton`, in its own
  `<Suspense>` with an invisible button holding its place as the fallback, like the header's
  account link, so neither flashes the signed-out state)
- `/privacy` — privacy notice; update its `lastUpdated` date and translations whenever data
  handling changes
- `/content-policy` — what the site hosts, image sources, removal requests; keep it in step with the
  image guardrail
- `/games` — game directory (`GameDirectory`, in the API's order like the home grid): All Games or only Ready to Play ones, as filter links
  (`?show=ready`, each with its count) that work without JavaScript and can be shared
- `/games/[slug]` — game detail: info (a Ready to Play pill beside the console pill for released
  games, and "Made By" credits through `GameCredits`), preview notice, and achievements on the left (for a
  published set, `ViewerAchievementList` marks the signed-in player's unlocks, and adds their medal and playtime; once they
  have at least one, unlocked achievements come first and the rest sit dimmed, with a lock icon, in a
  closed Locked Achievements dropdown, in its own
  `<Suspense>`, with the plain cached list as the fallback); a sticky
  `GameDetailsCard` on the right (download and repository links, what the player must own,
  platforms, version, license); on phones the card follows the header. Below both, saved player
  comments (`GameCommentsSection`) in their own `<Suspense>`, so the cached game details never wait
  for per-visitor comments
- `/sign-up`, `/sign-in` — create an account or sign in (email and password, Discord, GitHub)
- `/confirm-email` — confirms an account email with the emailed token (button POST)
- `/forgot-password`, `/reset-password` — set or reset a password through an emailed link
- `/welcome` — after a Discord/GitHub sign-up: the account email (or that there is none yet) and
  the username
- `/account` — redirects to the signed-in player's profile, or to `/sign-in`
- `/account/[username]` — public profile: a compact badges card (one to six featured with the
  total earned; two rows of three on phones, one row of six from tablets up; up to three also
  overlap the photo's bottom edge), then, in this order, medal counters with
  featured games (icon, name, platform; up to four in the tall Platinum card, listed from the top, one each in the
  Gold and Silver rows beside it; the player's choice from Settings first, then the most recent;
  the original `MedalIcon`, never official trophy icons), last game played (its playtime on the right of the progress line, as in
  completion), last achievements earned, completion (each game with its playtime and medal), and subsets
  earned (a sample data card under the heading, then Mastered and Beaten counters with a list; medals, achievements, and subsets each
  show a short "none earned" legend when empty) on the left
  (`ProfileSections`: medals, achievements, completion, and last game come from the player's
  unlocks; subsets are labeled sample data); `ProfileCard` on the right (first on phones) with
  the username on top with the green `PresenceLine` under it while the player is in a game (also in
  the comment preview card; hidden when they turn it off in Settings), photo (staff accounts get a small `StaffRibbon` tab hanging from the middle of its top edge,
  with a thin line along that edge in the same color: Admin in purple, Moderator in gold, named the
  same in every language; the comment preview card shows the same role as a `StaffTag`), points, Elo, ranking (empty until scoring exists), last
  active day, member since, and the progress, settings, and report buttons at the bottom; the comment wall
  below at full width. `noindex`; other casings redirect to the real username
- `/account/settings` — private: profile information (username, account type, member since, last
  activity), account standing (an active mute, or "None"), profile photo (upload, replace, remove), featured badges (`FeaturedBadgesForm`) and medals
  (`FeaturedMedalsForm`: per tier, in order), email (add and confirm one when missing), email notifications, Privacy (show
  what you're playing), connected platforms,
  connected games (one entry per game and device, each disconnected after a confirmation dialog),
  password (worded as "change" or "set" depending on whether one exists), sign out
- `/link` — Link a Game: a signed-in player enters the code a game shows (or arrives with
  `?code=` from its QR code), sees the game and device, and approves or denies. Signed-out visitors
  keep the code in the short-lived `link_code` cookie while they sign in (email or Discord/GitHub),
  and sign-in brings them back (`afterSignIn`). `noindex`
- `/rules` — public community rules; keep them in step with moderation behavior and the content policy
- `/forum` — forum home: each category with its Pinned and Recent Posts sections (skeletons match);
  `/forum/[category]` lists published posts in numbered pages of 25
  (`?page=`), and admins also see drafts and New Post; `/forum/[category]/[slug]` shows a post;
  `/forum/[category]/new` and `/forum/[category]/[slug]/edit` are the admin editor (`requireAdmin`,
  `noindex`). Published reads are cached with the `forum` tag; editor actions call `updateTag`
  (the home page's `LatestNews` reads the same cached categories)
- `/moderation` — staff report queue; `/moderation/reports/[id]`, `/moderation/users/[username]`, and
  `/moderation/log` review a report, an account, and the audit log (players, or games with
  `?category=games`, both paged with `?before=`);
  `/moderation/users/[username]/games/[slug]` lists a player's unlocks in one game with their
  sessions and the player's medal, to remove, downgrade, restore, or block (the result says how the
  medal changed; `?report=` links the action to a report); `/moderation/sets` lists set
  drafts waiting for review and `/moderation/sets/[slug]` compares one with the live set, to approve
  it (published, or as a preview while the set was never published; a preview set is published
  only with the developers' publication request and a verified build, else the panel says why; requests carry a
  Publication Requested badge) or return it with a note (the decision panel stays mounted so its result survives the refresh),
  and its Live Icons section takes down a live achievement icon with a reason (`IconTakedown`)
- `/account/messages` — placeholder for messages between players; nothing is sent or stored
- `/progress/[username]` — public completion progress from the player's unlocks (average completion, achievements, and
  points as tinted tiles with icons in the home stats style, then every game played with its playtime, most recent first); only real, active players (`notFound()` otherwise). `noindex`, like
  the profile. Signed-in visitors get a Report button per game on someone else's progress
  (`achievements` target)
- `/auth/callback/[provider]` — Route Handler where Discord and GitHub return (unprefixed path,
  registered with each platform)
- `/dev` — developer portal: the games the signed-in account develops (all games for admins);
  `/dev/games/[slug]` manages one: details (with the shared `CreditsFields` editor), the set draft (sent for review after a confirmation dialog; CSV import and export
  run in the browser and only fill the editor, the API checks the set on save; icons upload per row
  or in bulk by file name once the rights box is ticked), verified builds
  (edited in place, retired and restored; Delete appears only while no session has used one; while
  the set is published, the last active build's Retire and Delete are disabled with a hint),
  toggles, allowed mods, presence text (`PresenceTemplatesEditor`, per key in three languages with a
  preview), and game keys (the Game Keys section also shows the game ID to copy into
  `rca_config.game_id`). Builds and keys are listed in Active and History tabs, built on `ui/Tabs`. `noindex`;
  it shows the not-found page to anyone the API answers 404 (not the game's developer or an admin). Saving details calls `updateTag` for the
  game's tags. Portal forms submit with `onSubmit` in a transition (`useDevForm`), so a refused
  change keeps what was typed. The header menu offers it to developers and admins
- `/admin` — admins only (`requireAdmin`, `noindex`): every game and the new-game form;
  `/admin/games/[slug]` releases a game to Ready to Play or withdraws it (`ReadyPanel`, Release
  only once the set is published and the game has a verified build), edits its admin fields and art, and its credits (also editable by its developers in the portal), its developers (with an account
  search), and retires its keys with a reason (Active and History tabs); `/admin/badges` finds a
  player and grants or revokes badges with a reason; `/admin/log` is the admin log. Forms reuse the
  portal's `usePanelForm` and `ConfirmButton`; game and developer changes call `updateTag` for
  `games` and the game's tag (developers are credited on public pages)

`/`, `/privacy`, `/content-policy`, `/games`,
and `/games/[slug]` are live in production:
renaming any of them needs a permanent (308) redirect from the old path (RULE-005, exception 2).
Once accounts deploy, the same applies to `/confirm-email` and `/reset-password` (linked from sent
emails), the other account pages, and `/auth/callback/[provider]`, which is also registered with
Discord and GitHub (renaming it means updating both apps too).

Every public page defines its metadata (`metadata` or `generateMetadata`), building on the
defaults and title template in the root layout and including `localeAlternates`.

SEO files (details in `README.md`):

- **Every new public page is added to `publicPaths` in `src/app/sitemap.ts`** in the same change
  (RULE-003); pages that shouldn't be indexed (e.g. `/dev`) are left out.
- `src/app/[lang]/opengraph-image.tsx` is the site-wide social card; game pages have their own in
  `games/[slug]/` (profiles will too). Image routes use `next/og`, inline styles, and the shared
  `socialColors`, fonts, and logo from `src/lib/socialImage.tsx` (they can't read Tailwind tokens);
  keep those colors in sync with `globals.css`.
- Game pages are listed in the sitemap from the API at request time; don't add them to
  `publicPaths`.
- `src/proxy.ts` must keep passing `/…/opengraph-image` and `/…/twitter-image` through without
  locale redirects or detection.

Not-found handling: `notFound()` inside a page renders the localized `src/app/[lang]/not-found.tsx`;
URLs that match no route render the static, trilingual `src/app/global-not-found.tsx`.

### Structure

```
src/
├── app/
│   ├── [lang]/     # every route: layout, page, loading, error, not-found, opengraph-image
│   ├── global-not-found.tsx  # 404 for unmatched URLs (outside [lang])
│   ├── fonts.ts    # next/font setup shared by both root files
│   ├── robots.ts   # /robots.txt
│   └── sitemap.ts  # /sitemap.xml; list every public page in publicPaths
├── components/
│   ├── layout/     # site chrome (SiteHeader, SiteFooter, Logo, LocaleSwitcher, SocialLinks)
│   ├── seo/        # JsonLd for schema.org structured data
│   ├── ui/         # generic primitives (Button, Card, Badge, ExternalLink, Skeleton, HumanCheck, VerifiedIcon, IconTooltip)
│   └── <feature>/  # feature components (admin/, auth/, comments/, dev/, devtools/, forum/, game/, home/, moderation/, profile/, progress/)
├── lib/
│   ├── api/        # data access layer: server-only calls to the .NET API and their response types
│   ├── auth/       # session.ts (account cookies, current account); forms.ts (form rules, error codes)
│   ├── clientIp.ts # visitor IP from proxy headers (server-only)
│   ├── turnstile.ts # server-side human-verification check (server-only)
│   ├── socialImage.tsx # shared pieces of the opengraph-image routes
│   ├── cx.ts       # class-name join helper
│   ├── csv.ts      # RFC 4180 CSV reader and writer (client-safe)
│   ├── achievementCsv.ts # an achievement set as CSV, for the portal's draft editor
│   ├── achievementIcons.ts # icon upload rules shared by the draft editor and its server action
│   ├── achievementVocabulary.ts # rarity tiers and achievement kinds the API accepts (client-safe)
│   └── site.ts     # site name, URLs, contact address, social links (never hard-code these)
├── i18n/
│   ├── config.ts   # locales, localizePath, localeAlternates (safe for proxy, server, client)
│   ├── server.ts   # getLocale, getMessages (pages); loadMessages(locale) (route handlers only)
│   ├── format.ts   # interpolate, plural, number/date formatting
│   ├── rich.tsx    # rich(): React elements inside translated strings
│   └── messages/   # en.json (source of truth), es.json, pt.json
└── proxy.ts        # locale routing: rewrite, redirects, detection, cookie
```

### Styling

- Tailwind utilities only; no CSS modules or CSS-in-JS. Inline `style` is only for values known
  at runtime (e.g. a progress bar's width).
- Use the theme tokens in `@theme` (`bg-surface`, `text-muted`, `text-accent`, `text-gold`…). The
  default Tailwind palette is cleared, so raw palette classes (`bg-zinc-900`) and hex values don't
  exist; add a token in `globals.css` (and the token table in `README.md`) if one is missing.
- Single dark theme (`color-scheme: dark`). New text colors must pass WCAG AA (4.5:1) on
  `background`, `surface`, and `surface-raised`.
- Headings use `font-display`; numbers and code use `font-mono`.
- Reuse `components/ui` primitives before writing new styled elements.
- Links to other sites open in a new tab: use `ExternalLink` (or `ButtonLink` with `external`),
  never a bare `target="_blank"`. Internal links use `next/link`; `mailto:` links stay in the same tab.
- `src/app/icon.svg`, `favicon.ico`, `apple-icon.png`, and `LogoMark` all show the same mark; when
  the logo changes, update the SVGs and regenerate both raster icons (steps in `README.md`).
- Translated text varies in length (Spanish and Portuguese run ~20–30% longer); check all three
  locales at 360px.
- Global base styles in `globals.css` already handle reduced motion (`prefers-reduced-motion`),
  sticky-header scroll padding, `touch-action: manipulation`, balanced heading wrap, and the pointer
  cursor on enabled buttons (Tailwind v4 dropped it); don't re-implement them per component.
- Discord and GitHub buttons show the platform's official mark through `PlatformIcon` (simple-icons,
  CC0). Disconnecting a platform uses a red button and a confirmation dialog (`DisconnectButton`).
- Language choices show a country flag (`LocaleFlag`: United States, Spain, Brazil) next to the
  language name. Flags and the footer's official GitHub, Discord, Reddit, and YouTube marks (`SocialLinks`,
  from simple-icons, CC0) are fixed artwork, so they keep their own colors instead of theme tokens.
- Interactive menus close on Escape and outside click, and Escape returns focus to the toggle.
- `BadgeDetails` shows a badge's name, kind, rarity, description, and unlock date on mouse hover,
  tap, and keyboard focus (Escape closes). It renders on `document.body` so cards can't
  clip it, and its button name carries the same details for screen readers.
- `PlayerPreview` is a player’s photo that links to their profile. Its preview opens on mouse hover,
  keyboard focus, or the first tap on touch screens (a second tap follows the link), and loads public
  player data only when opened, once per player in each comment section (and on the home page's
  Playing Now rows, through `PlayingNowPreview`). It also lists up to three
  badges the player features on their photo. It and `BadgeDetails` share `ui/useFloatingPanel`.
- Badges come from the API with their name and description already translated (`getPublicPlayer`
  sends the page's locale); the site's messages only hold kind and rarity labels. Shared badge
  types and limits are in `lib/badges.ts`, which client components may import. Settings' Badges
  section (`FeaturedBadgesForm`) orders the featured badges with buttons, not drag-and-drop.
  `BadgeIcon` draws every badge as one inline SVG: the rarity sets the color, and each badge has its
  own glyph by key (`badgeGlyphs`), falling back to its kind's glyph. A new badge in the API's
  catalog gets its glyph there too, drawn as original line art in the same 48-unit grid.
- Medals come from the API with the player's progress (`getPlayerProgress`: `medals` per tier and
  each game's `medal`) and the game page's unlocks; tiers and card limits are in `lib/medals.ts`,
  which client components may import. `MedalIcon` (`components/progress/`) is the only medal
  drawing: a round medal on a ribbon (never a hexagon, which is the badges' shape) whose shape
  differs per tier (Silver plain, Gold with an inner ring, Platinum with a starburst edge and the
  accent-purple star), colored per tier with `medalClasses`; it's decoration, so it sits beside visible text
  or inside an `IconTooltip` that names the medal (completion rows). Settings' Medals section (`FeaturedMedalsForm`) orders each card's games with
  buttons, like the badges form.
- Below `lg`, the header's main links (Games, Forum, GitHub) move into `SiteMenu`, a menu button that
  opens on tap or click and closes on Escape, an outside press, or choosing a link. The release
  badge is always visible: beside the logo from `lg`, and in a strip below the header row before
  that (the sticky header's `scroll-padding-top` in `globals.css` covers both heights).
- The signed-in header menu (`AccountMenu`) opens on mouse hover (a click goes to the profile), on
  the first tap on touch screens (a second tap goes to the profile), and on keyboard focus. Each entry
  has a `MenuIcon`; for staff, Moderation sits in its own separated section.
- Anything that moves on its own (the featured slider) has a pause button, pauses on hover and
  keyboard focus, and doesn't move at all when the visitor prefers reduced motion (`globals.css`
  shortens every animation then, so never drive timing from an animation in that mode).
- Mobile first, per RULE-007: base styles for a 360px phone, breakpoints add desktop layouts, no
  horizontal scrolling at any width, and every visual change is checked at 360px and on desktop.
- Accessible by default: semantic HTML, labelled controls, visible focus, sufficient contrast.
- Images use `next/image`. Game art follows the root guardrail: SteamGridDB images referenced on
  its CDN (the only allowed remote host in `next.config.ts`), shown through `GameArt` (generated
  art when missing), and credited: the slider's overlay and the game page's `GameArtCredits`
  legend. Never commit game images, logos, trophy icons, or ripped assets.
- Above-the-fold images use `loading="eager"`, and the page's main image (its Largest Contentful
  Paint) also `fetchPriority="high"`; never the deprecated `priority` prop. Everything else stays
  lazy. The development-only LCP warning can name a lazy copy of an image that's also shown
  eagerly higher up (same source); that's expected.
