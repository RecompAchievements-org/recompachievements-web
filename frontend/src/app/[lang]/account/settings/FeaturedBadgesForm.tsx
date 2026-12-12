"use client";

import { useActionState, useState } from "react";
import { FormMessage, SubmitButton } from "@/components/auth/FormParts";
import { secondaryButton } from "@/components/dev/DevParts";
import { BadgeIcon } from "@/components/profile/BadgeIcon";
import { Badge as Tag } from "@/components/ui/Badge";
import { interpolate } from "@/i18n/format";
import type { Messages } from "@/i18n/server";
import { bannerBadgeLimit, photoBadgeLimit, type Badge } from "@/lib/badges";
import { cx } from "@/lib/cx";
import { featuredBadgesAction, type FeaturedBadgesState } from "./actions";

type Copy = Messages["auth"]["badges"];
type Place = "banner" | "photo";

const smallButton = cx(secondaryButton, "min-h-11 min-w-11 px-3 text-sm");
const limits: Record<Place, number> = { banner: bannerBadgeLimit, photo: photoBadgeLimit };

/** Chooses the badges the profile features: an ordered list for the badges card (one to six) and
 *  one for the photo (up to three). Buttons add, remove, and reorder, so it works with touch and the
 *  keyboard; the lists are sent in order and checked again by the server.
**/
export function FeaturedBadgesForm({
  held,
  banner: savedBanner,
  photo: savedPhoto,
  copy,
  rarityLabels,
  errors,
}: {
  held: Badge[];
  banner: string[];
  photo: string[];
  copy: Copy;
  rarityLabels: Messages["rarity"];
  errors: Record<string, string>;
}) {
  const [state, formAction] = useActionState(featuredBadgesAction, { status: "idle" } satisfies FeaturedBadgesState);
  const [chosen, setChosen] = useState<Record<Place, string[]>>({ banner: savedBanner, photo: savedPhoto });
  const byKey = new Map(held.map((badge) => [badge.key, badge]));

  function toggle(place: Place, key: string) {
    setChosen((current) => {
      const list = current[place];
      const next = list.includes(key) ? list.filter((item) => item !== key) : list.length < limits[place] ? [...list, key] : list;
      return { ...current, [place]: next };
    });
  }

  function move(place: Place, index: number, step: -1 | 1) {
    setChosen((current) => {
      const list = [...current[place]];
      const target = index + step;
      if (target < 0 || target >= list.length) return current;
      [list[index], list[target]] = [list[target], list[index]];
      return { ...current, [place]: list };
    });
  }

  return (
    <form action={formAction} className="flex flex-col gap-5">
      {chosen.banner.map((key) => (
        <input key={`banner-${key}`} type="hidden" name="banner" value={key} />
      ))}
      {chosen.photo.map((key) => (
        <input key={`photo-${key}`} type="hidden" name="photo" value={key} />
      ))}

      <ul className="flex flex-col divide-y divide-border rounded-xl border border-border">
        {held.map((badge) => (
          <li key={badge.key} className="flex flex-col gap-3 p-3 sm:flex-row sm:items-center">
            <div className="flex min-w-0 flex-1 items-center gap-3">
              <BadgeIcon badgeKey={badge.key} kind={badge.kind} rarity={badge.rarity} className="h-auto w-8" />
              <div className="flex min-w-0 flex-col gap-1">
                <p className="text-sm font-semibold wrap-anywhere">{badge.name}</p>
                <Tag tone={badge.rarity} className="self-start">
                  {rarityLabels[badge.rarity]}
                </Tag>
              </div>
            </div>
            <div className="flex gap-2">
              {(["banner", "photo"] as const).map((place) => {
                const on = chosen[place].includes(badge.key);
                return (
                  <button
                    key={place}
                    type="button"
                    aria-pressed={on}
                    aria-label={interpolate(place === "banner" ? copy.toggleCard : copy.togglePhoto, { badge: badge.name })}
                    disabled={!on && chosen[place].length >= limits[place]}
                    onClick={() => toggle(place, badge.key)}
                    className={cx(smallButton, "flex-1 sm:flex-none", on && "border-accent text-accent")}
                  >
                    {place === "banner" ? copy.card : copy.photo}
                  </button>
                );
              })}
            </div>
          </li>
        ))}
      </ul>

      <div className="grid gap-4 sm:grid-cols-2">
        {(["banner", "photo"] as const).map((place) => (
          <section key={place} className="flex flex-col gap-2">
            <h3 className="text-sm font-semibold">
              {interpolate(place === "banner" ? copy.cardList : copy.photoList, { count: chosen[place].length, max: limits[place] })}
            </h3>
            {chosen[place].length === 0 ? (
              <p className="rounded-lg border border-dashed border-border px-3 py-4 text-center text-sm text-subtle">
                {place === "banner" ? copy.cardEmpty : copy.photoEmpty}
              </p>
            ) : (
              <ol className="flex flex-col gap-2">
                {chosen[place].map((key, index) => {
                  const badge = byKey.get(key);
                  if (!badge) return null;
                  return (
                    <li key={key} className="flex items-center gap-2 rounded-lg border border-border p-2">
                      <BadgeIcon badgeKey={badge.key} kind={badge.kind} rarity={badge.rarity} className="h-auto w-6" />
                      <span className="min-w-0 flex-1 truncate text-sm">{badge.name}</span>
                      <button
                        type="button"
                        aria-label={interpolate(copy.moveUp, { badge: badge.name })}
                        disabled={index === 0}
                        onClick={() => move(place, index, -1)}
                        className={smallButton}
                      >
                        ↑
                      </button>
                      <button
                        type="button"
                        aria-label={interpolate(copy.moveDown, { badge: badge.name })}
                        disabled={index === chosen[place].length - 1}
                        onClick={() => move(place, index, 1)}
                        className={smallButton}
                      >
                        ↓
                      </button>
                      <button
                        type="button"
                        aria-label={interpolate(copy.remove, { badge: badge.name })}
                        onClick={() => toggle(place, key)}
                        className={smallButton}
                      >
                        ×
                      </button>
                    </li>
                  );
                })}
              </ol>
            )}
          </section>
        ))}
      </div>

      <FormMessage
        tone={state.status === "saved" ? "success" : "danger"}
        message={state.status === "error" ? (errors[state.error] ?? errors.unavailable) : state.status === "saved" ? copy.saved : null}
      />
      <SubmitButton
        variant="secondary"
        label={copy.save}
        pendingLabel={copy.saving}
        ready={chosen.banner.length > 0}
        className="w-full sm:w-auto sm:self-start"
      />
    </form>
  );
}
