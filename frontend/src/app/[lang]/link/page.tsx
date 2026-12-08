import type { Metadata } from "next";
import Link from "next/link";
import { Suspense } from "react";
import { AuthShell } from "@/components/auth/AuthShell";
import { FormMessage, inputClasses, SubmitButton } from "@/components/auth/FormParts";
import { SkeletonText } from "@/components/ui/Skeleton";
import { localeAlternates, localizePath } from "@/i18n/config";
import { plural } from "@/i18n/format";
import { getLocale, getMessages } from "@/i18n/server";
import { getDeviceLink, linkErrorOf, normalizeUserCode, type DeviceLink, type LinkError } from "@/lib/api/deviceLinks";
import { getCurrentAccount, visitor } from "@/lib/auth/session";
import { signInToLinkAction } from "./actions";
import { LinkDecisionPanel } from "./LinkDecisionPanel";

export async function generateMetadata(): Promise<Metadata> {
  const locale = await getLocale();
  const { link } = await getMessages();
  return { title: link.metaTitle, alternates: localeAlternates(locale, "/link"), robots: { index: false, follow: false } };
}

/** Where a player approves a game that asks to be linked to their account. The game shows a code
 *  and this address (or a QR code with the code in it); the page shows which game and device asked
 *  before anything is approved.
**/
export default async function LinkPage({ searchParams }: PageProps<"/[lang]/link">) {
  const { link } = await getMessages();
  return (
    <AuthShell title={link.title} intro={link.intro}>
      {/** Private: depends on who is signed in and on the code, so it renders per request. **/}
      <Suspense fallback={<SkeletonText widths={["w-full", "w-full", "w-1/2"]} />}>
        <LinkPanel searchParams={searchParams} />
      </Suspense>
    </AuthShell>
  );
}

async function LinkPanel({ searchParams }: Pick<PageProps<"/[lang]/link">, "searchParams">) {
  const locale = await getLocale();
  const { link } = await getMessages();
  const { code: raw } = await searchParams;
  const typed = typeof raw === "string" ? raw : "";
  const code = normalizeUserCode(typed);
  const account = await getCurrentAccount();

  if (!account) {
    return (
      <form action={signInToLinkAction} className="flex flex-col gap-4">
        <input type="hidden" name="code" value={code ?? ""} />
        <input type="hidden" name="locale" value={locale} />
        <p className="text-muted">{link.signInBody}</p>
        <SubmitButton label={link.signIn} pendingLabel={link.signIn} className="w-full sm:w-auto sm:self-start" />
        <p className="text-sm text-muted">
          <Link href={localizePath(locale, "/sign-up")} className="text-accent underline hover:text-accent-strong">
            {link.signUp}
          </Link>
        </p>
      </form>
    );
  }

  let error: LinkError | null = typed && !code ? "link_invalid" : null;
  let found: DeviceLink | null = null;
  if (code) {
    try {
      const result = await getDeviceLink(code, await visitor());
      if (result.ok) found = result.data;
      else error = linkErrorOf(result);
    } catch (caught) {
      console.error("Loading a device link failed", caught);
      error = "unavailable";
    }
  }

  if (found) {
    return (
      <LinkDecisionPanel
        code={found.userCode}
        gameTitle={found.gameTitle}
        gameHref={localizePath(locale, `/games/${found.gameSlug}`)}
        deviceName={found.deviceName}
        expires={plural(locale, minutesUntil(found.expiresAt), link.expiresIn)}
        username={account.username}
        settingsHref={localizePath(locale, "/account/settings")}
        messages={link}
      />
    );
  }

  // No code yet, or one that didn't work: ask for the code shown in the game.
  return (
    <form method="get" action={localizePath(locale, "/link")} className="flex flex-col gap-4">
      {error && <FormMessage message={link.errors[error]} />}
      <div className="flex flex-col gap-2">
        <label htmlFor="link-code" className="text-sm font-semibold">
          {link.codeLabel}
        </label>
        <input
          id="link-code"
          name="code"
          defaultValue={typed}
          required
          maxLength={16}
          autoComplete="off"
          autoCapitalize="characters"
          spellCheck={false}
          aria-describedby="link-code-hint"
          aria-invalid={error === "link_invalid" || undefined}
          className={`${inputClasses} font-mono uppercase`}
          placeholder="BDFH-KLMN"
        />
        <p id="link-code-hint" className="text-sm text-muted">
          {link.codeHint}
        </p>
      </div>
      <SubmitButton label={link.codeSubmit} pendingLabel={link.codeSubmit} className="w-full sm:w-auto sm:self-start" />
    </form>
  );
}

// Whole minutes left before the code expires, at least one while it's still shown.
function minutesUntil(expiresAt: string): number {
  return Math.max(1, Math.ceil((new Date(expiresAt).getTime() - Date.now()) / 60_000));
}
