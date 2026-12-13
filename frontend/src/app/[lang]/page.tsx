import type { Metadata } from "next";
import Link from "next/link";
import { Suspense } from "react";
import { PlatformIcon } from "@/components/auth/PlatformIcon";
import { CategoryTitleLink } from "@/components/forum/CategoryCard";
import { FeaturedSlider, FeaturedSliderSkeleton } from "@/components/game/FeaturedSlider";
import { GameGrid, GameGridSkeleton } from "@/components/game/GameGrid";
import { CommunityStats, CommunityStatsSkeleton } from "@/components/home/CommunityStats";
import { JoinButton, SignUpButton } from "@/components/home/JoinButton";
import { LatestNews, LatestNewsSkeleton } from "@/components/home/LatestNews";
import { PlayingNow, PlayingNowSkeleton } from "@/components/home/PlayingNow";
import { ReadyToPlay, ReadyToPlaySkeleton } from "@/components/home/ReadyToPlay";
import { ButtonLink } from "@/components/ui/Button";
import { ExternalLink } from "@/components/ui/ExternalLink";
import { JsonLd } from "@/components/seo/JsonLd";
import { htmlLang, localeAlternates, localizePath } from "@/i18n/config";
import { rich } from "@/i18n/rich";
import { getLocale, getMessages } from "@/i18n/server";
import { siteConfig } from "@/lib/site";

export async function generateMetadata(): Promise<Metadata> {
  const locale = await getLocale();
  const messages = await getMessages();

  return {
    title: { absolute: `${siteConfig.name} · ${messages.home.metaTitle}` },
    alternates: localeAlternates(locale, "/"),
  };
}

/** Home: the call to action, the community stats, the featured recomps slider, who is playing now,
 *  the game directory, and the latest news.
**/
export default async function HomePage() {
  const locale = await getLocale();
  const { home, metadata, games, slider, forum } = await getMessages();

  /** Tells search engines who we are: the site's name (so results show "RecompAchievements" rather
   *  than the URL) and the organization behind it, with its logo and official profiles, so it isn't
   *  confused with similarly named projects.
  **/
  const organizationId = `${siteConfig.url}/#organization`;
  const structuredData = {
    "@context": "https://schema.org",
    "@graph": [
      {
        "@type": "Organization",
        "@id": organizationId,
        name: siteConfig.name,
        url: `${siteConfig.url}/`,
        logo: `${siteConfig.url}/apple-icon.png`,
        email: siteConfig.contactEmail,
        sameAs: Object.values(siteConfig.social),
      },
      {
        "@type": "WebSite",
        name: siteConfig.name,
        alternateName: "Recomp Achievements",
        url: `${siteConfig.url}/`,
        description: metadata.description,
        inLanguage: htmlLang[locale],
        publisher: { "@id": organizationId },
      },
    ],
  };

  return (
    <div className="mx-auto flex max-w-7xl flex-col gap-16 px-4 py-10 sm:px-6 sm:py-14">
      <JsonLd data={structuredData} />
      {/** A compact hero: a one-line title, the slogan with the calls to action beside it on desktop,
       *  and the community stats as a strip right under it.
      **/}
      <div className="flex flex-col gap-8 sm:gap-10">
        <section className="flex flex-col gap-3">
          <h1 className="font-display text-4xl leading-tight font-bold tracking-tight sm:text-5xl lg:text-6xl">
            {rich(home.title, {
              highlight: <span className="text-accent">{home.titleHighlight}</span>,
            })}
          </h1>
          <div className="flex flex-col gap-5 lg:flex-row lg:items-center lg:justify-between lg:gap-8">
            <p className="max-w-2xl text-base text-muted sm:text-lg lg:text-xl">{home.intro}</p>
            <div className="flex flex-wrap gap-3 lg:shrink-0 lg:flex-nowrap">
              <Suspense
                fallback={
                  <div className="invisible">
                    <SignUpButton />
                  </div>
                }
              >
                <JoinButton />
              </Suspense>
              <ButtonLink href={siteConfig.social.discord} variant="secondary" external>
                <PlatformIcon platform="discord" />
                {home.joinDiscord}
              </ButtonLink>
            </div>
          </div>
        </section>

        <section aria-label={home.stats.heading} className="flex flex-col gap-2">
          <Suspense fallback={<CommunityStatsSkeleton label={home.stats.loading} />}>
            <CommunityStats />
          </Suspense>
          <p className="text-right text-xs text-subtle">{home.stats.note}</p>
        </section>
      </div>

      <section aria-labelledby="slider-heading" className="flex flex-col gap-6">
        <h2 id="slider-heading" className="font-display text-2xl font-semibold">
          {slider.heading}
        </h2>
        <Suspense fallback={<FeaturedSliderSkeleton label={games.loading} />}>
          <FeaturedSlider />
        </Suspense>
      </section>

      <section aria-labelledby="playing-heading" className="flex flex-col gap-6">
        <h2 id="playing-heading" className="font-display text-2xl font-semibold">
          {home.playing.heading}
        </h2>
        <Suspense fallback={<PlayingNowSkeleton label={home.playing.loading} />}>
          <PlayingNow />
        </Suspense>
      </section>

      {/** Its own <section> and heading, so the whole block is left out when no game is ready. **/}
      <Suspense fallback={<ReadyToPlaySkeleton />}>
        <ReadyToPlay />
      </Suspense>

      <section aria-labelledby="games-heading" className="flex flex-col gap-6">
        <div className="flex flex-wrap items-baseline justify-between gap-3">
          <h2 id="games-heading" className="font-display text-2xl font-semibold">
            {home.allGamesHeading}
          </h2>
          <Link href={localizePath(locale, "/games")} className="text-sm text-accent hover:text-accent-strong">
            {home.browseAll} <span aria-hidden="true">→</span>
          </Link>
        </div>
        {/** The home page shows six games; the full list lives on /games, linked above. **/}
        <Suspense fallback={<GameGridSkeleton count={6} label={games.loading} />}>
          <GameGrid limit={6} unavailable={home.gamesUnavailable} />
        </Suspense>
        {/** Short credit for the art in the grid and slider; each game page lists every artist. **/}
        <p className="text-sm text-muted">
          {rich(home.artSource, {
            source: (
              <ExternalLink href="https://www.steamgriddb.com/" className="text-foreground underline hover:text-accent">
                <span translate="no">SteamGridDB</span>
              </ExternalLink>
            ),
          })}
        </p>
      </section>

      <section aria-labelledby="news-heading" className="flex flex-col gap-4">
        <h2 id="news-heading" className="font-display text-2xl font-semibold">
          <CategoryTitleLink href={localizePath(locale, `/forum/${siteConfig.newsCategory}`)} categoryKey={siteConfig.newsCategory}>
            {home.newsHeading}
          </CategoryTitleLink>
        </h2>
        <Suspense fallback={<LatestNewsSkeleton label={forum.loading} />}>
          <LatestNews />
        </Suspense>
      </section>
    </div>
  );
}
