"use server";

import { refresh } from "next/cache";
import { cookies } from "next/headers";
import { devToolsCookie, devToolsEnabled, parseDevOptions } from "@/lib/devtools/options";

// Saves the developer menu's choices and redraws the page; refused outside `next dev`.
export async function saveDevOptions(formData: FormData): Promise<void> {
  if (!devToolsEnabled) throw new Error("The developer menu is only available under next dev.");

  const options = parseDevOptions(
    JSON.stringify({
      presence: formData.get("presence"),
      stats: formData.get("stats") === "on",
      progress: formData.get("progress") === "on",
      playtime: formData.get("playtime") === "on",
      news: formData.get("news") === "on",
      ready: formData.get("ready"),
    }),
  );
  (await cookies()).set(devToolsCookie, JSON.stringify(options), { httpOnly: true, sameSite: "lax", path: "/" });
  refresh();
}
