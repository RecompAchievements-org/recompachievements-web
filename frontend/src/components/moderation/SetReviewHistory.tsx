import Link from "next/link";
import { Badge } from "@/components/ui/Badge";
import { Card } from "@/components/ui/Card";
import { localizePath, type Locale } from "@/i18n/config";
import { formatNumber, interpolate, plural } from "@/i18n/format";
import type { Messages } from "@/i18n/server";
import type { SetReviewEntry } from "@/lib/api/setReviews";
import { formatModerationDate } from "./ModerationShell";

// Past set review decisions; with showGame, each one links to its game's review page.
export function SetReviewHistory({ entries, locale, messages, showGame = false }: { entries: SetReviewEntry[]; locale: Locale; messages: Messages; showGame?: boolean }) {
  const copy = messages.moderation;
  const text = copy.sets;
  if (entries.length === 0) return <p className="rounded-xl border border-dashed border-border px-5 py-8 text-center text-sm text-muted">{text.noRecent}</p>;

  return (
    <ul className="flex flex-col gap-3">
      {entries.map((entry) => (
        <li key={entry.id}>
          <Card className="flex flex-col gap-2 p-4">
            <div className="flex flex-wrap items-center gap-2">
              <Badge tone={entry.decision === "approved" ? "success" : entry.decision === "approved_preview" ? "accent" : "gold"}>{text.decisions[entry.decision]}</Badge>
              <span className="text-sm text-subtle">{formatModerationDate(locale, entry.createdAt)}</span>
            </div>
            <p className="text-sm text-muted wrap-anywhere">
              <span className="font-semibold text-foreground">{entry.reviewerUsername ?? copy.deletedAccount}</span>
              {showGame && entry.gameSlug && (
                <>
                  {" → "}
                  <Link href={localizePath(locale, `/moderation/sets/${entry.gameSlug}`)} className="text-accent underline hover:text-accent-strong">
                    {entry.gameTitle ?? entry.gameSlug}
                  </Link>
                </>
              )}
            </p>
            <p className="text-xs text-subtle">
              {plural(locale, entry.achievementCount, messages.games.achievementCount)} · {interpolate(text.revision, { revision: formatNumber(locale, entry.revision) })}
            </p>
            {entry.note && <p className="text-sm leading-relaxed wrap-anywhere whitespace-pre-line">{entry.note}</p>}
          </Card>
        </li>
      ))}
    </ul>
  );
}
