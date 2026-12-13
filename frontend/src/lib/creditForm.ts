import type { GameCredit } from "@/lib/api/games";

// The API's limits: credits per game (the editor stops offering new rows there), and each field's length.
export const maxCredits = 8;
export const maxCreditName = 60;
export const maxCreditUrl = 300;

// The credits editor's rows, in order; an empty link means none. The API checks the rest.
export function readCredits(formData: FormData): GameCredit[] {
  const names = formData.getAll("creditName").map((value) => String(value).trim());
  const urls = formData.getAll("creditUrl").map((value) => String(value).trim());
  return names.map((name, index) => ({ name, url: urls[index] || null }));
}
