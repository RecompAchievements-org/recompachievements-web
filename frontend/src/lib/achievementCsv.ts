import { achievementKinds, rarityTiers, type AchievementKind, type RarityTier } from "@/lib/achievementVocabulary";
import type { AchievementInput } from "@/lib/api/dev";
import { parseCsv, toCsv } from "@/lib/csv";

/** An achievement set as a CSV file, one achievement per row in display order, so developers can
 *  write a set in a spreadsheet and load it into the portal's draft editor. The editor only fills
 *  its list from the file: saving the draft goes through the API, which checks every set rule.
 *  Icons aren't part of the file: the editor keeps each achievement's icon by its API name.
**/

export const achievementCsvColumns = [
  "apiKeyName",
  "kind",
  "progressionStep",
  "points",
  "rarityTier",
  "title_en",
  "description_en",
  "title_es",
  "description_es",
  "title_pt",
  "description_pt",
] as const;

type Column = (typeof achievementCsvColumns)[number];

// More rows than any set needs: a file this long is the wrong file.
export const maxCsvAchievements = 200;

export type AchievementCsvError = "empty" | "unreadable" | "tooLarge" | "missingColumns" | "invalidValue";

export type AchievementCsvResult =
  | { ok: true; achievements: AchievementInput[] }
  | { ok: false; error: AchievementCsvError; row?: number; column?: Column };

export function achievementsToCsv(achievements: AchievementInput[]): string {
  return toCsv([
    [...achievementCsvColumns],
    ...achievements.map((achievement) => [
      achievement.apiKeyName,
      achievement.kind,
      achievement.progressionStep?.toString() ?? "",
      achievement.points.toString(),
      achievement.rarityTier,
      achievement.title.en,
      achievement.description.en,
      achievement.title.es ?? "",
      achievement.description.es ?? "",
      achievement.title.pt ?? "",
      achievement.description.pt ?? "",
    ]),
  ]);
}

/** Read a file written by `achievementsToCsv` or a spreadsheet. Columns are found by header name,
 *  in any order and case; `row` in an error counts achievements from 1 (the header isn't one).
**/
export function achievementsFromCsv(text: string): AchievementCsvResult {
  const rows = parseCsv(text);
  if (rows === null) return { ok: false, error: "unreadable" };
  const [header, ...records] = rows;
  if (!header || records.length === 0) return { ok: false, error: "empty" };
  if (records.length > maxCsvAchievements) return { ok: false, error: "tooLarge" };

  const names = header.map((name) => name.trim().toLowerCase());
  const index = {} as Record<Column, number>;
  for (const column of achievementCsvColumns) {
    index[column] = names.indexOf(column.toLowerCase());
    if (index[column] < 0) return { ok: false, error: "missingColumns" };
  }

  const achievements: AchievementInput[] = [];
  for (const [at, record] of records.entries()) {
    const value = (column: Column) => (record[index[column]] ?? "").trim();
    const invalid = (column: Column): AchievementCsvResult => ({ ok: false, error: "invalidValue", row: at + 1, column });

    const kind = value("kind").toLowerCase();
    const rarityTier = value("rarityTier").toLowerCase();
    const points = wholeNumber(value("points"));
    const step = value("progressionStep");
    const progressionStep = step === "" ? null : wholeNumber(step);
    const required = (["apiKeyName", "title_en", "description_en"] as const).find((column) => value(column) === "");

    if (required) return invalid(required);
    if (!achievementKinds.includes(kind as AchievementKind)) return invalid("kind");
    if (progressionStep === undefined) return invalid("progressionStep");
    if (points === undefined) return invalid("points");
    if (!rarityTiers.includes(rarityTier as RarityTier)) return invalid("rarityTier");

    achievements.push({
      apiKeyName: value("apiKeyName").toUpperCase(),
      title: { en: value("title_en"), es: value("title_es") || null, pt: value("title_pt") || null },
      description: { en: value("description_en"), es: value("description_es") || null, pt: value("description_pt") || null },
      points,
      rarityTier: rarityTier as RarityTier,
      kind: kind as AchievementKind,
      progressionStep,
      iconKey: null,
    });
  }
  return { ok: true, achievements };
}

const wholeNumber = (text: string) => (/^\d{1,4}$/.test(text) ? Number(text) : undefined);
