import { getMessages } from "@/i18n/server";
import { getDevOptions } from "@/lib/devtools/options";
import { DevToolsForm } from "./DevToolsForm";

// Reads the saved choices from a cookie, so the layout renders it inside its own <Suspense>.
export async function DevTools() {
  const options = await getDevOptions();
  const { devtools } = await getMessages();
  return <DevToolsForm options={options} labels={devtools} />;
}
