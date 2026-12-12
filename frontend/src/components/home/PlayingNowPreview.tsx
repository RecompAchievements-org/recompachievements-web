"use client";

import { useCallback } from "react";
import { loadPlayerPreview } from "@/components/comments/actions";
import { PlayerPreview, type PlayerPreviewLabels } from "@/components/profile/PlayerPreview";
import type { Locale } from "@/i18n/config";
import type { PlayerAvatar } from "@/lib/api/accounts";

// A Playing Now player's photo, with the same profile preview as comment authors.
export function PlayingNowPreview({
  username,
  avatar,
  href,
  locale,
  labels,
  className,
}: {
  username: string;
  avatar: PlayerAvatar | null;
  href: string;
  locale: Locale;
  labels: PlayerPreviewLabels;
  className?: string;
}) {
  const load = useCallback((name: string) => loadPlayerPreview(name, locale), [locale]);
  return <PlayerPreview username={username} avatar={avatar} href={href} labels={labels} load={load} className={className} />;
}
