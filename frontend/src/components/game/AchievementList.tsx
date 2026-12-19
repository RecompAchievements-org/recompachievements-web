import { connection } from "next/server";
import { MedalIcon, medalClasses } from "@/components/progress/MedalIcon";
import { Badge } from "@/components/ui/Badge";
import { formatNumber, formatPlaytime, interpolate } from "@/i18n/format";
import { rich } from "@/i18n/rich";
import { getLocale, getMessages } from "@/i18n/server";
import type { Achievement } from "@/lib/api/games";
import { getGameUnlocks, type GameUnlock, type PlayerGameUnlocks } from "@/lib/api/progress";
import { getCurrentAccount, visitor } from "@/lib/auth/session";
import { LockIcon } from "./AchievementIcon";
import { AchievementRow } from "./AchievementRow";

export function AchievementList({ achievements, unlocks, locked = false }: { achievements: Achievement[]; unlocks?: Map<string, GameUnlock>; locked?: boolean }) {
  return (
    <ul className="flex flex-col gap-3">
      {achievements.map((item) => (
        <AchievementRow key={item.apiKeyName} achievement={item} unlock={unlocks?.get(item.apiKeyName)} locked={locked} />
      ))}
    </ul>
  );
}

/** The achievement list with the signed-in player's unlocks marked. It depends on who is looking,
 *  so it loads per request inside its own <Suspense> (the plain list is the fallback), while the
 *  game itself stays cached. Signed out, or if the unlocks can't load, it's the plain list.
**/
export async function ViewerAchievementList({ slug, achievements }: { slug: string; achievements: Achievement[] }) {
  await connection();
  const viewer = await getCurrentAccount();
  if (!viewer) return <AchievementList achievements={achievements} />;

  let progress: PlayerGameUnlocks;
  try {
    const result = await getGameUnlocks(viewer.username, slug, await visitor());
    if (!result.ok) throw new Error(`Loading unlocks failed with status ${result.status}.`);
    progress = result.data;
  } catch (error) {
    console.error("Game unlocks unavailable", error);
    return <AchievementList achievements={achievements} />;
  }

  const locale = await getLocale();
  const { game, progress: progressText } = await getMessages();
  const byName = new Map(progress.unlocks.map((unlock) => [unlock.apiKeyName, unlock]));
  const unlocked = achievements.filter((item) => byName.has(item.apiKeyName));
  const locked = achievements.filter((item) => !byName.has(item.apiKeyName));
  return (
    <>
      {/** Progress (after the player's medal, if any) on the left and playtime on the right with the time in green, as on the completion page. **/}
      <div className="flex flex-wrap items-center justify-between gap-x-3 gap-y-1 text-sm text-muted">
        <p className="flex flex-wrap items-center gap-x-3 gap-y-1">
          {progress.medal && (
            <span className={`inline-flex items-center gap-1.5 font-semibold ${medalClasses[progress.medal]}`}>
              <MedalIcon tier={progress.medal} className="size-5 shrink-0" />
              {progressText.medals[progress.medal]}
            </span>
          )}
          <span>{interpolate(game.yourProgress, { unlocked: formatNumber(locale, unlocked.length), total: formatNumber(locale, achievements.length) })}</span>
        </p>
        {progress.playedSeconds > 0 && (
          <p>{rich(game.yourPlaytime, { time: <span className="font-semibold text-success">{formatPlaytime(locale, progress.playedSeconds)}</span> })}</p>
        )}
      </div>
      {/** With nothing unlocked yet the whole set reads normally. Once the player has an unlock,
       *  earned achievements come first and the rest wait, dimmed, in a closed dropdown.
      **/}
      {unlocked.length === 0 ? (
        <AchievementList achievements={achievements} />
      ) : (
        <>
          <AchievementList achievements={unlocked} unlocks={byName} />
          {locked.length > 0 && (
            <details className="group flex flex-col">
              <summary className="flex min-h-11 cursor-pointer list-none items-center gap-3 rounded-xl border border-border bg-surface px-4 py-2 font-semibold transition-colors hover:bg-surface-raised [&::-webkit-details-marker]:hidden">
                <LockIcon className="size-4 shrink-0 text-muted" />
                {game.lockedAchievements}
                <Badge>{formatNumber(locale, locked.length)}</Badge>
                <svg viewBox="0 0 12 12" aria-hidden="true" className="ml-auto size-3 shrink-0 text-muted transition-transform group-open:rotate-180">
                  <path d="M2.5 4.5 6 8l3.5-3.5" fill="none" stroke="currentColor" strokeWidth="1.5" />
                </svg>
              </summary>
              <div className="pt-3">
                <AchievementList achievements={locked} locked />
              </div>
            </details>
          )}
        </>
      )}
    </>
  );
}
