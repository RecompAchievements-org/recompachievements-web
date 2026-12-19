"use client";

import { useActionState, useState } from "react";
import { FormMessage, SubmitButton } from "@/components/auth/FormParts";
import { secondaryButton } from "@/components/dev/DevParts";
import { GameArt } from "@/components/game/GameArt";
import { MedalIcon, medalClasses } from "@/components/progress/MedalIcon";
import { interpolate } from "@/i18n/format";
import type { Messages } from "@/i18n/server";
import type { HeldMedal } from "@/lib/api/accounts";
import { cx } from "@/lib/cx";
import { medalFeaturedLimit, medalTiers, type MedalTier } from "@/lib/medals";
import { featuredMedalsAction, type FeaturedMedalsState } from "./actions";

type Copy = Messages["auth"]["medals"];

const smallButton = cx(secondaryButton, "min-h-11 min-w-11 px-3 text-sm");

/** Chooses the games each medal card on the profile features, per tier and in order (up to four
 *  Platinum, one Gold, one Silver). Buttons add, remove, and reorder, so it works with touch and the
 *  keyboard; a card with fewer chosen fills up with the most recent medals.
**/
export function FeaturedMedalsForm({
  held,
  chosen: saved,
  copy,
  tierNames,
  errors,
}: {
  held: HeldMedal[];
  chosen: Record<MedalTier, string[]>;
  copy: Copy;
  tierNames: Record<MedalTier, string>;
  errors: Record<string, string>;
}) {
  const [state, formAction] = useActionState(featuredMedalsAction, { status: "idle" } satisfies FeaturedMedalsState);
  const [chosen, setChosen] = useState(saved);
  const tiers = medalTiers.filter((tier) => held.some((medal) => medal.tier === tier));

  function toggle(tier: MedalTier, slug: string) {
    setChosen((current) => {
      const list = current[tier];
      const next = list.includes(slug) ? list.filter((item) => item !== slug) : list.length < medalFeaturedLimit[tier] ? [...list, slug] : list;
      return { ...current, [tier]: next };
    });
  }

  function move(tier: MedalTier, index: number, step: -1 | 1) {
    setChosen((current) => {
      const list = [...current[tier]];
      const target = index + step;
      if (target < 0 || target >= list.length) return current;
      [list[index], list[target]] = [list[target], list[index]];
      return { ...current, [tier]: list };
    });
  }

  return (
    <form action={formAction} className="flex flex-col gap-5">
      {medalTiers.flatMap((tier) => chosen[tier].map((slug) => <input key={`${tier}-${slug}`} type="hidden" name={tier} value={slug} />))}

      {tiers.map((tier) => {
        const games = held.filter((medal) => medal.tier === tier).map((medal) => medal.game);
        const bySlug = new Map(games.map((game) => [game.slug, game]));
        const picked = chosen[tier].filter((slug) => bySlug.has(slug));
        const others = games.filter((game) => !picked.includes(game.slug));
        const full = picked.length >= medalFeaturedLimit[tier];
        return (
          <section key={tier} className="flex flex-col gap-2">
            <h3 className={cx("flex items-center gap-2 font-semibold", medalClasses[tier])}>
              <MedalIcon tier={tier} className="size-6 shrink-0" />
              {interpolate(copy.cardList, { tier: tierNames[tier], count: picked.length, max: medalFeaturedLimit[tier] })}
            </h3>
            {picked.length === 0 ? (
              <p className="rounded-lg border border-dashed border-border px-3 py-4 text-center text-sm text-subtle">{copy.cardEmpty}</p>
            ) : (
              <ol className="flex flex-col gap-2">
                {picked.map((slug, index) => {
                  const game = bySlug.get(slug)!;
                  return (
                    <li key={slug} className="flex items-center gap-2 rounded-lg border border-border p-2">
                      <GameArt image={game.art?.icon ?? game.art?.cover} game={game} variant="thumb" sizes="32px" className="size-8 shrink-0" />
                      <span translate="no" className="min-w-0 flex-1 truncate text-sm">{game.title}</span>
                      {medalFeaturedLimit[tier] > 1 && (
                        <>
                          <button type="button" aria-label={interpolate(copy.moveUp, { game: game.title })} disabled={index === 0} onClick={() => move(tier, index, -1)} className={smallButton}>
                            ↑
                          </button>
                          <button
                            type="button"
                            aria-label={interpolate(copy.moveDown, { game: game.title })}
                            disabled={index === picked.length - 1}
                            onClick={() => move(tier, index, 1)}
                            className={smallButton}
                          >
                            ↓
                          </button>
                        </>
                      )}
                      <button type="button" aria-label={interpolate(copy.remove, { game: game.title })} onClick={() => toggle(tier, slug)} className={smallButton}>
                        ×
                      </button>
                    </li>
                  );
                })}
              </ol>
            )}
            {others.length > 0 && (
              <ul className="flex flex-col divide-y divide-border rounded-xl border border-border">
                {others.map((game) => (
                  <li key={game.slug} className="flex items-center gap-3 p-2">
                    <GameArt image={game.art?.icon ?? game.art?.cover} game={game} variant="thumb" sizes="32px" className="size-8 shrink-0" />
                    <span translate="no" className="min-w-0 flex-1 text-sm wrap-anywhere">{game.title}</span>
                    <button
                      type="button"
                      aria-label={interpolate(copy.toggle, { game: game.title, tier: tierNames[tier] })}
                      disabled={full}
                      onClick={() => toggle(tier, game.slug)}
                      className={cx(smallButton, "shrink-0")}
                    >
                      {copy.feature}
                    </button>
                  </li>
                ))}
              </ul>
            )}
          </section>
        );
      })}

      <FormMessage
        tone={state.status === "saved" ? "success" : "danger"}
        message={state.status === "error" ? (errors[state.error] ?? errors.unavailable) : state.status === "saved" ? copy.saved : null}
      />
      <SubmitButton variant="secondary" label={copy.save} pendingLabel={copy.saving} className="w-full sm:w-auto sm:self-start" />
    </form>
  );
}
