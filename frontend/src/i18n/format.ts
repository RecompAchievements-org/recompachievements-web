import { htmlLang, type Locale } from "./config";

export type PluralForms = { one: string; other: string } & Partial<
  Record<"zero" | "two" | "few" | "many", string>
>;

// Replace {name} placeholders with values; unknown placeholders are left as-is.
export function interpolate(template: string, values: Record<string, string | number>): string {
  return template.replace(/\{(\w+)\}/g, (match, key: string) =>
    key in values ? String(values[key]) : match,
  );
}

// The plural form for a count, unfilled, for rich() when {count} needs its own styling.
export function pluralForm(locale: Locale, count: number, forms: PluralForms): string {
  const category = new Intl.PluralRules(htmlLang[locale]).select(count) as keyof PluralForms;
  return forms[category] ?? forms.other;
}

// Pick the plural form for a count and fill in {count}.
export function plural(locale: Locale, count: number, forms: PluralForms): string {
  return interpolate(pluralForm(locale, count, forms), { count: formatNumber(locale, count) });
}

export function formatNumber(locale: Locale, value: number): string {
  return new Intl.NumberFormat(htmlLang[locale]).format(value);
}

export function formatDate(
  locale: Locale,
  date: Date,
  options: Intl.DateTimeFormatOptions = { dateStyle: "medium" },
): string {
  return new Intl.DateTimeFormat(htmlLang[locale], options).format(date);
}

/** Time played, from seconds: "12h 30m" in English, "12h 30min" in Spanish, "12 h 30 min" in
 *  Portuguese (each locale's narrow units). Under a minute shows "< 1m".
**/
export function formatPlaytime(locale: Locale, seconds: number): string {
  const unit = (name: "hour" | "minute", value: number) =>
    new Intl.NumberFormat(htmlLang[locale], { style: "unit", unit: name, unitDisplay: "narrow" }).format(value);
  const minutes = Math.floor(seconds / 60);
  if (minutes < 1) return `< ${unit("minute", 1)}`;
  const hours = Math.floor(minutes / 60);
  if (hours === 0) return unit("minute", minutes);
  const rest = minutes % 60;
  return rest === 0 ? unit("hour", hours) : `${unit("hour", hours)} ${unit("minute", rest)}`;
}
