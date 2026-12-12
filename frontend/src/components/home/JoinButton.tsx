import { ButtonLink } from "@/components/ui/Button";
import { localizePath } from "@/i18n/config";
import { getLocale, getMessages } from "@/i18n/server";
import { getCurrentAccount } from "@/lib/auth/session";

/** The home page's Create Your Account button, hidden from signed-in players. It reads the session,
 *  so it renders inside <Suspense> with an invisible SignUpButton as the fallback: it holds the
 *  button's place without showing it, so signed-in players never see it flash and signed-out
 *  visitors see no shift.
**/
export async function JoinButton() {
  return (await getCurrentAccount()) ? null : <SignUpButton />;
}

export async function SignUpButton() {
  const locale = await getLocale();
  const { home } = await getMessages();
  return <ButtonLink href={localizePath(locale, "/sign-up")}>{home.join}</ButtonLink>;
}
