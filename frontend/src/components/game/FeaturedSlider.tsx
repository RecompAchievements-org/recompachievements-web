import { connection } from "next/server";
import { Badge } from "@/components/ui/Badge";
import { ButtonLink } from "@/components/ui/Button";
import { ExternalLink } from "@/components/ui/ExternalLink";
import { IconTooltip } from "@/components/ui/IconTooltip";
import { Skeleton, SkeletonText } from "@/components/ui/Skeleton";
import { VerifiedIcon } from "@/components/ui/VerifiedIcon";
import { localizePath } from "@/i18n/config";
import { interpolate, plural } from "@/i18n/format";
import { getLocale, getMessages } from "@/i18n/server";
import { getGames, type GameSummary } from "@/lib/api/games";
import { GameArt } from "./GameArt";
import { consoleName } from "./names";
import { SliderControls } from "./SliderControls";

// The slider keeps to five recomps; the home grid shows six, and /games lists every game.
const maxSlides = 5;
const newReleaseDays = 30;
// Every slide and the skeleton share one height, with the text at the bottom on phones and centered on desktop.
const slideClasses = "relative flex h-full min-h-[26rem] flex-col justify-end sm:min-h-[28rem] lg:justify-center";

/** Featured games in the order admins set for the slider, so the order is curated: the launch
 *  target stays first even when newer games are featured. If none are featured, the newest
 *  releases fill the slider instead.
**/
function pickSlides(games: GameSummary[]) {
  const featured = games
    .filter((game) => game.featured)
    .toSorted((a, b) => a.sliderOrder - b.sliderOrder || a.title.localeCompare(b.title));
  if (featured.length > 0) return featured.slice(0, maxSlides);
  const byRelease = (a: GameSummary, b: GameSummary) => (b.releasedAt ?? "").localeCompare(a.releasedAt ?? "");
  return games.toSorted(byRelease).slice(0, maxSlides);
}

// Runs at request time (the slider loads after connection()), so "now" is the visit's time.
function isNewRelease(game: GameSummary) {
  return game.releasedAt !== null && Date.now() - new Date(`${game.releasedAt}T00:00:00Z`).getTime() < newReleaseDays * 86_400_000;
}

/** Homepage slider of featured recomps. Loads at request time like GameGrid (render it inside
 *  <Suspense> with FeaturedSliderSkeleton); renders nothing if the API is unavailable, since the
 *  games grid below shows that message.
**/
export async function FeaturedSlider() {
  await connection();
  const locale = await getLocale();
  const { slider, games: gamesText } = await getMessages();

  let games;
  try {
    games = pickSlides(await getGames(locale));
  } catch {
    return null;
  }
  if (games.length === 0) return null;

  const slides = games.map((game, index) => {
    const href = localizePath(locale, `/games/${game.slug}`);
    const newRelease = isNewRelease(game);
    return (
      <div key={game.slug} className={slideClasses}>
        {/** The art fills the card; a dark gradient (from the bottom on phones, from the left on
         *  desktop) keeps the text readable over it.
        **/}
        <div className="absolute inset-0">
          <GameArt
            image={game.art?.hero}
            game={game}
            variant="wide"
            sizes="(min-width: 1280px) 1216px, 100vw"
            loading={index === 0 ? "eager" : undefined}
            fetchPriority={index === 0 ? "high" : undefined}
            className="h-full"
          />
        </div>
        <div
          aria-hidden="true"
          className="absolute inset-0 bg-linear-to-t from-background via-background/85 to-background/10 lg:bg-linear-to-r lg:via-background/70 lg:to-transparent"
        />
        <div className="relative flex max-w-xl flex-col gap-3 p-6 sm:gap-4 sm:p-10">
          <div className="flex flex-wrap items-center gap-x-3 gap-y-1">
            <Badge tone={newRelease ? "gold" : "accent"}>
              {newRelease ? slider.newRelease : slider.featured}
            </Badge>
            <span className="text-sm text-muted">
              {consoleName(game.originalPlatform)} · {plural(locale, game.achievementCount, gamesText.achievementCount)}
            </span>
          </div>
          <h3 translate="no" className="font-display text-3xl leading-tight font-bold tracking-tight text-balance wrap-anywhere sm:text-5xl">
            {game.title}
          </h3>
          <p className="line-clamp-2 leading-relaxed text-muted sm:text-lg">{game.summary}</p>
          <div className="pt-1">
            <ButtonLink href={href} prefetch>
              {slider.viewAchievements}
            </ButtonLink>
          </div>
        </div>
        {/** The top-right corner holds the Ready to Play mark, so the art credit sits top-left on
         *  phones (the text fills the bottom there) and bottom-right on desktop.
        **/}
        {game.readyAt && (
          <div className="absolute top-3 right-3">
            <IconTooltip label={slider.readyLabel} text={slider.readyTooltip}>
              <span className="grid size-10 place-items-center rounded-full border border-success/40 bg-background/80 shadow-lg backdrop-blur-sm">
                <VerifiedIcon className="size-6" />
              </span>
            </IconTooltip>
          </div>
        )}
        {game.art?.hero && (
          <ExternalLink
            href={game.art.hero.sourceUrl}
            className="absolute top-3 left-3 max-w-[calc(100%-5rem)] rounded bg-background/75 px-2 py-0.5 text-xs text-muted hover:text-foreground lg:top-auto lg:right-3 lg:bottom-2 lg:left-auto lg:max-w-none"
          >
            {interpolate(slider.artCredit, { author: game.art.hero.author })}
          </ExternalLink>
        )}
      </div>
    );
  });

  return (
    <SliderControls
      slides={slides}
      backdrops={games.map((game) => game.art?.hero?.url ?? null)}
      rail={games.map((game, index) => ({
        slug: game.slug,
        title: game.title,
        slideLabel: interpolate(slider.slide, { current: index + 1, total: games.length }),
      }))}
      labels={{
        carousel: slider.carousel,
        pause: slider.pause,
        play: slider.play,
      }}
    />
  );
}

/** Same structure and sizes as a slide plus the progress bars and pause button (SliderControls),
 *  so the home page doesn't shift when the slider arrives.
**/
export function FeaturedSliderSkeleton({ label }: { label: string }) {
  return (
    <div role="status" aria-label={label} className="flex flex-col gap-3">
      <div className={`${slideClasses} rounded-2xl border border-border bg-surface`}>
        <div className="relative flex w-full max-w-xl flex-col gap-3 p-6 sm:gap-4 sm:p-10">
          <div className="flex items-center gap-3">
            <Skeleton className="h-[22px] w-24" />
            <SkeletonText widths={["w-40"]} className="text-sm" />
          </div>
          <SkeletonText widths={["w-4/5"]} className="font-display text-3xl leading-tight sm:text-5xl" />
          <SkeletonText widths={["w-full", "w-2/3"]} className="leading-relaxed sm:text-lg" />
          <div className="pt-1">
            <Skeleton className="h-11 w-44 rounded-lg" />
          </div>
        </div>
      </div>
      <div className="flex items-center gap-3">
        <div className="flex flex-1 gap-2">
          {Array.from({ length: maxSlides }, (_, index) => (
            <Skeleton key={index} className="my-2.5 h-1 flex-1 rounded-full" />
          ))}
        </div>
        <Skeleton className="size-9 rounded-lg" />
      </div>
    </div>
  );
}
