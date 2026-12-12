"use client";

import { useEffect, useRef, useState } from "react";
import { adminAction, searchUsersAction, type AdminState } from "@/app/[lang]/admin/actions";
import { FormMessage } from "@/components/auth/FormParts";
import { usePanelForm } from "@/components/dev/DevParts";
import type { Messages } from "@/i18n/server";
import type { AdminUser } from "@/lib/api/admin";

export type AdminCopy = Messages["admin"];

const idle: AdminState = { status: "idle" };

export const useAdminForm = () => usePanelForm(adminAction, idle);

// The result line of an admin form; announced to screen readers when it changes.
export function AdminMessage({ state, copy }: { state: AdminState; copy: AdminCopy }) {
  return (
    <FormMessage
      tone={state.status === "done" ? "success" : "danger"}
      message={state.status === "error" ? copy.errors[state.error] : state.status === "done" ? copy.saved : null}
    />
  );
}

type UserSearch = { query: string; users: AdminUser[] };

/** Finds accounts by username as the admin types: from two characters, after a short pause, and
 *  only the answer to the latest query counts. results is null until there's one to show.
**/
export function useUserSearch() {
  const [query, setQuery] = useState("");
  const [search, setSearch] = useState<UserSearch | null>(null);
  const latest = useRef("");
  const trimmed = query.trim();

  useEffect(() => {
    latest.current = trimmed;
    if (trimmed.length < 2) return;
    const timer = setTimeout(async () => {
      const users = await searchUsersAction(trimmed);
      if (latest.current === trimmed) setSearch({ query: trimmed, users });
    }, 250);
    return () => clearTimeout(timer);
  }, [trimmed]);

  const results = trimmed.length >= 2 && search?.query === trimmed ? search.users : null;
  const clear = () => {
    setQuery("");
    setSearch(null);
  };
  return { query, setQuery, trimmed, results, clear };
}
