import Link from "next/link";
import { connection } from "next/server";
import { forumDate } from "@/components/forum/ForumParts";
import { Badge } from "@/components/ui/Badge";
import { Card } from "@/components/ui/Card";
import { Skeleton, SkeletonText } from "@/components/ui/Skeleton";
import { localizePath } from "@/i18n/config";
import { getLocale, getMessages } from "@/i18n/server";
import { getNewsPosts, type ForumPostSummary } from "@/lib/api/forum";
import { siteConfig } from "@/lib/site";

/** The posts scroll sideways in one row of upright cards; the row snaps to each card, and focusing a
 *  card's link with the keyboard scrolls it into view. Cards keep one size so the row stays even.
**/
const rowClasses = "-mx-4 flex snap-x snap-mandatory gap-4 overflow-x-auto scroll-px-4 px-4 pb-3 sm:-mx-6 sm:scroll-px-6 sm:px-6";
const cardClasses = "flex h-64 w-72 shrink-0 snap-start flex-col gap-3 p-5 sm:w-80";

/** The News category's posts on the home page (`getNewsPosts`: pinned first, then the most recent).
 *  Loaded at request time from the shared "use cache" entry, like the game grid, and shows nothing
 *  if the category is missing.
**/
export async function LatestNews() {
  await connection();
  const locale = await getLocale();
  const { forum, home } = await getMessages();

  let posts: ForumPostSummary[] | null;
  try {
    posts = await getNewsPosts(locale);
  } catch (error) {
    console.error("Latest news unavailable", error);
    return <p className="text-muted">{forum.unavailable}</p>;
  }

  if (!posts) return null;
  if (posts.length === 0) return <p className="text-sm text-subtle">{forum.noPosts}</p>;

  return (
    <ul className={rowClasses}>
      {posts.map((post) => (
        <li key={post.slug} className="flex">
          <Card className={`${cardClasses} relative transition-colors hover:border-accent`}>
            <div className="flex min-h-6 items-center justify-between gap-2 text-xs text-subtle">
              {post.publishedAt && <span>{forumDate(locale, post.publishedAt)}</span>}
              {post.pinned && <Badge tone="accent">{forum.pinnedBadge}</Badge>}
            </div>
            <h3 className="line-clamp-2 shrink-0 font-display wrap-anywhere text-lg leading-snug font-semibold">
              {/** The link covers the whole card, so a tap anywhere opens the post. **/}
              <Link
                href={localizePath(locale, `/forum/${siteConfig.newsCategory}/${post.slug}`)}
                className="after:absolute after:inset-0 after:rounded-xl hover:text-accent"
              >
                {post.title}
              </Link>
            </h3>
            <p className="line-clamp-3 shrink-0 text-sm wrap-anywhere leading-relaxed text-muted">{post.excerpt}</p>
            <span aria-hidden="true" className="mt-auto text-sm font-semibold text-accent">
              {home.readPost} →
            </span>
          </Card>
        </li>
      ))}
    </ul>
  );
}

// Same row of cards as the loaded news, so nothing shifts when it arrives.
export function LatestNewsSkeleton({ label }: { label: string }) {
  return (
    <div role="status" aria-label={label} className={`${rowClasses} overflow-hidden`}>
      {[0, 1, 2, 3].map((card) => (
        <Card key={card} className={cardClasses}>
          <SkeletonText widths={["w-28"]} className="text-xs" />
          <SkeletonText widths={["w-11/12", "w-2/3"]} className="font-display text-lg leading-snug" />
          <SkeletonText widths={["w-full", "w-full", "w-4/5"]} className="text-sm leading-relaxed" />
          <Skeleton className="mt-auto h-5 w-24" />
        </Card>
      ))}
    </div>
  );
}
