import Link from "next/link";
import { Fragment, type ReactNode } from "react";
import { ProfilePhoto } from "@/components/profile/ProfilePhoto";
import { ExternalLink } from "@/components/ui/ExternalLink";
import { localizePath, type Locale } from "@/i18n/config";
import { rich } from "@/i18n/rich";
import { getLocale, getMessages } from "@/i18n/server";
import type { GameCredits as Credits } from "@/lib/api/games";

const chipClasses = "inline-flex min-h-9 max-w-full items-center gap-2 rounded-full border border-border bg-surface py-1 text-sm font-medium";
const linkChipClasses = `${chipClasses} transition-colors hover:border-accent hover:text-accent`;
// How many developer photos the compact line stacks before the names.
const stackedPhotos = 3;

// Joins names the way each language lists them ("A, B and C", "A, B y C", "A, B e C").
function joinNames(locale: Locale, names: ReactNode[]): ReactNode {
  const placeholders = names.map((_, index) => `\u0000${index}\u0000`);
  return new Intl.ListFormat(locale, { style: "long", type: "conjunction" }).formatToParts(placeholders).map((part, index) => {
    const match = part.type === "element" ? part.value.match(/^\u0000(\d+)\u0000$/) : null;
    return <Fragment key={index}>{match ? names[Number(match[1])] : part.value}</Fragment>;
  });
}

/** Who made a recomp: its developer accounts (photo and username, linking to their profile) and the
 *  names its developers or an admin credit for people without an account (linked when they have a
 *  link). The full version is a labeled row of chips for the game page; the compact one is a
 *  one-line "By …" for cards (cut off with an ellipsis when long). Renders nothing when nobody is
 *  credited.
**/
export async function GameCredits({ credits, compact = false }: { credits: Credits; compact?: boolean }) {
  const { developers, others } = credits;
  if (developers.length === 0 && others.length === 0) return null;
  const locale = await getLocale();
  const { game } = await getMessages();
  const text = game.credits;
  const profile = (username: string) => localizePath(locale, `/account/${username}`);

  if (compact) {
    const names = [
      ...developers.map((developer) => (
        <Link key={`developer:${developer.username}`} href={profile(developer.username)} className="font-medium text-foreground hover:text-accent">
          {developer.username}
        </Link>
      )),
      ...others.map((credit) =>
        credit.url ? (
          <ExternalLink key={`credit:${credit.name}`} href={credit.url} className="font-medium text-foreground hover:text-accent">
            {credit.name}
          </ExternalLink>
        ) : (
          <span key={`credit:${credit.name}`} className="font-medium text-foreground">
            {credit.name}
          </span>
        ),
      ),
    ];
    return (
      <p className="flex items-center gap-1.5 text-xs leading-relaxed text-muted">
        {developers.length > 0 && (
          <span aria-hidden="true" className="flex shrink-0 -space-x-2">
            {developers.slice(0, stackedPhotos).map((developer) => (
              <ProfilePhoto key={developer.username} avatar={developer.avatar} className="size-4 rounded-full ring-2 ring-surface" />
            ))}
          </span>
        )}
        <span className="min-w-0 truncate">{rich(text.by, { names: joinNames(locale, names) })}</span>
      </p>
    );
  }

  return (
    <div className="flex flex-col gap-2">
      <p className="text-xs font-semibold tracking-wide text-subtle uppercase">{text.heading}</p>
      <ul className="flex flex-wrap gap-2">
        {developers.map((developer) => (
          <li key={`developer:${developer.username}`} className="max-w-full">
            <Link href={profile(developer.username)} className={`${linkChipClasses} pr-3 pl-1`}>
              <ProfilePhoto avatar={developer.avatar} className="size-7 rounded-full" />
              <span className="min-w-0 wrap-anywhere">{developer.username}</span>
            </Link>
          </li>
        ))}
        {others.map((credit) => (
          <li key={`credit:${credit.name}`} className="max-w-full">
            {credit.url ? (
              <ExternalLink href={credit.url} className={`${linkChipClasses} px-3`}>
                <span className="min-w-0 wrap-anywhere">{credit.name}</span>
                <span aria-hidden="true" className="text-muted">↗</span>
              </ExternalLink>
            ) : (
              <span className={`${chipClasses} px-3`}>
                <span className="min-w-0 wrap-anywhere">{credit.name}</span>
              </span>
            )}
          </li>
        ))}
      </ul>
    </div>
  );
}
