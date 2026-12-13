import "server-only";
import { cookies } from "next/headers";

/** The local developer menu exists only under `next dev`. Next.js inlines NODE_ENV, so in a
 *  production build every check below is false, the cookie is never read, and no mock data can
 *  reach a visitor.
**/
export const devToolsEnabled = process.env.NODE_ENV === "development";

export const devToolsCookie = "rca_devtools";

// "busy" fills Playing Now with 20 players, "empty" shows nobody playing.
const presenceMocks = ["off", "busy", "empty"] as const;
export type PresenceMock = (typeof presenceMocks)[number];

// How many of the first listed games the Ready to Play mock marks as ready.
const readyMocks = ["off", "one", "three"] as const;
export type ReadyMock = (typeof readyMocks)[number];

export interface DevOptions {
  presence: PresenceMock;
  stats: boolean;
  progress: boolean;
  playtime: boolean;
  news: boolean;
  ready: ReadyMock;
}

const defaultDevOptions: DevOptions = { presence: "off", stats: false, progress: false, playtime: false, news: false, ready: "off" };

export function parseDevOptions(raw: string | undefined): DevOptions {
  if (!raw) return defaultDevOptions;
  try {
    const value = JSON.parse(raw) as Partial<Record<keyof DevOptions, unknown>>;
    return {
      presence: presenceMocks.find((mode) => mode === value.presence) ?? "off",
      stats: value.stats === true,
      progress: value.progress === true,
      playtime: value.playtime === true,
      news: value.news === true,
      ready: readyMocks.find((mode) => mode === value.ready) ?? "off",
    };
  } catch {
    return defaultDevOptions;
  }
}

export async function getDevOptions(): Promise<DevOptions> {
  if (!devToolsEnabled) return defaultDevOptions;
  return parseDevOptions((await cookies()).get(devToolsCookie)?.value);
}
