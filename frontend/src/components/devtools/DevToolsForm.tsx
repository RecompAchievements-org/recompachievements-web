"use client";

import type { DevOptions, PresenceMock, ReadyMock } from "@/lib/devtools/options";
import { saveDevOptions } from "./actions";

export interface DevToolsLabels {
  toggle: string;
  mockOn: string;
  heading: string;
  intro: string;
  presenceLegend: string;
  presence: Record<PresenceMock, string>;
  stats: string;
  progress: string;
  playtime: string;
  news: string;
  readyLegend: string;
  ready: Record<ReadyMock, string>;
}

const presenceModes: PresenceMock[] = ["off", "busy", "empty"];
const readyModes: ReadyMock[] = ["off", "one", "three"];
const optionClasses = "flex min-h-11 items-center gap-3 text-sm";

/** The local developer menu: a corner button that opens the mock data switches. Every change is
 *  saved at once and the page redraws with the new data.
**/
export function DevToolsForm({ options, labels }: { options: DevOptions; labels: DevToolsLabels }) {
  const mockOn = options.presence !== "off" || options.ready !== "off" || options.stats || options.progress || options.playtime || options.news;

  return (
    <details className="group fixed right-3 bottom-3 z-50 w-72 max-w-[calc(100vw-1.5rem)] rounded-xl border border-border-strong bg-surface-raised shadow-lg">
      <summary className="flex min-h-11 cursor-pointer list-none items-center gap-2 px-4 text-sm font-semibold">
        {/** Code brackets mark it as a developer tool. **/}
        <svg viewBox="0 0 24 24" aria-hidden="true" className="size-4 shrink-0 text-accent" fill="none" stroke="currentColor" strokeWidth="2" strokeLinecap="round" strokeLinejoin="round">
          <path d="m8 7-5 5 5 5M16 7l5 5-5 5M14 4l-4 16" />
        </svg>
        {labels.toggle}
        {mockOn && <span className="rounded-full bg-gold/20 px-2 py-0.5 text-xs text-gold">{labels.mockOn}</span>}
        {/** The menu opens upward from the corner, so the chevron points up while closed. **/}
        <svg viewBox="0 0 12 12" aria-hidden="true" className="ml-auto size-3 shrink-0 text-muted transition-transform group-open:rotate-180">
          <path d="M2.5 7.5 6 4l3.5 3.5" fill="none" stroke="currentColor" strokeWidth="1.5" />
        </svg>
      </summary>
      <form action={saveDevOptions} onChange={(event) => event.currentTarget.requestSubmit()} className="flex max-h-[70vh] flex-col gap-3 overflow-y-auto border-t border-border p-4">
        <p className="font-display text-base font-semibold">{labels.heading}</p>
        <p className="text-xs text-muted">{labels.intro}</p>
        <fieldset className="flex flex-col">
          <legend className="text-sm font-semibold">{labels.presenceLegend}</legend>
          {presenceModes.map((mode) => (
            <label key={mode} className={optionClasses}>
              <input type="radio" name="presence" value={mode} defaultChecked={options.presence === mode} className="size-4 shrink-0 accent-accent" />
              {labels.presence[mode]}
            </label>
          ))}
        </fieldset>
        <fieldset className="flex flex-col">
          <legend className="text-sm font-semibold">{labels.readyLegend}</legend>
          {readyModes.map((mode) => (
            <label key={mode} className={optionClasses}>
              <input type="radio" name="ready" value={mode} defaultChecked={options.ready === mode} className="size-4 shrink-0 accent-accent" />
              {labels.ready[mode]}
            </label>
          ))}
        </fieldset>
        <label className={optionClasses}>
          <input type="checkbox" name="stats" defaultChecked={options.stats} className="size-4 shrink-0 accent-accent" />
          {labels.stats}
        </label>
        <label className={optionClasses}>
          <input type="checkbox" name="progress" defaultChecked={options.progress} className="size-4 shrink-0 accent-accent" />
          {labels.progress}
        </label>
        <label className={optionClasses}>
          <input type="checkbox" name="playtime" defaultChecked={options.playtime} className="size-4 shrink-0 accent-accent" />
          {labels.playtime}
        </label>
        <label className={optionClasses}>
          <input type="checkbox" name="news" defaultChecked={options.news} className="size-4 shrink-0 accent-accent" />
          {labels.news}
        </label>
      </form>
    </details>
  );
}
