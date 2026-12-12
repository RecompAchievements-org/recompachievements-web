// The report reasons the API accepts, shared by the report form and its server action.
export const reportReasons = ["sexual", "violence", "hate", "harassment", "copyright", "personal_info", "spam", "cheating", "other"] as const;

export type ReportReason = (typeof reportReasons)[number];
