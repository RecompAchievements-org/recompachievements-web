import type { Metadata } from "next";
import Link from "next/link";
import { redirect } from "next/navigation";
import { Suspense, type ReactNode } from "react";
import { FormMessage, SubmitButton } from "@/components/auth/FormParts";
import { PlatformIcon } from "@/components/auth/PlatformIcon";
import { platformNames } from "@/components/auth/platformNames";
import { Badge } from "@/components/ui/Badge";
import { Card } from "@/components/ui/Card";
import { Skeleton, SkeletonText } from "@/components/ui/Skeleton";
import { localizePath, type Locale } from "@/i18n/config";
import { formatDate, interpolate } from "@/i18n/format";
import { rich } from "@/i18n/rich";
import { getLocale, getMessages } from "@/i18n/server";
import { getMyBadges, getMyMedals, getPlatforms, platforms, type MyBadges, type MyMedals, type Platform } from "@/lib/api/accounts";
import { getConnectedGames, type ConnectedGame } from "@/lib/api/deviceLinks";
import { isAuthError } from "@/lib/auth/forms";
import { getCurrentAccount, getEmailOffer, visitor } from "@/lib/auth/session";
import { siteConfig } from "@/lib/site";
import { startPlatform } from "../../auth/actions";
import { dismissEmailOffer, emailPreferencesAction, presenceVisibilityAction, signOutAction } from "./actions";
import { DisconnectButton } from "./DisconnectButton";
import { AddEmailForm } from "./EmailForms";
import { FeaturedBadgesForm } from "./FeaturedBadgesForm";
import { FeaturedMedalsForm } from "./FeaturedMedalsForm";
import { PasswordLinkForm } from "./PasswordLinkForm";
import { PhotoForm } from "./PhotoForm";
import { RevokeGameButton } from "./RevokeGameButton";

export async function generateMetadata(): Promise<Metadata> {
  const { auth } = await getMessages();
  return { title: auth.settings.metaTitle, robots: { index: false, follow: false } };
}

export default async function SettingsPage({ searchParams }: PageProps<"/[lang]/account/settings">) {
  const { auth } = await getMessages();

  return (
    <div className="mx-auto flex w-full max-w-2xl flex-col gap-6 px-4 py-12 sm:px-6 sm:py-16">
      <h1 className="font-display text-3xl font-bold tracking-tight sm:text-4xl">{auth.settings.title}</h1>
      {/** Private: depends on who is signed in, so it renders per request. **/}
      <Suspense fallback={<SettingsSkeleton label={auth.settings.loading} />}>
        <SettingsPanel searchParams={searchParams} />
      </Suspense>
    </div>
  );
}

async function SettingsPanel({ searchParams }: Pick<PageProps<"/[lang]/account/settings">, "searchParams">) {
  const locale = await getLocale();
  const { auth, moderation, rarity, profile } = await getMessages();
  const account = await getCurrentAccount();
  if (!account) redirect(localizePath(locale, "/sign-in"));

  const { error } = await searchParams;
  const offer = account.canCollectAchievements ? null : await getEmailOffer();
  const copy = auth.account;
  const settings = auth.settings;

  // Platforms the API offers, plus any already connected (so they can still be disconnected).
  let offered: Platform[] = [];
  try {
    offered = await getPlatforms();
  } catch (caught) {
    console.error("Loading sign-in platforms failed", caught);
  }
  const connected: Record<Platform, boolean> = { discord: account.discordConnected, github: account.githubConnected };
  const shown = platforms.filter((platform) => offered.includes(platform) || connected[platform]);

  // Null when the list couldn't be loaded, so the section says so instead of showing none.
  let games: ConnectedGame[] | null = null;
  let badges: MyBadges | null = null;
  let medals: MyMedals | null = null;
  const context = await visitor();
  const [gamesResult, badgesResult, medalsResult] = await Promise.allSettled([getConnectedGames(context), getMyBadges(locale, context), getMyMedals(context)]);
  if (gamesResult.status === "fulfilled" && gamesResult.value.ok) games = gamesResult.value.data;
  else if (gamesResult.status === "rejected") console.error("Loading connected games failed", gamesResult.reason);
  if (badgesResult.status === "fulfilled" && badgesResult.value.ok) badges = badgesResult.value.data;
  else if (badgesResult.status === "rejected") console.error("Loading badges failed", badgesResult.reason);
  if (medalsResult.status === "fulfilled" && medalsResult.value.ok) medals = medalsResult.value.data;
  else if (medalsResult.status === "rejected") console.error("Loading medals failed", medalsResult.reason);

  return (
    <div className="flex flex-col gap-6">
      {typeof error === "string" && isAuthError(error) && <FormMessage message={auth.errors[error]} />}

      <Section title={copy.profileHeading}>
        <dl className="grid grid-cols-[minmax(0,1fr)] gap-x-6 gap-y-3 sm:grid-cols-[auto_minmax(0,1fr)]">
          <InfoRow label={copy.usernameLabel}>
            <span className="flex flex-wrap items-center gap-x-3 gap-y-1">
              <span className="wrap-anywhere">{account.username}</span>
              {account.isAlphaTester && <Badge tone="gold">{copy.alphaTester}</Badge>}
            </span>
          </InfoRow>
          <InfoRow label={copy.accountTypeLabel}>{moderation.actions.roles[account.role]}</InfoRow>
          <InfoRow label={copy.memberSinceLabel}>{longDate(locale, account.createdAt)}</InfoRow>
          <InfoRow label={copy.lastActivityLabel}>{longDate(locale, account.lastActivityAt)}</InfoRow>
        </dl>
      </Section>

      {/** Shown to every player, so the absence of a penalty is stated as clearly as one. **/}
      <Section title={copy.standingHeading}>
        {account.isMuted && account.mutedUntil ? (
          <div className="flex flex-col gap-3">
            <div className="flex flex-wrap items-center gap-3">
              <Badge tone="gold">{copy.standingMutedBadge}</Badge>
              <span className="text-sm font-semibold">
                {interpolate(copy.standingMutedUntil, {
                  date: formatDate(locale, new Date(account.mutedUntil), { dateStyle: "long", timeStyle: "short", timeZone: "UTC" }),
                })}
              </span>
            </div>
            <p className="text-sm leading-relaxed text-muted">{copy.standingMutedBody}</p>
            <p className="text-sm leading-relaxed text-muted">
              {rich(copy.standingAppeal, {
                email: (
                  <a href={`mailto:${siteConfig.contactEmail}`} className="text-accent underline hover:text-accent-strong">
                    {siteConfig.contactEmail}
                  </a>
                ),
              })}
            </p>
          </div>
        ) : (
          <div className="flex flex-wrap items-center gap-3">
            <Badge tone="success">{copy.standingNone}</Badge>
            <span className="text-sm text-muted">{copy.standingGood}</span>
          </div>
        )}
      </Section>

      <Section title={auth.photo.heading} intro={auth.photo.intro}>
        {account.canCollectAchievements ? (
          <PhotoForm
            avatar={account.avatar}
            muted={account.isMuted}
            messages={auth.photo}
            errors={auth.errors}
            rulesHref={localizePath(locale, "/rules")}
          />
        ) : (
          <p className="text-sm text-subtle">{auth.photo.needsEmail}</p>
        )}
      </Section>

      <Section title={auth.badges.heading} intro={auth.badges.intro}>
        {badges === null ? (
          <p className="text-sm text-danger">{auth.badges.unavailable}</p>
        ) : badges.held.length === 0 ? (
          <p className="text-sm text-subtle">{auth.badges.none}</p>
        ) : (
          <FeaturedBadgesForm
            held={badges.held}
            banner={badges.banner}
            photo={badges.photo}
            copy={auth.badges}
            rarityLabels={rarity}
            errors={auth.errors}
          />
        )}
      </Section>

      <Section title={auth.medals.heading} intro={auth.medals.intro}>
        {medals === null ? (
          <p className="text-sm text-danger">{auth.medals.unavailable}</p>
        ) : medals.held.length === 0 ? (
          <p className="text-sm text-subtle">{auth.medals.none}</p>
        ) : (
          <FeaturedMedalsForm
            held={medals.held}
            chosen={{ platinum: medals.platinum, gold: medals.gold, silver: medals.silver }}
            copy={auth.medals}
            tierNames={profile.medalTiers}
            errors={auth.errors}
          />
        )}
      </Section>

      <Section title={copy.emailHeading}>
        {account.canCollectAchievements ? (
          <div className="flex flex-col gap-1">
            <p className="font-semibold wrap-anywhere">{account.email}</p>
            <p className="text-sm text-success">{copy.emailConfirmed}</p>
          </div>
        ) : (
          <div className="flex flex-col gap-5">
            {offer && (
              <div className="flex flex-col gap-3 rounded-lg border border-accent/40 bg-surface-raised p-4">
                <h3 className="font-semibold">{copy.offerTitle}</h3>
                <p className="text-sm text-muted">
                  {rich(copy.offerBody, {
                    email: <strong className="text-foreground wrap-anywhere">{offer.email}</strong>,
                    platform: <span translate="no">{platformNames[offer.platform]}</span>,
                  })}
                </p>
                <div className="flex flex-col gap-3 sm:flex-row sm:items-start">
                  <AddEmailForm locale={locale} messages={auth} offer={offer.email} />
                  <form action={dismissEmailOffer}>
                    <input type="hidden" name="locale" value={locale} />
                    <SubmitButton variant="secondary" label={copy.offerDismiss} pendingLabel={copy.offerDismiss} className="w-full sm:w-auto" />
                  </form>
                </div>
              </div>
            )}
            <p className="text-gold">{copy.noEmailBody}</p>
            <AddEmailForm locale={locale} messages={auth} />
          </div>
        )}
      </Section>

      <Section title={copy.notificationsHeading} intro={copy.notificationsIntro}>
        {account.canCollectAchievements ? (
          <form action={emailPreferencesAction} className="flex flex-col gap-4">
            <input type="hidden" name="locale" value={locale} />
            <label className="flex items-start gap-3 text-sm">
              <input type="checkbox" name="wallComments" defaultChecked={account.wallCommentEmails} className="mt-0.5 size-4 accent-accent" />
              <span>{copy.wallCommentsLabel}</span>
            </label>
            <SubmitButton variant="secondary" label={copy.notificationsSave} pendingLabel={copy.notificationsSaving} className="w-full sm:w-auto sm:self-start" />
          </form>
        ) : (
          <p className="text-sm text-subtle">{copy.notificationsNeedEmail}</p>
        )}
      </Section>

      <Section title={copy.privacyHeading} intro={copy.privacyIntro}>
        <form action={presenceVisibilityAction} className="flex flex-col gap-4">
          <input type="hidden" name="locale" value={locale} />
          <label className="flex items-start gap-3 text-sm">
            <input type="checkbox" name="showPresence" defaultChecked={account.showPresence} className="mt-0.5 size-4 accent-accent" />
            <span>{copy.showPresenceLabel}</span>
          </label>
          <SubmitButton variant="secondary" label={copy.notificationsSave} pendingLabel={copy.notificationsSaving} className="w-full sm:w-auto sm:self-start" />
        </form>
      </Section>

      {shown.length > 0 && (
        <Section title={copy.platformsHeading} intro={copy.platformsIntro}>
          <ul className="flex flex-col divide-y divide-border">
            {shown.map((platform) => (
              <li key={platform} className="flex flex-col gap-3 py-3 first:pt-0 last:pb-0 sm:flex-row sm:items-center sm:justify-between">
                <div className="flex flex-wrap items-center gap-3">
                  <span className="inline-flex items-center gap-2 font-semibold" translate="no">
                    <PlatformIcon platform={platform} />
                    {platformNames[platform]}
                  </span>
                  <Badge tone={connected[platform] ? "success" : "neutral"}>
                    {connected[platform] ? copy.connected : copy.notConnected}
                  </Badge>
                </div>
                {connected[platform] ? (
                  <DisconnectButton platform={platform} locale={locale} messages={copy} />
                ) : (
                  <form action={startPlatform}>
                    <input type="hidden" name="platform" value={platform} />
                    <input type="hidden" name="mode" value="connect" />
                    <input type="hidden" name="locale" value={locale} />
                    <SubmitButton
                      variant="secondary"
                      icon={<PlatformIcon platform={platform} />}
                      label={copy.connect}
                      pendingLabel={copy.connect}
                      className="w-full sm:w-auto"
                    />
                  </form>
                )}
              </li>
            ))}
          </ul>
        </Section>
      )}

      <Section title={copy.gamesHeading} intro={copy.gamesIntro}>
        {games === null ? (
          <p className="text-sm text-danger">{copy.gamesUnavailable}</p>
        ) : games.length === 0 ? (
          <p className="text-sm text-subtle">
            {rich(copy.gamesEmpty, {
              link: (
                <Link href={localizePath(locale, "/link")} className="text-accent underline hover:text-accent-strong">
                  {copy.gamesLinkPage}
                </Link>
              ),
            })}
          </p>
        ) : (
          <ul className="flex flex-col divide-y divide-border">
            {games.map((game) => (
              <li key={game.id} className="flex flex-col gap-3 py-3 first:pt-0 last:pb-0 sm:flex-row sm:items-center sm:justify-between">
                <div className="flex min-w-0 flex-col gap-1">
                  <Link
                    href={localizePath(locale, `/games/${game.gameSlug}`)}
                    className="font-semibold wrap-anywhere text-accent underline hover:text-accent-strong"
                  >
                    {game.gameTitle}
                  </Link>
                  <span className="text-sm wrap-anywhere">{game.deviceName}</span>
                  <span className="text-sm text-muted">
                    {interpolate(copy.gamesLastUsed, { date: longDate(locale, game.lastUsedAt) })}
                  </span>
                </div>
                <RevokeGameButton id={game.id} game={game.gameTitle} device={game.deviceName} locale={locale} messages={copy} />
              </li>
            ))}
          </ul>
        )}
      </Section>

      {/** The wording depends on whether this changes a password or sets the account's first one. **/}
      <Section title={account.hasPassword ? settings.changePasswordHeading : settings.setPasswordHeading}>
        <p className="text-muted">{account.hasPassword ? settings.changePasswordBody : settings.setPasswordBody}</p>
        {account.canCollectAchievements ? (
          <PasswordLinkForm
            locale={locale}
            label={account.hasPassword ? settings.changePasswordButton : settings.setPasswordButton}
            messages={auth}
          />
        ) : (
          <p className="text-sm text-subtle">{settings.passwordNeedsEmail}</p>
        )}
      </Section>

      <form action={signOutAction}>
        <input type="hidden" name="locale" value={locale} />
        <SubmitButton variant="secondary" label={copy.signOut} pendingLabel={copy.signingOut} className="w-full sm:w-auto" />
      </form>
    </div>
  );
}

function InfoRow({ label, children }: { label: string; children: ReactNode }) {
  return (
    <>
      <dt className="text-sm text-muted">{label}</dt>
      <dd className="-mt-2 font-semibold sm:mt-0">{children}</dd>
    </>
  );
}

const longDate = (locale: Locale, value: string) => formatDate(locale, new Date(value), { dateStyle: "long", timeZone: "UTC" });

function Section({ title, intro, children }: { title: string; intro?: string; children: ReactNode }) {
  return (
    <Card className="flex flex-col gap-4 p-5 sm:p-6">
      <div className="flex flex-col gap-1">
        <h2 className="font-display text-xl font-semibold">{title}</h2>
        {intro && <p className="text-sm text-muted">{intro}</p>}
      </div>
      {children}
    </Card>
  );
}

// Same cards as the loaded page (heading plus a few lines each), so nothing shifts when it arrives.
function SettingsSkeleton({ label }: { label: string }) {
  return (
    <div role="status" aria-label={label} className="flex flex-col gap-6">
      {[4, 1, 3, 4, 2, 2, 3, 2, 2].map((lines, index) => (
        <Card key={index} className="flex flex-col gap-4 p-5 sm:p-6">
          <SkeletonText widths={["w-32"]} className="font-display text-xl" />
          <SkeletonText widths={Array.from({ length: lines }, (_, line) => (line === lines - 1 ? "w-1/2" : "w-full"))} />
        </Card>
      ))}
      <Skeleton className="h-11 w-full rounded-lg sm:w-28" />
    </div>
  );
}
