// The achievement values the API accepts, shared by the portal's server actions and its editor.
export const rarityTiers = ["common", "uncommon", "rare", "epic", "legendary"] as const;
export const achievementKinds = ["progression", "win_condition", "standard"] as const;

export type RarityTier = (typeof rarityTiers)[number];
export type AchievementKind = (typeof achievementKinds)[number];
