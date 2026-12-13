"use client";

import { useRef, useState, useSyncExternalStore, type ReactNode } from "react";
import { cx } from "@/lib/cx";
import { GameBackdrop } from "./GameBackdrop";

export interface SliderLabels {
  carousel: string;
  pause: string;
  play: string;
}

export interface SlideRailItem {
  slug: string;
  title: string;
  slideLabel: string;
}

const reducedMotionQuery = "(prefers-reduced-motion: reduce)";

function subscribeToReducedMotion(onChange: () => void) {
  const query = window.matchMedia(reducedMotionQuery);
  query.addEventListener("change", onChange);
  return () => query.removeEventListener("change", onChange);
}

/** Interactive part of the featured slider. Every slide arrives server-rendered; this only picks
 *  which one is visible. Below it, one slim progress bar per slide (press one to jump to it) and a
 *  pause button. Auto-advance follows the active bar's animation, pauses on hover and keyboard
 *  focus, has the pause button (WCAG 2.2.2), and is off when the visitor prefers reduced motion.
 *  Arrow keys and horizontal swipes change slides, which crossfade. The visible slide's background
 *  art sets the page backdrop (GameBackdrop), crossfading on every change too; a slide's backdrop is
 *  only loaded the first time that slide shows.
**/
export function SliderControls({
  slides,
  rail,
  labels,
  backdrops,
}: {
  slides: ReactNode[];
  rail: SlideRailItem[];
  labels: SliderLabels;
  // Each slide's background art URL (null when it has none), for the page backdrop.
  backdrops: (string | null)[];
}) {
  const [index, setIndex] = useState(0);
  const [shown, setShown] = useState<ReadonlySet<number>>(() => new Set([0]));
  const [playing, setPlaying] = useState(true);
  const [held, setHeld] = useState(false);
  const swipeStart = useRef<number | null>(null);
  const reducedMotion = useSyncExternalStore(
    subscribeToReducedMotion,
    () => window.matchMedia(reducedMotionQuery).matches,
    () => false,
  );

  const count = slides.length;
  const canAutoPlay = count > 1 && !reducedMotion;
  const autoPlaying = canAutoPlay && playing;
  const go = (next: number) => {
    const target = (next + count) % count;
    setIndex(target);
    setShown((seen) => (seen.has(target) ? seen : new Set(seen).add(target)));
  };

  return (
    <section
      aria-roledescription="carousel"
      aria-label={labels.carousel}
      className="flex flex-col gap-3"
      onPointerEnter={() => setHeld(true)}
      onPointerLeave={() => setHeld(false)}
      onFocus={() => setHeld(true)}
      onBlur={(event) => {
        if (!event.currentTarget.contains(event.relatedTarget)) setHeld(false);
      }}
      onKeyDown={(event) => {
        if (event.key === "ArrowRight") go(index + 1);
        if (event.key === "ArrowLeft") go(index - 1);
      }}
    >
      <GameBackdrop
        images={backdrops.map((url, slide) => (shown.has(slide) ? url : null))}
        active={index}
        className="h-[34rem] sm:h-[46rem]"
      />
      <div
        aria-live={autoPlaying ? "off" : "polite"}
        className="relative grid overflow-hidden rounded-2xl border border-border bg-surface"
        onPointerDown={(event) => {
          if (event.pointerType !== "mouse") swipeStart.current = event.clientX;
        }}
        onPointerUp={(event) => {
          if (swipeStart.current === null) return;
          const distance = event.clientX - swipeStart.current;
          swipeStart.current = null;
          if (Math.abs(distance) > 50) go(index + (distance < 0 ? 1 : -1));
        }}
      >
        {/** All slides share one grid cell, so the slider is always as tall as its tallest slide
         *  and doesn't jump between slides. Inactive ones keep their space but are invisible,
         *  not focusable, and hidden from screen readers. The new slide fades in on top, like the
         *  backdrop, while the old one stays put beneath it until the fade ends, so the card never
         *  shows through; with reduced motion slides switch at once.
        **/}
        {slides.map((slide, slideIndex) => {
          const active = slideIndex === index;
          return (
            <div
              key={rail[slideIndex].slug}
              role="group"
              aria-roledescription="slide"
              aria-label={rail[slideIndex].slideLabel}
              aria-hidden={!active}
              inert={!active}
              className={cx(
                "col-start-1 row-start-1 transition-[opacity,visibility] motion-reduce:transition-none",
                active ? "z-10 opacity-100 duration-700" : "invisible opacity-0 delay-700 duration-0",
              )}
            >
              {slide}
            </div>
          );
        })}
      </div>

      {count > 1 && (
        <div className="flex items-center gap-3">
          <ol className="flex min-w-0 flex-1 gap-2">
            {rail.map((item, itemIndex) => {
              const active = itemIndex === index;
              return (
                <li key={item.slug} className="min-w-0 flex-1">
                  {/** A tall, invisible hit area around a slim bar, so it's easy to tap. **/}
                  <button
                    type="button"
                    aria-current={active ? "true" : undefined}
                    aria-label={`${item.title} (${item.slideLabel})`}
                    title={item.title}
                    onClick={() => go(itemIndex)}
                    className="group flex h-6 w-full items-center rounded-sm"
                  >
                    <span aria-hidden="true" className="h-1 w-full overflow-hidden rounded-full bg-border transition-colors group-hover:bg-border-strong">
                      {itemIndex < index && <span className="block h-full bg-accent/50" />}
                      {active && (
                        <span
                          key={index}
                          className={cx("block h-full origin-left bg-accent", autoPlaying && "animate-slide-progress")}
                          style={autoPlaying ? { animationPlayState: held ? "paused" : "running" } : undefined}
                          onAnimationEnd={() => go(index + 1)}
                        />
                      )}
                    </span>
                  </button>
                </li>
              );
            })}
          </ol>
          {canAutoPlay && (
            <button
              type="button"
              aria-label={playing ? labels.pause : labels.play}
              title={playing ? labels.pause : labels.play}
              onClick={() => setPlaying((value) => !value)}
              className="grid size-9 shrink-0 place-items-center rounded-lg text-muted transition-colors hover:bg-surface-raised hover:text-foreground"
            >
              <svg viewBox="0 0 20 20" aria-hidden="true" className="size-5" fill="none" stroke="currentColor" strokeWidth="1.75" strokeLinecap="round" strokeLinejoin="round">
                {playing ? <path d="M7.5 5v10M12.5 5v10" /> : <path d="M7 5l8 5-8 5z" />}
              </svg>
            </button>
          )}
        </div>
      )}
    </section>
  );
}
