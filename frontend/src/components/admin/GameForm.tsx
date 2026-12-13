"use client";

import { useId, useState } from "react";
import { Field, inputClasses } from "@/components/auth/FormParts";
import { CreditsFields } from "@/components/dev/CreditsFields";
import { hasFieldError, PendingButton } from "@/components/dev/DevParts";
import type { AdminGame, ArtImage, ArtMode } from "@/lib/api/admin";
import { cx } from "@/lib/cx";
import { AdminMessage, useAdminForm, type AdminCopy } from "./AdminParts";
import type { Choice } from "./CreateGameForm";

const modes: ArtMode[] = ["auto", "none", "custom"];
const images = ["cover", "hero", "icon"] as const;

type Editable = Pick<AdminGame, "slug" | "title" | "originalPlatform" | "originalGame" | "featured" | "displayOrder" | "artMode" | "cover" | "hero" | "icon" | "credits">;

/** The fields only admins edit. The custom images stay in the form while another art mode is
 *  picked, so switching back doesn't lose them; the action sends them only for "custom".
**/
export function GameForm({ game, copy, consoles }: { game: Editable; copy: AdminCopy; consoles: Choice[] }) {
  const { state, pending, onSubmit } = useAdminForm();
  const [mode, setMode] = useState<ArtMode>(game.artMode);
  const id = useId();
  const text = copy.identity;
  const error = (field: string) => (hasFieldError(state, field) ? copy.fieldError : null);
  const invalid = (field: string) => hasFieldError(state, field) || undefined;

  return (
    <form onSubmit={onSubmit} className="flex flex-col gap-5">
      <input type="hidden" name="op" value="update_game" />
      <input type="hidden" name="slug" value={game.slug} />
      <AdminMessage state={state} copy={copy} />

      <div className="grid grid-cols-1 gap-5 sm:grid-cols-2">
        <Field id={`${id}-title`} label={text.title} error={error("title")}>
          <input id={`${id}-title`} name="title" required maxLength={120} defaultValue={game.title} aria-invalid={invalid("title")} className={inputClasses} />
        </Field>
        <Field id={`${id}-console`} label={text.originalPlatform} error={error("originalPlatform")}>
          <select
            id={`${id}-console`}
            name="originalPlatform"
            required
            defaultValue={game.originalPlatform}
            aria-invalid={invalid("originalPlatform")}
            className={inputClasses}
            translate="no"
          >
            {consoles.map((console) => (
              <option key={console.id} value={console.id}>
                {console.name}
              </option>
            ))}
          </select>
        </Field>
        <Field id={`${id}-original`} label={text.originalGame} error={error("originalGame")}>
          <input id={`${id}-original`} name="originalGame" required maxLength={120} defaultValue={game.originalGame} aria-invalid={invalid("originalGame")} className={inputClasses} />
        </Field>
        <Field id={`${id}-order`} label={text.displayOrder} hint={text.displayOrderHint} error={error("displayOrder")}>
          <input
            id={`${id}-order`}
            name="displayOrder"
            type="number"
            inputMode="numeric"
            required
            min={0}
            max={10000}
            defaultValue={game.displayOrder}
            aria-invalid={invalid("displayOrder")}
            className={inputClasses}
          />
        </Field>
      </div>

      <label className="inline-flex min-h-11 items-center gap-2 self-start">
        <input type="checkbox" name="featured" defaultChecked={game.featured} className="size-4 accent-accent" />
        <span>{text.featured}</span>
      </label>

      <fieldset className="flex flex-col gap-2">
        <legend className="mb-2 text-sm font-semibold">{text.art}</legend>
        {modes.map((value) => (
          <label key={value} className="inline-flex min-h-11 items-center gap-2">
            <input type="radio" name="artMode" value={value} checked={mode === value} onChange={() => setMode(value)} className="size-4 shrink-0 accent-accent" />
            <span>{text.artModes[value]}</span>
          </label>
        ))}
        {error("artMode") && <p className="text-sm text-danger">{error("artMode")}</p>}
      </fieldset>

      <div hidden={mode !== "custom"} className="flex flex-col gap-5">
        <p className="text-sm leading-relaxed text-muted">{text.imagesHint}</p>
        {images.map((image) => (
          <ImageFields key={image} id={`${id}-${image}`} name={image} legend={text.images[image]} value={game[image]} copy={copy} flagged={hasFieldError(state, image)} />
        ))}
      </div>

      <CreditsFields
        id={`${id}-credits`}
        initial={game.credits}
        copy={copy.identity.credits}
        fieldError={copy.fieldError}
        invalid={(field) => hasFieldError(state, field)}
      />

      <PendingButton label={text.save} pendingLabel={copy.saving} pending={pending} className="w-full sm:w-auto sm:self-start" />
    </form>
  );
}

function ImageFields({ id, name, legend, value, copy, flagged }: { id: string; name: string; legend: string; value: ArtImage | null; copy: AdminCopy; flagged: boolean }) {
  const text = copy.identity;
  return (
    <fieldset className={cx("flex flex-col gap-3 rounded-xl border p-4", flagged ? "border-danger" : "border-border")}>
      <legend className="px-1 text-sm font-semibold">{legend}</legend>
      {flagged && <p className="text-sm text-danger">{copy.fieldError}</p>}
      <Field id={`${id}-url`} label={text.imageUrl}>
        <input id={`${id}-url`} name={`${name}Url`} type="url" inputMode="url" maxLength={300} defaultValue={value?.url ?? ""} aria-invalid={flagged || undefined} className={inputClasses} />
      </Field>
      <div className="grid grid-cols-1 gap-3 sm:grid-cols-2">
        <Field id={`${id}-source`} label={text.sourceUrl}>
          <input
            id={`${id}-source`}
            name={`${name}SourceUrl`}
            type="url"
            inputMode="url"
            maxLength={300}
            defaultValue={value?.sourceUrl ?? ""}
            aria-invalid={flagged || undefined}
            className={inputClasses}
          />
        </Field>
        <Field id={`${id}-author`} label={text.author}>
          <input id={`${id}-author`} name={`${name}Author`} maxLength={64} defaultValue={value?.author ?? ""} aria-invalid={flagged || undefined} className={inputClasses} />
        </Field>
      </div>
    </fieldset>
  );
}
