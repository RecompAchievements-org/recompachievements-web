import { cx } from "@/lib/cx";

const sealPath =
  "M12 2 15.18 4.33 19.07 4.93 19.67 8.82 22 12 19.67 15.18 19.07 19.07 15.18 19.67 12 22 8.82 19.67 4.93 19.07 4.33 15.18 2 12 4.33 8.82 4.93 4.93 8.82 4.33Z";

/** The Ready to Play mark: a green seal with a check (grey when `muted`, for "not released yet").
 *  Decorative by itself; whoever places it gives it an accessible name (a label next to it, or an
 *  aria-label on its trigger). The caller sets its size.
**/
export function VerifiedIcon({ className = "size-5", muted = false }: { className?: string; muted?: boolean }) {
  return (
    <svg viewBox="0 0 24 24" aria-hidden="true" className={cx("shrink-0", muted ? "text-border-strong" : "text-success", className)}>
      <path d={sealPath} fill="currentColor" stroke="currentColor" strokeWidth="1.5" strokeLinejoin="round" />
      <path d="m8.3 12.3 2.5 2.5 4.9-5.1" fill="none" stroke="var(--color-background)" strokeWidth="2.2" strokeLinecap="round" strokeLinejoin="round" />
    </svg>
  );
}
