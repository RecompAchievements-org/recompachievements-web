"use client";

import { useEffect, useId, useRef, useState, type ReactNode } from "react";

/** An icon button that explains itself in a small tooltip below it, aligned to its right edge
 *  (made for icons in a top-right corner; the caller positions a wrapper around it). The tooltip
 *  shows on mouse hover and keyboard focus, and a tap toggles it on touch screens; tapping
 *  elsewhere or pressing Escape hides it. Pointer events stop here, so a tap never counts as a
 *  swipe in the slider around it. A tooltip that only repeats the label isn't announced twice.
**/
export function IconTooltip({ label, text, children }: { label: string; text: string; children: ReactNode }) {
  const [open, setOpen] = useState(false);
  const root = useRef<HTMLSpanElement>(null);
  // A tap also focuses the button; only keyboard and mouse focus should open the tooltip.
  const pressedWith = useRef<string | null>(null);
  const tooltipId = useId();

  useEffect(() => {
    if (!open) return;
    const hide = (event: PointerEvent) => {
      if (!root.current?.contains(event.target as Node)) setOpen(false);
    };
    document.addEventListener("pointerdown", hide);
    return () => document.removeEventListener("pointerdown", hide);
  }, [open]);

  return (
    <span ref={root} className="relative inline-flex">
      <button
        type="button"
        aria-label={label}
        aria-describedby={open && text !== label ? tooltipId : undefined}
        onPointerEnter={(event) => event.pointerType === "mouse" && setOpen(true)}
        onPointerLeave={(event) => event.pointerType === "mouse" && setOpen(false)}
        onPointerDown={(event) => {
          event.stopPropagation();
          pressedWith.current = event.pointerType;
        }}
        onPointerUp={(event) => {
          event.stopPropagation();
          if (event.pointerType !== "mouse") setOpen((value) => !value);
        }}
        onFocus={() => {
          if (pressedWith.current === null || pressedWith.current === "mouse") setOpen(true);
        }}
        onBlur={() => {
          pressedWith.current = null;
          setOpen(false);
        }}
        onKeyDown={(event) => {
          if (event.key === "Escape") setOpen(false);
        }}
        className="grid touch-manipulation place-items-center rounded-full"
      >
        {children}
      </button>
      {open && (
        <span
          id={tooltipId}
          role="tooltip"
          className="pointer-events-none absolute top-full right-0 z-10 mt-2 w-max max-w-[min(16rem,calc(100vw-3rem))] rounded-md border border-border-strong bg-surface-raised px-2.5 py-1.5 text-xs leading-snug font-medium text-foreground shadow-lg"
        >
          {text}
        </span>
      )}
    </span>
  );
}
