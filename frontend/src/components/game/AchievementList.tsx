import { connection } from "next/server";
import { formatNumber, interpolate } from "@/i18n/format";
import { getLocale, getMessages } from "@/i18n/server";
import type { Achievement } from "@/lib/api/games";
import { getGameUnlocks, type GameUnlock } from "@/lib/api/progress";
import { getCurrentAccount, visitor } from "@/lib/auth/session";
import { AchievementRow } from "./AchievementRow";

export function AchievementList({ achievements, unlocks }: { achievements: Achievement[]; unlocks?: Map<string, GameUnlock> }) {
  return (
    <ul className="flex flex-col gap-3">
      {achievements.map((item) => (
        <AchievementRow key={item.apiKeyName} achievement={item} unlock={unlocks?.get(item.apiKeyName)} />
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

  let unlocks: GameUnlock[];
  try {
    const result = await getGameUnlocks(viewer.username, slug, await visitor());
    if (!result.ok) throw new Error(`Loading unlocks failed with status ${result.status}.`);
    unlocks = result.data;
  } catch (error) {
    console.error("Game unlocks unavailable", error);
    return <AchievementList achievements={achievements} />;
  }

  const locale = await getLocale();
  const { game } = await getMessages();
  const byName = new Map(unlocks.map((unlock) => [unlock.apiKeyName, unlock]));
  const unlocked = achievements.filter((item) => byName.has(item.apiKeyName)).length;
  return (
    <>
      <p className="text-sm text-muted">
        {interpolate(game.yourProgress, { unlocked: formatNumber(locale, unlocked), total: formatNumber(locale, achievements.length) })}
      </p>
      <AchievementList achievements={achievements} unlocks={byName} />
    </>
  );
}
