/** The rules for an achievement icon upload, shared by the portal's draft editor (which checks a
 *  file before it leaves the browser) and its server action. The API applies them again and
 *  re-creates every image.
**/
export const maxIconBytes = 512_000;
export const iconTypes = ["image/png", "image/jpeg", "image/webp"] as const;
export const iconKeyPattern = /^achievement-icons\/[0-9a-f]{32}\/[0-9a-f]{32}$/;
