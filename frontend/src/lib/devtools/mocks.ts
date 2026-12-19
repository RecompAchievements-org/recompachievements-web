import "server-only";
import type { Locale } from "@/i18n/config";
import type { PublicPlayer, StaffRole } from "@/lib/api/accounts";
import type { ForumPostSummary } from "@/lib/api/forum";
import { getGame, getGames, type GameDetail } from "@/lib/api/games";
import type { PlatformStats, PlayerPresence, Presence, PresenceGame } from "@/lib/api/presence";
import type { GameProgress, PlayerGameUnlocks, PlayerProgress, RecentUnlock } from "@/lib/api/progress";
import { medalTiers, type MedalTier } from "@/lib/medals";
import { getDevOptions } from "./options";

/** Mock data for the local developer menu, to check the presence, playtime, progress, and news
 *  layouts without running a game or writing posts. Every function returns null unless the matching option is on, which only
 *  happens under `next dev` (see options.ts). The values stress the layout on purpose: long
 *  usernames and presence text, a word that can't break, and very large numbers.
**/

const usernames = [
  "HunterOfTheNight",
  "Ash",
  "Gehrman_The_First_Hunter",
  "Eileen",
  "Djura",
  "Valtr",
  "Alfred",
  "BloodMoonRising",
  "Gascoigne",
  "Micolash",
];

const presenceTexts: (string | null)[] = [
  "Exploring Cathedral Ward",
  null,
  "Fighting Ludwig, the Accursed & Holy Blade — phase 2, 3 blood vials left, insight 42",
  "Exploring Supercalifragilisticexpialidociousnesslandoftheancientpthumerians",
  "In the Hunter’s Dream",
];

const mockPlayerCount = 20;

// Valid usernames (3 to 24 characters), so previews load; the shortest and the longest allowed are included.
const mockUsername = (index: number) =>
  index < usernames.length ? usernames[index] : `${usernames[index % usernames.length].slice(0, 22)}${index}`;

const mockRole = (index: number): StaffRole | null => (index === 0 ? "admin" : index === 3 ? "moderator" : null);

const fallbackGame: PresenceGame = { slug: "mock-game", title: "Mock Game: A Recomp With a Long Title", originalPlatform: "ps4", art: null };

const slotCount = 48;
const slotMs = 30 * 60 * 1000;

// Up to five real games (with their art) so rows link somewhere; a stand-in when there are none.
async function mockGames(locale: Locale): Promise<PresenceGame[]> {
  try {
    const games = (await getGames(locale)).slice(0, 5).map(({ slug, title, originalPlatform, art }) => ({ slug, title, originalPlatform, art }));
    return [...games, fallbackGame];
  } catch {
    return [fallbackGame];
  }
}

function mockPlayerPresence(games: PresenceGame[], index: number): PlayerPresence {
  return { game: games[index % games.length], text: presenceTexts[index % presenceTexts.length] };
}

export async function devPresence(locale: Locale): Promise<Presence | null> {
  const { presence } = await getDevOptions();
  if (presence === "off") return null;

  const now = Date.now();
  const history = Array.from({ length: slotCount }, (_, slot) => ({
    start: new Date(now - (slotCount - slot) * slotMs).toISOString(),
    players: presence === "empty" ? 0 : Math.round(60 + 50 * Math.sin(slot / 6) + (slot % 5) * 4),
  }));
  if (presence === "empty") return { playingCount: 0, players: [], history };

  const games = await mockGames(locale);
  const players = Array.from({ length: mockPlayerCount }, (_, index) => ({
    username: mockUsername(index),
    avatar: null,
    role: mockRole(index),
    presence: mockPlayerPresence(games, index),
  }));
  // The live count matches the current half-hour bar, as it would with real sessions.
  return { playingCount: history.at(-1)?.players ?? 0, players, history };
}

/** The public profile of a mock player from the Playing Now list, so its preview opens and its
 *  profile link works; null for any other username or while the presence mock isn't "busy".
**/
export async function devMockPlayer(username: string, locale: Locale): Promise<PublicPlayer | null> {
  const { presence } = await getDevOptions();
  if (presence !== "busy") return null;
  const index = Array.from({ length: mockPlayerCount }, (_, row) => mockUsername(row)).indexOf(username);
  if (index < 0) return null;
  return {
    username,
    createdAt: "2026-01-15T12:00:00Z",
    lastActiveOn: new Date().toISOString().slice(0, 10),
    avatar: null,
    role: mockRole(index),
    badgeCount: 0,
    badges: [],
    photoBadges: [],
    presence: mockPlayerPresence(await mockGames(locale), index),
  };
}

// A profile's presence: undefined keeps the real value, null shows the player as not playing.
export async function devPlayerPresence(locale: Locale, username: string): Promise<PlayerPresence | null | undefined> {
  const { presence } = await getDevOptions();
  if (presence === "off") return undefined;
  if (presence === "empty") return null;
  const seed = [...username].reduce((sum, character) => sum + character.charCodeAt(0), 0);
  return mockPlayerPresence(await mockGames(locale), seed);
}

export async function devStats(): Promise<PlatformStats | null> {
  const { stats } = await getDevOptions();
  return stats
    ? { games: 128, achievements: 98_765, players: 1_234_567, hardcoreUnlocks: 98_765_432, softcoreUnlocks: 12_345_678, hoursPlayed: 9_876_543 }
    : null;
}

// Under a minute, minutes only, hours and minutes, and thousands of hours, in turn.
const playtimes = [42, 45 * 60, 12 * 3600 + 30 * 60, 1234 * 3600 + 5 * 60];

export async function devPlaytime(index: number): Promise<number | null> {
  const { playtime } = await getDevOptions();
  return playtime ? playtimes[index % playtimes.length] : null;
}

/** Mock achievement progress over up to four real games: one complete, one mostly done, one
 *  started, and one with a single unlock, each mostly hardcore, played a few days apart. The
 *  complete one holds Platinum and the mostly done one Silver; Gold stays empty to show that card.
**/
const progressShares = [1, 0.64, 0.25, 0];
const progressMedals: (MedalTier | null)[] = ["platinum", "silver", null, null];
const progressPlaytimes = [123 * 3600 + 40 * 60, 18 * 3600 + 20 * 60, 3 * 3600 + 5 * 60, 25 * 60];
const dayMs = 24 * 60 * 60 * 1000;
const hourMs = 60 * 60 * 1000;

const earnedCount = (total: number, index: number) => (index === 3 ? Math.min(1, total) : Math.ceil(total * progressShares[index]));
// One unlock in four stays softcore, so both kinds show.
const isHardcore = (position: number) => position % 4 !== 3;

export async function devProgress(locale: Locale): Promise<PlayerProgress | null> {
  const { progress } = await getDevOptions();
  if (!progress) return null;

  const summaries = await getGames(locale).catch(() => []);
  const details = await Promise.all(summaries.slice(0, 4).map((game) => getGame(game.slug, locale).catch(() => null)));
  const playedGames = details.filter((game): game is GameDetail => game !== null && game.coreSet.achievements.length > 0);
  const now = Date.now();

  const recent: RecentUnlock[] = [];
  const games: GameProgress[] = playedGames.map((game, index) => {
    const earned = game.coreSet.achievements.slice(0, earnedCount(game.coreSet.achievements.length, index));
    const lastPlayed = now - index * 3 * dayMs;
    earned.slice(-3).forEach((achievement, position) => {
      recent.push({
        gameSlug: game.slug,
        gameTitle: game.title,
        apiKeyName: achievement.apiKeyName,
        title: achievement.title,
        points: achievement.points,
        rarityTier: achievement.rarityTier,
        // Spread softcore unlocks across games, so the list shows both kinds.
        hardcore: (index + position) % 3 !== 2,
        unlockedOn: new Date(lastPlayed - position * hourMs).toISOString(),
        icon: achievement.icon,
      });
    });
    return {
      game: { slug: game.slug, title: game.title, originalPlatform: game.originalPlatform, art: game.art },
      achievementCount: game.coreSet.achievementCount,
      totalPoints: game.coreSet.totalPoints,
      unlocked: earned.length,
      hardcoreUnlocked: earned.filter((_, position) => isHardcore(position)).length,
      points: earned.reduce((sum, achievement) => sum + achievement.points, 0),
      lastPlayedOn: new Date(lastPlayed).toISOString().slice(0, 10),
      playedSeconds: progressPlaytimes[index],
      medal: progressMedals[index],
    };
  });
  const medals = medalTiers.map((tier) => {
    const featured = games.filter((game) => game.medal === tier).map((game) => game.game);
    return { tier, total: featured.length, featured };
  });

  return {
    unlocked: games.reduce((sum, game) => sum + game.unlocked, 0),
    hardcoreUnlocked: games.reduce((sum, game) => sum + game.hardcoreUnlocked, 0),
    points: games.reduce((sum, game) => sum + game.points, 0),
    medals,
    games,
    // Sorted by the full time, then sent as whole UTC days like the API's dates.
    recent: recent
      .sort((a, b) => b.unlockedOn.localeCompare(a.unlockedOn))
      .slice(0, 10)
      .map((unlock) => ({ ...unlock, unlockedOn: unlock.unlockedOn.slice(0, 10) })),
  };
}

// Whether mock progress is on, so a game page marks mock unlocks on a preview set too.
export async function devProgressOn(): Promise<boolean> {
  return (await getDevOptions()).progress;
}

// The game page's unlock marks: about two thirds of the set, mostly hardcore.
export async function devGameUnlocks(slug: string): Promise<PlayerGameUnlocks | null> {
  const { progress } = await getDevOptions();
  if (!progress) return null;

  const game = await getGame(slug, "en").catch(() => null);
  const achievements = game?.coreSet.achievements ?? [];
  const now = Date.now();
  const unlocks = achievements.slice(0, earnedCount(achievements.length, 1)).map((achievement, position) => {
    const unlockedOn = new Date(now - position * hourMs).toISOString().slice(0, 10);
    return { apiKeyName: achievement.apiKeyName, unlockedOn, hardcoreOn: isHardcore(position) ? unlockedOn : null };
  });
  return { unlocks, playedSeconds: progressPlaytimes[1], medal: progressMedals[1] };
}

/** Mock news posts for the home page's Latest News row: two pinned, then recent ones a few days
 *  apart, with a long title, a word that can't break, a short excerpt, and an empty one. They
 *  exist only here, so their links lead to the not-found page.
**/
const newsPosts: { title: string; excerpt: string }[] = [
  { title: "Alpha v1.1 Is Live", excerpt: "Live presence, playtime, and a fresh home page with community stats and the last 24 hours of activity." },
  { title: "Community Rules Update", excerpt: "We clarified what counts as cheating, how reports are handled, and how to appeal a moderation decision." },
  {
    title: "Bloodborne for Linux Joins the Platform With Its Full Core Set, Two Subsets, and Hardcore Support From Day One",
    excerpt: "The first recomp with a complete set is here: 52 achievements in the core set, a randomizer subset, and a challenge subset for the bravest hunters.",
  },
  { title: "Supercalifragilisticexpialidociousnesslandoftheancientpthumerians", excerpt: "A title with a word that can’t break, to check that it wraps inside the card." },
  { title: "Server Maintenance", excerpt: "Short downtime." },
  { title: "Developer Portal Opens", excerpt: "" },
  { title: "Medals and Badges Explained", excerpt: "Silver, Gold, and Platinum for core sets, Beaten and Mastered for subsets, and badges for everything else the community does." },
  { title: "Spanish and Portuguese Translations", excerpt: "The whole site now speaks Spanish and Brazilian Portuguese, from the game pages to the developer portal." },
];

export async function devNewsPosts(): Promise<ForumPostSummary[] | null> {
  const { news } = await getDevOptions();
  if (!news) return null;
  const now = Date.now();
  return newsPosts.map(({ title, excerpt }, index) => {
    const date = new Date(now - index * 3 * dayMs).toISOString();
    return { slug: `mock-news-${index + 1}`, title, excerpt, status: "published", pinned: index < 2, authorUsername: "Ash", publishedAt: date, createdAt: date };
  });
}
