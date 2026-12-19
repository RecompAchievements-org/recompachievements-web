// Medal vocabulary shared by server and client components (lib/api/ is server-only).
export const medalTiers = ["platinum", "gold", "silver"] as const;
export type MedalTier = (typeof medalTiers)[number];

// How many games each tier's profile card features.
export const medalFeaturedLimit: Record<MedalTier, number> = { platinum: 4, gold: 1, silver: 1 };
