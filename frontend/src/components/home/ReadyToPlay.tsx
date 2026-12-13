import Link from "next/link";
import { connection } from "next/server";
import { GameArt } from "@/components/game/GameArt";
import { GameCredits } from "@/components/game/GameCredits";
import { Skeleton, SkeletonText } from "@/components/ui/Skeleton";
import { VerifiedIcon } from "@/components/ui/VerifiedIcon";
import { localizePath } from "@/i18n/config";
import { plural } from "@/i18n/format";
import { getLocale, getMessages } from "@/i18n/server";
import { getReadyGames, type ReadyGame } from "@/lib/api/games";
import { cx } from "@/lib/cx";
import { scrollRowClasses } from "./scrollRow";

// Poster cards, narrow enough that several share the row and the next one peeks in on phones.
const cardWidth = "w-44 shrink-0 snap-start sm:w-52";
const cardClasses =
  "group relative flex w-full flex-col gap-3 rounded-xl border border-success/30 bg-surface bg-linear-to-b from-success/5 to-transparent p-3 transition-colors hover:border-success/60";

function Heading({ title, intro }: { title: string; intro: string }) {
  return (
    <div className="flex flex-col gap-1">
      <h2 id="ready-heading" className="flex items-center gap-2 font-display text-2xl font-semibold">
        <VerifiedIcon className="size-6" />
        {title}
      </h2>
      <p className="text-muted">{intro}</p>
    </div>
  );
}

/** Recomps an admin released to Ready to Play: live on the platform, with a published set that
 *  counts every achievement. The most recent releases (the API sends up to 20), newest first, in
 *  one row of poster cards (the cover art) that scrolls sideways like Latest News. The whole
 *  section, heading included, is left out when no game is ready or the list can't be loaded (the
 *  games grid below reports that). Render it inside <Suspense> with ReadyToPlaySkeleton.
**/
export async function ReadyToPlay() {
  await connection();
  const locale = await getLocale();

  let ready: ReadyGame[];
  try {
    ready = await getReadyGames(locale);
  } catch (error) {
    console.error("Ready to Play unavailable", error);
    return null;
  }
  if (ready.length === 0) return null;

  const { home, games, achievement, game: gameText } = await getMessages();

  return (
    <section aria-labelledby="ready-heading" className="flex flex-col gap-6">
      <Heading title={home.ready.heading} intro={home.ready.intro} />
      <ul className={scrollRowClasses}>
        {ready.map(({ game, credits }, index) => {
          const href = localizePath(locale, `/games/${game.slug}`);
          return (
            <li key={game.slug} className={cx("flex", cardWidth)}>
              <div className={cardClasses}>
                <div className="relative">
                  <GameArt image={game.art?.cover} game={game} variant="portrait" sizes="(min-width: 640px) 208px, 176px" loading={index === 0 ? "eager" : undefined} />
                  <span title={gameText.readyToPlay} className="absolute top-2 right-2 flex size-8 items-center justify-center rounded-full bg-background/80 backdrop-blur-sm">
                    <VerifiedIcon className="size-5" />
                    <span className="sr-only">{gameText.readyToPlay}</span>
                  </span>
                </div>
                <div className="flex flex-1 flex-col gap-1.5">
                  {/** The title's link covers the whole card; the credit links sit above it so they stay clickable. **/}
                  <h3 translate="no" className="line-clamp-2 min-h-[2lh] font-display leading-snug font-semibold wrap-anywhere">
                    <Link href={href} prefetch className="after:absolute after:inset-0 after:rounded-xl group-hover:text-accent">
                      {game.title}
                    </Link>
                  </h3>
                  <div className="relative z-10">
                    <GameCredits credits={credits} compact />
                  </div>
                  <p className="mt-auto pt-1 font-mono text-xs text-subtle">
                    <span className="whitespace-nowrap">{plural(locale, game.achievementCount, games.achievementCount)} ·</span>{" "}
                    <span className="whitespace-nowrap">{plural(locale, game.totalPoints, achievement.points)}</span>
                  </p>
                </div>
              </div>
            </li>
          );
        })}
      </ul>
    </section>
  );
}

// The same row of poster cards as the loaded section, so nothing shifts when it arrives.
export async function ReadyToPlaySkeleton() {
  const { home } = await getMessages();
  return (
    <div role="status" aria-label={home.ready.loading} className="flex flex-col gap-6">
      <div className="flex flex-col gap-1">
        <SkeletonText widths={["w-48"]} className="font-display text-2xl" />
        <SkeletonText widths={["w-3/4"]} />
      </div>
      <div className={cx(scrollRowClasses, "overflow-hidden")}>
        {[0, 1, 2, 3, 4, 5].map((card) => (
          <div key={card} className={cx(cardClasses, cardWidth)}>
            <Skeleton className="aspect-[2/3] rounded-xl" />
            <SkeletonText widths={["w-full", "w-2/3"]} className="font-display leading-snug" />
            <SkeletonText widths={["w-3/4"]} className="text-xs leading-relaxed" />
            <SkeletonText widths={["w-1/2"]} className="pt-1 font-mono text-xs" />
          </div>
        ))}
      </div>
    </div>
  );
}
